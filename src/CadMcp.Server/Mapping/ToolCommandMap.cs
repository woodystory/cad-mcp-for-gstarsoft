using CadMcp.Shared.Contract;

namespace CadMcp.Server.Mapping;

/// <summary>SDP §7.1.4⑦ — 工具名↔命令名映射（M2.0-D3）：acad_ 前缀剥离，消费 M1.1 契约锁定表</summary>
public static class ToolCommandMap
{
    /// <summary>server 工具名 → 薄桥命令名（acad_health → health）</summary>
    public static string ToBridgeCommand(string toolName)
    {
        const string prefix = "acad_";
        if (!toolName.StartsWith(prefix, StringComparison.Ordinal))
            throw new ArgumentException($"工具名缺少 acad_ 前缀: {toolName}");
        return toolName[prefix.Length..];
    }

    /// <summary>反向：薄桥命令名 → server 工具名</summary>
    public static string ToToolName(string bridgeCommand) => $"acad_{bridgeCommand}";

    /// <summary>完整性：映射表 42 条双侧逐一往返一致（一致性测试②复用）</summary>
    public static bool VerifyAllMappings(out List<string> failures)
    {
        failures = new List<string>();
        foreach (var (tool, cmd) in ToolCommandRegistry.All)
        {
            var rt = ToToolName(ToBridgeCommand(tool));
            if (rt != tool) failures.Add($"{tool}: 往返 {rt} ≠ 原");
            if (ToBridgeCommand(rt) != cmd) failures.Add($"{tool}: 命令 {ToBridgeCommand(rt)} ≠ {cmd}");
        }
        return failures.Count == 0;
    }
}
