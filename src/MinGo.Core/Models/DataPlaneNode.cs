namespace MinGo.Core.Models;

/// <summary>
/// 数据面节点视图模型：路由通道选择与实例节点声明的共用资产。
/// 路由按 <see cref="ConnectionIds.ForNode"/> 引用 <see cref="Key"/>，声明（Agent__NodeId）同样填 Key。
/// <see cref="Id"/> 是内部 GUID 标识（创建后恒定，仅作稳定标识，不参与任何引用匹配）。
/// Key 为 <see cref="ConnectionIds.DefaultNode"/> 的节点是启动默认节点（不可删除）。
/// </summary>
public class DataPlaneNode
{
    /// <summary>人类可读业务标识（主键）：路由 <c>node:&lt;Key&gt;</c> 与 Agent__NodeId 的引用值，创建后不可改。</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>内部唯一标识（GUID），创建后恒定不变。</summary>
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>声明归属该节点的实例数量（含离线，来自内存注册表，API 层归集）。</summary>
    public int InstanceCount { get; set; }

    /// <summary>声明归属该节点且当前在线的实例数量（运行时状态，由 API 层填充）。</summary>
    public int OnlineCount { get; set; }

    /// <summary>引用该节点作为接入通道的路由数量。</summary>
    public int RouteCount { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// 节点删除结果：被路由引用时拒绝删除并列出引用路由名（fail-closed，不级联）。
/// </summary>
public sealed record NodeDeleteResult(bool Deleted, IReadOnlyList<string> ReferencingRouteNames);
