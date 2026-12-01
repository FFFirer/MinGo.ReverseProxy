using MinGo.Core.Models;

namespace MinGo.Core.Tests.Routing;

/// <summary>
/// 节点声明三态解析契约：未声明 / 已解析 / 未知节点（fail-closed）。
/// 未知节点时连接态必须为 null——DataPlaneRuleCompiler.Compile(routes, 非空)
/// 会把隧道路由下发给任何非空目标节点，连接态写声明值会导致隧道路由泄漏。
/// </summary>
public class NodeDeclarationResolverTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_空白视为未声明(string? raw)
    {
        Assert.Null(NodeDeclarationResolver.Normalize(raw));
    }

    [Theory]
    [InlineData("default", "default")]
    [InlineData("  edge-1  ", "edge-1")]
    public void Normalize_去首尾空白(string raw, string expected)
    {
        Assert.Equal(expected, NodeDeclarationResolver.Normalize(raw));
    }

    [Fact]
    public void Resolve_未声明_连接与实例均为空()
    {
        var (connectionNodeId, instanceNodeId, instanceNodeName) =
            NodeDeclarationResolver.Resolve(null, null);

        Assert.Null(connectionNodeId);
        Assert.Null(instanceNodeId);
        Assert.Null(instanceNodeName);
    }

    [Fact]
    public void Resolve_节点存在_连接与实例均指向该节点()
    {
        var node = new DataPlaneNode { Id = "edge-1", Name = "边缘节点" };

        var (connectionNodeId, instanceNodeId, instanceNodeName) =
            NodeDeclarationResolver.Resolve("edge-1", node);

        Assert.Equal("edge-1", connectionNodeId);
        Assert.Equal("edge-1", instanceNodeId);
        Assert.Equal("边缘节点", instanceNodeName);
    }

    [Fact]
    public void Resolve_节点不存在_连接为空_实例保留声明值供展示()
    {
        var (connectionNodeId, instanceNodeId, instanceNodeName) =
            NodeDeclarationResolver.Resolve("ghost", null);

        // fail-closed：连接侧 null，快照推送判定与广播分组都走连接态，隧道路由不泄漏
        Assert.Null(connectionNodeId);
        // 实例内存态保留声明值 → UI danger 徽标「节点不存在」
        Assert.Equal("ghost", instanceNodeId);
        Assert.Null(instanceNodeName);
    }
}
