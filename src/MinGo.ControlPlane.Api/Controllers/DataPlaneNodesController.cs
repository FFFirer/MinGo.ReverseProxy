using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MinGo.ControlPlane.Api.GrpcServices;
using MinGo.Core.Entities;
using MinGo.Core.Interfaces;
using MinGo.Core.Models;

namespace MinGo.ControlPlane.Api.Controllers;

/// <summary>
/// 数据面节点（接入通道资产）：路由按 <c>node:&lt;Key&gt;</c> 引用（Key 为人类可读业务标识），
/// 数据面 Agent 通过 <c>Agent:NodeId</c> 声明归属（值同为 Key），控制面连接时收集声明。
/// 未声明或声明未知节点的实例不推送配置（fail-closed）。
/// </summary>
[ApiController]
[Route("api/data-plane-nodes")]
[Authorize]
public class DataPlaneNodesController : ControllerBase
{
    private readonly IApiDbService _apiDbService;
    private readonly IGatewayInstanceService _instanceService;
    private readonly DataPlaneConnectionManager _connectionManager;
    private readonly ConfigReplicationService _configReplication;
    private readonly ILogger<DataPlaneNodesController> _logger;

    public DataPlaneNodesController(
        IApiDbService apiDbService,
        IGatewayInstanceService instanceService,
        DataPlaneConnectionManager connectionManager,
        ConfigReplicationService configReplication,
        ILogger<DataPlaneNodesController> logger)
    {
        _apiDbService = apiDbService;
        _instanceService = instanceService;
        _connectionManager = connectionManager;
        _configReplication = configReplication;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DataPlaneNode>>> GetNodes()
    {
        var nodes = await _apiDbService.GetNodesAsync();

        // 实例数/在线数来自内存注册表的声明归集（同一数据源，避免分配表口径残留）
        var countsByNode = (await _instanceService.GetInstancesAsync()).Instances
            .Where(i => !string.IsNullOrEmpty(i.NodeId))
            .GroupBy(i => i.NodeId)
            .ToDictionary(
                g => g.Key,
                g => (InstanceCount: g.Count(),
                      OnlineCount: g.Count(x => x.Status == GatewayInstanceStatus.Online)));

        foreach (var node in nodes)
        {
            var counts = countsByNode.GetValueOrDefault(node.Key);
            node.InstanceCount = counts.InstanceCount;
            node.OnlineCount = counts.OnlineCount;
        }

        return Ok(nodes);
    }

    [HttpPost]
    public async Task<ActionResult<DataPlaneNode>> CreateNode([FromBody] NodeCreateRequest? request)
    {
        var key = request?.Key?.Trim();
        var name = request?.Name?.Trim();

        if (string.IsNullOrEmpty(key))
            return BadRequest(new { message = "节点标识不能为空" });
        if (key.Any(char.IsWhiteSpace) || key.Contains('/'))
            return BadRequest(new { message = "节点标识不能包含空白或斜杠" });
        if (string.IsNullOrEmpty(name))
            return BadRequest(new { message = "节点名称不能为空" });

        var created = await _apiDbService.CreateNodeAsync(key, name);
        if (created == null)
            return Conflict(new { message = $"节点标识 {key} 已存在" });

        return CreatedAtAction(nameof(GetNodes), new { key = created.Key }, created);
    }

    [HttpPut("{key}")]
    public async Task<ActionResult<DataPlaneNode>> RenameNode(string key, [FromBody] NodeNameRequest? request)
    {
        var name = request?.Name?.Trim();
        if (string.IsNullOrEmpty(name))
            return BadRequest(new { message = "节点名称不能为空" });

        var updated = await _apiDbService.RenameNodeAsync(key, name);
        if (updated == null) return NotFound(new { message = $"节点 {key} 不存在" });

        // 同步已绑定实例的内存展示名（路由按 Key 引用，重命名不影响下发的规则集）
        await RefreshInMemoryNodeAsync(key, name);
        return Ok(updated);
    }

    [HttpDelete("{key}")]
    public async Task<IActionResult> DeleteNode(string key)
    {
        if (key == ConnectionIds.DefaultNode)
            return BadRequest(new { message = "默认节点不可删除" });

        var result = await _apiDbService.DeleteNodeAsync(key);
        if (result == null)
            return NotFound(new { message = $"节点 {key} 不存在" });

        if (!result.Deleted)
        {
            // fail-closed：被路由引用时不级联删除，返回引用清单让运维先改路由
            return Conflict(new
            {
                message = $"节点仍被 {result.ReferencingRouteNames.Count} 条路由引用，请先调整这些路由的接入通道",
                routes = result.ReferencingRouteNames
            });
        }

        // 声明该节点的实例转未知态：连接侧解绑（fail-closed），推空快照清残留；
        // 声明仍在 Agent 侧，下次重连依旧告警，直至修正 Agent__NodeId 或重建节点
        var affected = (await _instanceService.GetInstancesAsync()).Instances
            .Where(i => i.NodeId == key)
            .Select(i => i.InstanceId)
            .ToList();
        foreach (var instanceId in affected)
        {
            _connectionManager.SetNode(instanceId, null);
            await _instanceService.UpdateInstanceNodeAsync(instanceId, key, null);
            await _configReplication.BroadcastConfigToDataPlaneAsync(instanceId);
        }

        return NoContent();
    }

    private async Task RefreshInMemoryNodeAsync(string nodeKey, string newName)
    {
        var affected = (await _instanceService.GetInstancesAsync()).Instances
            .Where(i => i.NodeId == nodeKey)
            .Select(i => i.InstanceId)
            .ToList();
        foreach (var instanceId in affected)
            await _instanceService.UpdateInstanceNodeAsync(instanceId, nodeKey, newName);
    }

    public class NodeNameRequest
    {
        public string? Name { get; set; }
    }

    public class NodeCreateRequest
    {
        /// <summary>人类可读业务标识（路由 node:&lt;Key&gt; 与 Agent__NodeId 的引用值，创建后不可改）。</summary>
        public string? Key { get; set; }

        public string? Name { get; set; }
    }
}
