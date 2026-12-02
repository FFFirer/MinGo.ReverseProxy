using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MinGo.ControlPlane.Api.Controllers;
using MinGo.ControlPlane.Api.GrpcServices;
using MinGo.Core.Entities;
using MinGo.Core.Interfaces;
using MinGo.Core.Models;
using Moq;

namespace MinGo.ControlPlane.Api.Tests;

/// <summary>
/// 节点列表的实例数/在线数按内存注册表的声明归集（同一数据源），
/// 覆盖：已解析节点计数、未知节点声明不落节点行、未声明实例不计数。
/// </summary>
public class DataPlaneNodesControllerTests
{
    private readonly Mock<IApiDbService> _db = new();
    private readonly Mock<IGatewayInstanceService> _instances = new();
    private readonly Mock<IServiceScopeFactory> _scopeFactory = new();
    private readonly DataPlaneConnectionManager _connections =
        new(NullLogger<DataPlaneConnectionManager>.Instance);

    private DataPlaneNodesController CreateController() => new(
        _db.Object,
        _instances.Object,
        _connections,
        new ConfigReplicationService(
            _scopeFactory.Object,
            _connections,
            _instances.Object,
            NullLogger<ConfigReplicationService>.Instance),
        NullLogger<DataPlaneNodesController>.Instance);

    private static GatewayInstanceResponse Instance(
        string id, string nodeId, GatewayInstanceStatus status) => new()
    {
        InstanceId = id,
        NodeId = nodeId,
        NodeName = string.Empty,
        Status = status,
    };

    [Fact]
    public async Task GetNodes_按声明归集实例数与在线数()
    {
        _db.Setup(d => d.GetNodesAsync()).ReturnsAsync(new List<DataPlaneNode>
        {
            new() { Key = ConnectionIds.DefaultNode, Id = "00000000-0000-0000-0000-000000000001", Name = "默认节点" },
            new() { Key = "edge-1", Id = "a1b2c3d4-0000-0000-0000-000000000002", Name = "边缘" },
        });
        _instances.Setup(i => i.GetInstancesAsync()).ReturnsAsync(new GatewayInstanceListResponse
        {
            Instances =
            [
                Instance("dp-a", "edge-1", GatewayInstanceStatus.Online),
                Instance("dp-b", "edge-1", GatewayInstanceStatus.Offline),
                // 声明未知节点：不落任何节点行（UI 上实例行仍展示 danger 徽标）
                Instance("dp-c", "ghost", GatewayInstanceStatus.Online),
                // 未声明：不计数
                Instance("dp-d", "", GatewayInstanceStatus.Online),
            ],
        });

        var result = await CreateController().GetNodes();
        var nodes = Assert.IsAssignableFrom<OkObjectResult>(result.Result).Value
            as IReadOnlyList<DataPlaneNode>;

        Assert.NotNull(nodes);
        Assert.Equal(2, nodes.Count);

        var edge = Assert.Single(nodes, n => n.Key == "edge-1");
        Assert.Equal(2, edge.InstanceCount);
        Assert.Equal(1, edge.OnlineCount);

        var fallback = Assert.Single(nodes, n => n.Key == ConnectionIds.DefaultNode);
        Assert.Equal(0, fallback.InstanceCount);
        Assert.Equal(0, fallback.OnlineCount);
    }

    [Fact]
    public async Task GetNodes_无实例时全部归零()
    {
        _db.Setup(d => d.GetNodesAsync()).ReturnsAsync(new List<DataPlaneNode>
        {
            new() { Key = ConnectionIds.DefaultNode, Id = "00000000-0000-0000-0000-000000000001", Name = "默认节点" },
        });
        _instances.Setup(i => i.GetInstancesAsync()).ReturnsAsync(new GatewayInstanceListResponse());

        var result = await CreateController().GetNodes();
        var nodes = Assert.IsAssignableFrom<OkObjectResult>(result.Result).Value
            as IReadOnlyList<DataPlaneNode>;

        var node = Assert.Single(nodes!);
        Assert.Equal(0, node.InstanceCount);
        Assert.Equal(0, node.OnlineCount);
    }

    [Fact]
    public async Task CreateNode_指定Key与名称_返回201()
    {
        _db.Setup(d => d.CreateNodeAsync("edge-1", "边缘")).ReturnsAsync(new DataPlaneNode
        {
            Key = "edge-1",
            Id = "a1b2c3d4-0000-0000-0000-000000000002",
            Name = "边缘",
        });

        var result = await CreateController().CreateNode(new DataPlaneNodesController.NodeCreateRequest
        {
            Key = " edge-1 ",
            Name = " 边缘 ",
        });

        var created = Assert.IsType<CreatedAtActionResult>(result.Result);
        var node = Assert.IsType<DataPlaneNode>(created.Value);
        Assert.Equal("edge-1", node.Key);
        Assert.Equal("边缘", node.Name);
        _db.Verify(d => d.CreateNodeAsync("edge-1", "边缘"), Times.Once);
    }

    [Fact]
    public async Task CreateNode_Key已存在_返回409()
    {
        _db.Setup(d => d.CreateNodeAsync("edge-1", "边缘")).ReturnsAsync((DataPlaneNode?)null);

        var result = await CreateController().CreateNode(new DataPlaneNodesController.NodeCreateRequest
        {
            Key = "edge-1",
            Name = "边缘",
        });

        Assert.IsType<ConflictObjectResult>(result.Result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateNode_Key缺失_返回400(string? key)
    {
        var result = await CreateController().CreateNode(new DataPlaneNodesController.NodeCreateRequest
        {
            Key = key,
            Name = "边缘",
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        _db.Verify(d => d.CreateNodeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData("edge 1")]
    [InlineData("edge/1")]
    public async Task CreateNode_Key含空白或斜杠_返回400(string key)
    {
        var result = await CreateController().CreateNode(new DataPlaneNodesController.NodeCreateRequest
        {
            Key = key,
            Name = "边缘",
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        _db.Verify(d => d.CreateNodeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CreateNode_名称为空_返回400()
    {
        var result = await CreateController().CreateNode(new DataPlaneNodesController.NodeCreateRequest
        {
            Key = "edge-1",
            Name = "  ",
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task RenameNode_按Key重命名_返回200()
    {
        _db.Setup(d => d.RenameNodeAsync("edge-1", "新名字")).ReturnsAsync(new DataPlaneNode
        {
            Key = "edge-1",
            Id = "a1b2c3d4-0000-0000-0000-000000000002",
            Name = "新名字",
        });
        _instances.Setup(i => i.GetInstancesAsync()).ReturnsAsync(new GatewayInstanceListResponse());

        var result = await CreateController().RenameNode("edge-1",
            new DataPlaneNodesController.NodeNameRequest { Name = " 新名字 " });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var node = Assert.IsType<DataPlaneNode>(ok.Value);
        Assert.Equal("edge-1", node.Key);
        Assert.Equal("新名字", node.Name);
        _db.Verify(d => d.RenameNodeAsync("edge-1", "新名字"), Times.Once);
    }

    [Fact]
    public async Task RenameNode_节点不存在_返回404()
    {
        _db.Setup(d => d.RenameNodeAsync("ghost", "新名字")).ReturnsAsync((DataPlaneNode?)null);

        var result = await CreateController().RenameNode("ghost",
            new DataPlaneNodesController.NodeNameRequest { Name = "新名字" });

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }
}
