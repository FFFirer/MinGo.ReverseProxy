using MinGo.Core.Models;

namespace MinGo.Core.Interfaces;

/// <summary>
/// API数据库服务接口
/// </summary>
public interface IApiDbService
{
    /// <summary>
    /// 获取所有路由
    /// </summary>
    /// <returns>路由列表</returns>
    Task<IEnumerable<RouteConfig>> GetRoutesAsync();

    /// <summary>
    /// 根据ID获取路由
    /// </summary>
    /// <param name="id">路由ID</param>
    /// <returns>路由配置</returns>
    Task<RouteConfig?> GetRouteAsync(string id);

    /// <summary>
    /// 创建路由
    /// </summary>
    /// <param name="route">路由配置</param>
    /// <returns>创建的路由</returns>
    Task<RouteConfig> CreateRouteAsync(RouteConfig route);

    /// <summary>
    /// 更新路由
    /// </summary>
    /// <param name="id">路由ID</param>
    /// <param name="route">路由配置</param>
    /// <returns>更新后的路由</returns>
    Task<RouteConfig?> UpdateRouteAsync(string id, RouteConfig route);

    /// <summary>
    /// 删除路由
    /// </summary>
    /// <param name="id">路由ID</param>
    Task DeleteRouteAsync(string id);

    /// <summary>
    /// 获取所有集群
    /// </summary>
    /// <returns>集群列表</returns>
    Task<IEnumerable<ClusterConfig>> GetClustersAsync();

    /// <summary>
    /// 根据ID获取集群
    /// </summary>
    /// <param name="id">集群ID</param>
    /// <returns>集群配置</returns>
    Task<ClusterConfig?> GetClusterAsync(string id);

    /// <summary>
    /// 创建集群
    /// </summary>
    /// <param name="cluster">集群配置</param>
    /// <returns>创建的集群</returns>
    Task<ClusterConfig> CreateClusterAsync(ClusterConfig cluster);

    /// <summary>
    /// 更新集群
    /// </summary>
    /// <param name="id">集群ID</param>
    /// <param name="cluster">集群配置</param>
    /// <returns>更新后的集群</returns>
    Task<ClusterConfig?> UpdateClusterAsync(string id, ClusterConfig cluster);

    /// <summary>
    /// 删除集群
    /// </summary>
    /// <param name="id">集群ID</param>
    Task DeleteClusterAsync(string id);

    /// <summary>
    /// 添加目标（后端自动生成 ID）
    /// </summary>
    /// <param name="clusterId">集群ID</param>
    /// <param name="destination">目标配置（不需传id）</param>
    /// <returns>更新后的集群</returns>
    Task<ClusterConfig?> AddDestinationAsync(string clusterId, DestinationConfig destination);

    /// <summary>
    /// 移除目标
    /// </summary>
    /// <param name="clusterId">集群ID</param>
    /// <param name="destinationId">目标ID</param>
    /// <returns>更新后的集群</returns>
    Task<ClusterConfig?> RemoveDestinationAsync(string clusterId, string destinationId);

    /// <summary>
    /// 获取所有证书
    /// </summary>
    /// <returns>证书列表</returns>
    Task<IEnumerable<CertificateConfig>> GetCertificatesAsync();

    /// <summary>
    /// 根据ID获取证书
    /// </summary>
    /// <param name="id">证书ID</param>
    /// <returns>证书配置</returns>
    Task<CertificateConfig?> GetCertificateAsync(string id);

    /// <summary>
    /// 创建证书
    /// </summary>
    /// <param name="certificate">证书配置</param>
    /// <returns>创建的证书</returns>
    Task<CertificateConfig> CreateCertificateAsync(CertificateConfig certificate);

    /// <summary>
    /// 更新证书
    /// </summary>
    /// <param name="id">证书ID</param>
    /// <param name="certificate">证书配置</param>
    /// <returns>更新后的证书</returns>
    Task<CertificateConfig?> UpdateCertificateAsync(string id, CertificateConfig certificate);

    /// <summary>
    /// 删除证书
    /// </summary>
    /// <param name="id">证书ID</param>
    Task DeleteCertificateAsync(string id);

    /// <summary>
    /// 批量删除某登记导入的全部证书（跨域级联清理），返回删除行数。
    /// </summary>
    /// <param name="enrollmentId">证书接入登记 Id</param>
    Task<int> DeleteCertificatesByEnrollmentAsync(string enrollmentId);

    /// <summary>
    /// 获取所有数据面节点（含路由引用数；实例数/在线数由 API 层从内存注册表归集）
    /// </summary>
    Task<IReadOnlyList<DataPlaneNode>> GetNodesAsync();

    /// <summary>
    /// 根据 Key（人类可读业务标识）获取节点
    /// </summary>
    Task<DataPlaneNode?> GetNodeAsync(string key);

    /// <summary>
    /// 创建节点（Key 由调用方指定的人类可读标识，Name 为展示名）；Key 已存在返回 null
    /// </summary>
    Task<DataPlaneNode?> CreateNodeAsync(string key, string name);

    /// <summary>
    /// 重命名节点（只改展示名，Key 不可改）；不存在返回 null
    /// </summary>
    Task<DataPlaneNode?> RenameNodeAsync(string key, string name);

    /// <summary>
    /// 删除节点。被路由引用时拒绝（Deleted=false 并列出引用路由名）；节点不存在返回 null。
    /// 删除后声明该节点的实例转未知态（fail-closed），由 API 层处理。
    /// </summary>
    Task<NodeDeleteResult?> DeleteNodeAsync(string key);

    /// <summary>
    /// 幂等确保默认节点（Key=<see cref="ConnectionIds.DefaultNode"/>）存在
    /// </summary>
    Task EnsureDefaultNodeAsync();

    /// <summary>
    /// 初始化示例数据
    /// </summary>
    Task InitializeSampleDataAsync();
}