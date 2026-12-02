using System.Text.Json;
using MinGo.Core.Models;

namespace MinGo.Core.Entities;

public class ApiRouteEntity
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ClusterId { get; set; } = string.Empty;

    /// <summary>
    /// 路由发布到的接入通道：Cloudflare 隧道 ID，或数据面节点 node:<NodeId>。
    /// </summary>
    public string ConnectionId { get; set; } = ConnectionIds.ForNode(ConnectionIds.DefaultNode);
    public string MatchJson { get; set; } = "{}";
    public string TransformsJson { get; set; } = "[]";
    public bool Enabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public RouteMatch? GetMatch()
    {
        try
        {
            return JsonSerializer.Deserialize<RouteMatch>(MatchJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public List<Dictionary<string, string>>? GetTransforms()
    {
        if (string.IsNullOrWhiteSpace(TransformsJson) || TransformsJson is "{}" or "[]")
            return null;
        try
        {
            return JsonSerializer.Deserialize<List<Dictionary<string, string>>>(TransformsJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public class ApiClusterEntity
{
    public string Id { get; set; } = string.Empty;
    public string LoadBalancingPolicy { get; set; } = "RoundRobin";
    public string HealthCheckJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<ApiDestinationEntity> Destinations { get; set; } = new();

    public HealthCheckConfig? GetHealthCheck()
    {
        try
        {
            return JsonSerializer.Deserialize<HealthCheckConfig>(HealthCheckJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public class ApiDestinationEntity
{
    public string Id { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public bool Healthy { get; set; } = true;
    public string ClusterId { get; set; } = string.Empty;
    public ApiClusterEntity? Cluster { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class ApiCertificateEntity
{
    public string Id { get; set; } = string.Empty;
    public string DomainName { get; set; } = string.Empty;
    public string CertificateType { get; set; } = "Pfx";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public string? Subject { get; set; }
    public string? Issuer { get; set; }
    public string Thumbprint { get; set; } = string.Empty;
    public bool IsValid { get; set; } = true;
    public byte[]? CertificateData { get; set; }
    public string? Password { get; set; }

    /// <summary>自动接入导入的来源登记 Id；人工上传为 null。</summary>
    public string? EnrollmentId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// 数据面节点：可管理的接入通道资产。路由按 <c>node:&lt;Key&gt;</c> 引用，
/// 数据面 Agent 通过 <c>Agent:NodeId</c> 声明归属，控制面连接时收集声明并据此下发节点路由。
/// </summary>
public class DataPlaneNodeEntity
{
    /// <summary>人类可读业务标识（主键）：路由通道与 Agent 声明的引用值，创建后不可改。</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>内部唯一标识（GUID），创建后恒定；Key 展示与 Name 重命名均不影响它。</summary>
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}