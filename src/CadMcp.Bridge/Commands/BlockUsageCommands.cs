using CadMcp.Shared.Envelope;

namespace CadMcp.Bridge.Commands;

/// <summary>v1.1 Track1.2 增量 — get_block_usage_stats（C 族只读）：真实现走壳 CadOps.GetBlockUsageStats——直通分支分发（此类仅为命令表注册占位）</summary>
public sealed class GetBlockUsageStatsCommand : IAcadCommand
{
    public string Name => "get_block_usage_stats";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("get_block_usage_stats — 直通分支分发（CadOps.GetBlockUsageStats）");
}

/// <summary>v1.1 Track1.2 增量 — delete_block_definition（B 族写门禁）：真实现走壳 CadOps.DeleteBlockDefinition——直通分支分发（此类仅为命令表注册占位）</summary>
public sealed class DeleteBlockDefinitionCommand : IAcadCommand
{
    public string Name => "delete_block_definition";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("delete_block_definition — 直通分支分发（CadOps.DeleteBlockDefinition）");
}

/// <summary>v1.1 Track1.3 增量 — purge_drawing（B 族写门禁）：真实现走壳 CadOps.PurgeDrawing——直通分支分发（此类仅为命令表注册占位）。
/// 白盒清理：未引用块定义+空图层双符号表；dry_run 默认 true——快照清单先行，人确认后再执行。</summary>
public sealed class PurgeDrawingCommand : IAcadCommand
{
    public string Name => "purge_drawing";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("purge_drawing — 直通分支分发（CadOps.PurgeDrawing）");
}
