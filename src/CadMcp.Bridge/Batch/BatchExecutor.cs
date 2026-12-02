using CadMcp.Shared.Envelope;

namespace CadMcp.Bridge.Batch;

/// <summary>SDP §4.4-E / 薄桥⑪-⑬ — 六禁 preflight + 逐项执行 + 回执汇总（暂停态三选项）</summary>
public sealed class BatchExecutor
{
    /// <summary>薄桥⑪ 六禁 preflight（任一命中整批拒绝且未启动）</summary>
    public McpError? Preflight(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑪");

    /// <summary>薄桥⑫ 逐项执行（硬失败→事务暂停呈报三选项）</summary>
    public McpResponse ExecuteOps(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑫");

    /// <summary>薄桥⑬ 回执汇总（paused/committed/rolled_back/partial 四态）</summary>
    public McpResponse Summarize(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑬");
}
