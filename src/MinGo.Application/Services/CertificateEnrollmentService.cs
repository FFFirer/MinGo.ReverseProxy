using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;
using MinGo.Core.Interfaces;
using MinGo.Core.Models;

namespace MinGo.Application.Services;

/// <summary>
/// 证书自动接入编排：登记（探测→申请）、同步（下载 PFX→幂等导入→广播）、事件处理、对账。
/// 事件与对账共用同一 <see cref="SyncAsync"/>，保证幂等可重入。
/// </summary>
public class CertificateEnrollmentService
{
    private readonly ICertificateEnrollmentStore _store;
    private readonly ICertManagerClient _client;
    private readonly IApiManagementService _apiManagement;
    private readonly ILogger<CertificateEnrollmentService> _logger;

    public CertificateEnrollmentService(
        ICertificateEnrollmentStore store,
        ICertManagerClient client,
        IApiManagementService apiManagement,
        ILogger<CertificateEnrollmentService> logger)
    {
        _store = store;
        _client = client;
        _apiManagement = apiManagement;
        _logger = logger;
    }

    /// <summary>
    /// 登记域名：域名唯一校验 → 探测下载 → 已有证书直接同步；没有才发起申请。
    /// </summary>
    public async Task<CertificateEnrollmentDto> RegisterAsync(
        RegisterCertificateEnrollmentRequest request, CancellationToken ct)
    {
        if (!CertificateEnrollmentPolicy.IsValidDomain(request.Domain))
        {
            throw new EnrollmentException($"域名 '{request.Domain}' 不合法（仅支持裸域名，泛域名请用开关）");
        }

        var normalized = CertificateEnrollmentPolicy.NormalizeDomain(request.Domain);
        if (await _store.GetByDomainAsync(normalized) is not null)
        {
            throw new EnrollmentException($"域名 {normalized} 已登记");
        }

        var enrollment = await _store.CreateAsync(new CertificateEnrollmentDto
        {
            Domain = normalized,
            IsWildcard = request.IsWildcard,
            UseStaging = request.UseStaging,
            State = CertificateEnrollmentState.Unrequested,
        });

        try
        {
            if (await _client.ProbeHasCertificateAsync(normalized, ct))
            {
                // 存量证书直接接入，不触发申请（也避免 LE 限流）
                await SyncAsync(enrollment.Id, ct);
            }
            else
            {
                var externalId = await _client.RequestCertificateAsync(
                    normalized, request.IsWildcard, request.UseStaging, ct);
                enrollment.ExternalCertificateId = externalId;
                enrollment.State = CertificateEnrollmentState.Pending;
                enrollment.LastError = null;
                await _store.UpdateAsync(enrollment.Id, enrollment);
            }
        }
        catch (Exception ex) when (ex is not EnrollmentException)
        {
            _logger.LogError(ex, "证书登记失败: Domain={Domain}", normalized);
            enrollment.State = CertificateEnrollmentState.Failed;
            enrollment.LastError = ex.Message;
            await _store.UpdateAsync(enrollment.Id, enrollment);
        }

        return (await _store.GetByIdAsync(enrollment.Id))!;
    }

    /// <summary>
    /// 同步：下载最新 PFX → 解析 → (DomainName, Thumbprint) 幂等 → 导入新行并触发广播。
    /// 下载不到证书时按状态恢复：Failed/Unrequested 重新申请（修复 ApiKey 等临时错误后卡死
    /// 无法自愈的问题）；Pending 查询 CertManager 侧申请状态（事件丢失时兜底推进）。
    /// 事件消费者与对账工作器共用；任何异常落 LastError 并把状态转 Failed，不向上抛。
    /// </summary>
    public async Task<bool> SyncAsync(string enrollmentId, CancellationToken ct)
    {
        var enrollment = await _store.GetByIdAsync(enrollmentId);
        if (enrollment is null)
        {
            return false;
        }

        if (!enrollment.Enabled)
        {
            return false;
        }

        try
        {
            var password = GeneratePfxPassword();
            var pfx = await _client.DownloadPfxAsync(enrollment.Domain, password, ct);
            if (pfx is null)
            {
                _logger.LogInformation(
                    "CertManager 无 {Domain} 的有效证书，进入恢复流程（State={State}）",
                    enrollment.Domain, enrollment.State);
                return await RecoverAsync(enrollment, ct);
            }

            await ImportPfxAsync(enrollment, pfx, password, ct);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "证书同步失败: Domain={Domain}", enrollment.Domain);
            enrollment.State = CertificateEnrollmentState.Failed;
            enrollment.LastError = ex.Message;
            await _store.UpdateAsync(enrollment.Id, enrollment);
            return false;
        }
    }

    /// <summary>
    /// 恢复流程（下载不到证书时）：Pending 按 CertManager 侧状态推进；
    /// Failed/Unrequested 先探测（存量证书直接同步），没有才重新申请。
    /// </summary>
    private async Task<bool> RecoverAsync(CertificateEnrollmentDto enrollment, CancellationToken ct)
    {
        switch (enrollment.State)
        {
            case CertificateEnrollmentState.Pending:
                return await RecoverPendingAsync(enrollment, ct);

            case CertificateEnrollmentState.Unrequested:
            case CertificateEnrollmentState.Failed:
                if (await _client.ProbeHasCertificateAsync(enrollment.Domain, ct))
                {
                    var password = GeneratePfxPassword();
                    var pfx = await _client.DownloadPfxAsync(enrollment.Domain, password, ct);
                    if (pfx is null)
                    {
                        // 探测命中但下载失败：不重复申请，等下轮对账
                        return false;
                    }

                    await ImportPfxAsync(enrollment, pfx, password, ct);
                    return true;
                }

                return await ReRequestAsync(enrollment, ct);

            default:
                // Synced/Disabled：续期与停用不在同步范围内
                return false;
        }
    }

    /// <summary>Pending 恢复：按 CertManager 侧状态推进；记录缺失或状态不可判定时重新申请。</summary>
    private async Task<bool> RecoverPendingAsync(CertificateEnrollmentDto enrollment, CancellationToken ct)
    {
        if (enrollment.ExternalCertificateId is { } id && id != Guid.Empty)
        {
            var status = await _client.GetStatusAsync(id, ct);
            if (status is not null)
            {
                switch (status.Status)
                {
                    case "Failed":
                        enrollment.State = CertificateEnrollmentState.Failed;
                        enrollment.LastError = string.IsNullOrWhiteSpace(status.AcmeStatusMessage)
                            ? "CertManager 签发失败"
                            : $"CertManager 签发失败: {status.AcmeStatusMessage}";
                        await _store.UpdateAsync(enrollment.Id, enrollment);
                        return false;

                    case "Active":
                    case "Expiring":
                    {
                        // 事件丢失场景：证书已签发但 CP 未收到事件，直接重试下载导入
                        var password = GeneratePfxPassword();
                        var pfx = await _client.DownloadPfxAsync(enrollment.Domain, password, ct);
                        if (pfx is null)
                        {
                            return false;
                        }

                        await ImportPfxAsync(enrollment, pfx, password, ct);
                        return true;
                    }

                    case "Pending":
                        // 仍在处理中：等待事件/下轮对账，不重复申请
                        return false;

                    default:
                        // Expired 或未知状态：交给重新申请兜底（CertManager 仅对在途申请去重）
                        break;
                }
            }
        }

        return await ReRequestAsync(enrollment, ct);
    }

    /// <summary>重新申请：CertManager 按域名+泛域标记去重，已有在途申请会 400 并落 LastError。</summary>
    private async Task<bool> ReRequestAsync(CertificateEnrollmentDto enrollment, CancellationToken ct)
    {
        var externalId = await _client.RequestCertificateAsync(
            enrollment.Domain, enrollment.IsWildcard, enrollment.UseStaging, ct);
        enrollment.ExternalCertificateId = externalId;
        enrollment.State = CertificateEnrollmentState.Pending;
        enrollment.LastError = null;
        await _store.UpdateAsync(enrollment.Id, enrollment);

        _logger.LogInformation(
            "重新申请证书: Domain={Domain}, ExternalId={ExternalId}", enrollment.Domain, externalId);
        return true;
    }

    private async Task ImportPfxAsync(
        CertificateEnrollmentDto enrollment, byte[] pfx, string password, CancellationToken ct)
    {
        var cert = X509CertificateLoader.LoadPkcs12(
            pfx, password, X509KeyStorageFlags.Exportable);

        var importDomains = CertificateEnrollmentPolicy.GetImportDomains(
            enrollment.Domain, enrollment.IsWildcard);
        var existing = await _apiManagement.GetCertificatesAsync();
        var newDomains = CertificateEnrollmentPolicy.FilterNewDomains(
            existing, importDomains, cert.Thumbprint);

        foreach (var domain in newDomains)
        {
            await _apiManagement.CreateCertificateAsync(new CertificateConfig
            {
                Id = Guid.NewGuid().ToString(),
                DomainName = domain,
                CertificateType = "Pfx",
                CreatedAt = DateTimeOffset.UtcNow,
                ExpiresAt = cert.NotAfter,
                Subject = cert.Subject,
                Issuer = cert.Issuer,
                Thumbprint = cert.Thumbprint,
                IsValid = CertificateValidity.IsWithinWindow(cert, DateTimeOffset.Now),
                CertificateData = pfx,
                Password = password,
                EnrollmentId = enrollment.Id,
            });
        }

        enrollment.State = CertificateEnrollmentState.Synced;
        enrollment.LastThumbprint = cert.Thumbprint;
        enrollment.ExpiresAt = cert.NotAfter;
        enrollment.LastSyncAt = DateTimeOffset.UtcNow;
        enrollment.LastError = null;
        await _store.UpdateAsync(enrollment.Id, enrollment);

        _logger.LogInformation(
            "证书同步完成: Domain={Domain}, Thumbprint={Thumbprint}, NewRows={NewRows}",
            enrollment.Domain, cert.Thumbprint, newDomains.Count);
    }

    /// <summary>Completed 事件：按域名匹配登记（未知域名忽略），回填外部 ID 后触发同步。</summary>
    public async Task HandleCompletedAsync(Guid certificateId, string domain, CancellationToken ct)
    {
        var normalized = CertificateEnrollmentPolicy.NormalizeDomain(domain);
        var enrollment = await _store.GetByDomainAsync(normalized);
        if (enrollment is null || !enrollment.Enabled)
        {
            return;
        }

        enrollment.ExternalCertificateId = certificateId;
        await _store.UpdateAsync(enrollment.Id, enrollment);
        await SyncAsync(enrollment.Id, ct);
    }

    /// <summary>Failed 事件：记录错误并把登记转 Failed。</summary>
    public async Task HandleFailedAsync(string domain, string errorMessage, CancellationToken ct)
    {
        var normalized = CertificateEnrollmentPolicy.NormalizeDomain(domain);
        var enrollment = await _store.GetByDomainAsync(normalized);
        if (enrollment is null)
        {
            return;
        }

        enrollment.State = CertificateEnrollmentState.Failed;
        enrollment.LastError = errorMessage;
        await _store.UpdateAsync(enrollment.Id, enrollment);
    }

    public Task<IReadOnlyList<CertificateEnrollmentDto>> ListAsync() => _store.GetAllAsync();

    /// <summary>移除登记：只解绑托管关系，不动已导入的证书。</summary>
    public async Task<bool> DeleteAsync(string id)
    {
        var enrollment = await _store.GetByIdAsync(id);
        if (enrollment is null)
        {
            return false;
        }

        await _store.DeleteAsync(id);
        return true;
    }

    private static string GeneratePfxPassword()
    {
        var bytes = RandomNumberGenerator.GetBytes(18);
        return Convert.ToBase64String(bytes);
    }
}

public class EnrollmentException : Exception
{
    public EnrollmentException(string message) : base(message)
    {
    }
}
