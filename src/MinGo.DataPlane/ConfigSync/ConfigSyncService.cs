using Grpc.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MinGo.DataPlane.Grpc;
using MinGo.DataPlane.Kestrel;

namespace MinGo.DataPlane.ConfigSync;

/// <summary>
/// 配置同步服务 - 通过 gRPC 双向流从控制面同步配置
/// </summary>
public class ConfigSyncService : BackgroundService
{
    private readonly ConfigReplication.ConfigReplicationClient _client;
    private readonly DataPlaneConfigProvider _configProvider;
    private readonly DataPlaneCertificateSelector _certSelector;
    private readonly GatewayIdentity _identity;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ConfigSyncService> _logger;
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private bool _initialConfigReceived;

    private static readonly TimeSpan[] RetryDelays = [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(30)];

    public ConfigSyncService(
        ConfigReplication.ConfigReplicationClient client,
        DataPlaneConfigProvider configProvider,
        DataPlaneCertificateSelector certSelector,
        GatewayIdentity identity,
        IConfiguration configuration,
        ILogger<ConfigSyncService> logger)
    {
        _client = client;
        _configProvider = configProvider;
        _certSelector = certSelector;
        _identity = identity;
        _configuration = configuration;
        _logger = logger;
    }

    public string DataPlaneId => _identity.Id;

    public bool InitialConfigReceived => _initialConfigReceived;

    /// <summary>
    /// 等待首次配置到达
    /// </summary>
    public async Task<bool> WaitForInitialConfigAsync(TimeSpan timeout)
    {
        var start = DateTime.UtcNow;
        while (!_initialConfigReceived && DateTime.UtcNow - start < timeout)
        {
            await Task.Delay(100);
        }
        return _initialConfigReceived;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retryIndex = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _logger.LogInformation("Connecting to control plane gRPC ConfigReplication...");

                using var call = _client.ReplicateConfig(cancellationToken: stoppingToken);

                await call.RequestStream.WriteAsync(BuildSubscription());

                _logger.LogInformation("Connected to control plane, waiting for config...");
                retryIndex = 0;

                await foreach (var snapshot in call.ResponseStream.ReadAllAsync(stoppingToken))
                {
                    await ApplyConfigSnapshotAsync(snapshot);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Config sync connection lost, retrying in {Delay}...",
                    RetryDelays[Math.Min(retryIndex, RetryDelays.Length - 1)]);

                await Task.Delay(RetryDelays[Math.Min(retryIndex, RetryDelays.Length - 1)], stoppingToken);
                retryIndex = Math.Min(retryIndex + 1, RetryDelays.Length - 1);
            }
        }
    }

    /// <summary>
    /// 订阅请求携带 Agent 自描述（名称/版本/监听地址），控制面据此注册实例，
    /// 不再伪造 "DataPlane-xxx" / "unknown"。
    /// </summary>
    private ConfigSubscription BuildSubscription()
    {
        var subscription = new ConfigSubscription
        {
            DataPlaneId = _identity.Id,
            CurrentConfigVersion = _configProvider.CurrentVersion,
            SubscribeCertificates = true
        };

        var name = _configuration["Agent:Name"] ?? _configuration["Agent:Id"];
        if (!string.IsNullOrWhiteSpace(name))
            subscription.Name = name.Trim();

        var version = _configuration["Agent:Version"]
            ?? System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);
        if (!string.IsNullOrWhiteSpace(version))
            subscription.Version = version;

        // Agent 声明的数据面节点：控制面据此决定节点路由下发；空 = 未声明（不接收配置）
        var nodeId = _configuration["Agent:NodeId"];
        if (!string.IsNullOrWhiteSpace(nodeId))
            subscription.NodeId = nodeId.Trim();

        subscription.ListenerAddresses.AddRange(ResolveListenerAddresses());
        return subscription;
    }

    private IReadOnlyList<string> ResolveListenerAddresses()
    {
        var urls = new List<string>();
        foreach (var endpoint in _configuration.GetSection("Kestrel:Endpoints").GetChildren())
        {
            var url = endpoint["Url"];
            if (!string.IsNullOrWhiteSpace(url))
                urls.Add(url);
        }

        if (urls.Count == 0)
        {
            var aspnetUrls = _configuration["ASPNETCORE_URLS"];
            if (!string.IsNullOrWhiteSpace(aspnetUrls))
            {
                urls.AddRange(aspnetUrls.Split(';',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }

        return urls;
    }

    private async Task ApplyConfigSnapshotAsync(ConfigSnapshot snapshot)
    {
        await _syncLock.WaitAsync();
        try
        {
            _configProvider.ApplyConfig(snapshot);

            if (snapshot.Certificates.Count > 0)
            {
                _configProvider.UpdateCertificates(snapshot.Certificates);
                _certSelector.ReloadFromProvider();
            }

            _initialConfigReceived = true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to apply config snapshot version {Version}", snapshot.Version);
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        _syncLock.Dispose();
    }
}
