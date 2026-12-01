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
            new() { Id = ConnectionIds.DefaultNode, Name = "默认节点" },
            new() { Id = "edge-1", Name = "边缘" },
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

        var edge = Assert.Single(nodes, n => n.Id == "edge-1");
        Assert.Equal(2, edge.InstanceCount);
        Assert.Equal(1, edge.OnlineCount);

        var fallback = Assert.Single(nodes, n => n.Id == ConnectionIds.DefaultNode);
        Assert.Equal(0, fallback.InstanceCount);
        Assert.Equal(0, fallback.OnlineCount);
    }

    [Fact]
    public async Task GetNodes_无实例时全部归零()
    {
        _db.Setup(d => d.GetNodesAsync()).ReturnsAsync(new List<DataPlaneNode>
        {
            new() { Id = ConnectionIds.DefaultNode, Name = "默认节点" },
        });
        _instances.Setup(i => i.GetInstancesAsync()).ReturnsAsync(new GatewayInstanceListResponse());

        var result = await CreateController().GetNodes();
        var nodes = Assert.IsAssignableFrom<OkObjectResult>(result.Result).Value
            as IReadOnlyList<DataPlaneNode>;

        var node = Assert.Single(nodes!);
        Assert.Equal(0, node.InstanceCount);
        Assert.Equal(0, node.OnlineCount);
    }
}
