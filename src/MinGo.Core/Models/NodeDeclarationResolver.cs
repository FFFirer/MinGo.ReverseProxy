namespace MinGo.Core.Models;

/// <summary>
/// 数据面节点声明解析（三态纯函数）：Agent 在订阅中携带 <c>Agent:NodeId</c> 的原始声明值，
/// 控制面按节点是否存在解析出「连接归属」与「实例展示态」。契约由单测锁定。
/// </summary>
public static class NodeDeclarationResolver
{
    /// <summary>
    /// 归一化原始声明值：空白视为未声明；否则去首尾空白。
    /// </summary>
    public static string? Normalize(string? rawNodeId) =>
        string.IsNullOrWhiteSpace(rawNodeId) ? null : rawNodeId.Trim();

    /// <summary>
    /// 解析声明为 (ConnectionNodeId, InstanceNodeId, InstanceNodeName)。
    /// 节点引用值一律使用节点 Key（人类可读业务键），GUID 内部标识不参与匹配。
    /// </summary>
    /// <param name="declaredNodeId">归一化后的声明值（null = 未声明），即 Agent__NodeId，语义为节点 Key。</param>
    /// <param name="node">声明值对应的节点；null = 节点不存在。</param>
    /// <returns>
    /// ConnectionNodeId：写入连接态的节点 Key——未声明或未知节点均为 null（fail-closed）。
    /// 未知节点必须保持 null：<c>DataPlaneRuleCompiler.Compile(routes, 非空)</c> 会把隧道路由
    /// 下发给任何非空目标节点，若把声明值写进连接态，隧道路由会泄漏给无归属实例。
    /// InstanceNodeId：实例内存态记录的 Key（未知节点时保留声明值，供 UI 展示「节点不存在」徽标）。
    /// InstanceNodeName：节点展示名（未知节点为 null）。
    /// </returns>
    public static (string? ConnectionNodeId, string? InstanceNodeId, string? InstanceNodeName) Resolve(
        string? declaredNodeId, DataPlaneNode? node)
    {
        if (declaredNodeId == null)
            return (null, null, null);
        if (node != null)
            return (node.Key, node.Key, node.Name);
        return (null, declaredNodeId, null);
    }
}
