using CadMcp.Server.Config;
using CadMcp.Server.Client;
using CadMcp.Server.Policies;
using CadMcp.Shared.Envelope;

namespace CadMcp.Server.Orchestration;

/// <summary>⑥ LoggedCall 六步的结果（⑥输出：派单到薄桥 / 折返 McpException）</summary>
public sealed class LoggedCallResult
{
    public required bool PassedGates { get; init; }
    public string? GateErrorCode { get; init; }
    public required List<string> StepLog { get; init; }         // 六步日志（LoggedCall 语义——可观测）
    public string? BoundCapture { get; init; }                  // ④ Capture 惰性绑定结果
    public required object? DispatchPayload { get; init; }      // SendBoundAsync 的负载（测试替身捕获）
    public McpError? FoldedError { get; init; }                 // ⑧ 折返错误
}

/// <summary>SDP §7.1.4⑥⑧ — LoggedCall 六步 + 折返（M2.0-D6）</summary>
public static class LoggedCall
{
    /// <summary>测试替身接口（SendBoundAsync 真实版在 M2.2 PluginClient——此处抽象）</summary>
    public interface ISendBoundAsync
    {
        /// <summary>④目录单推（≤3 重试不阻塞）+ SendBoundAsync 派单</summary>
        object? Send(string bridgeCommand, Dictionary<string, object> payload);
    }

    /// <summary>六步真数据载体（D4 联动——Resolver 结果+Binding 引用）</summary>
    public sealed class TargetBindingOwner
    {
        public TargetBinding? Binding { get; init; }
        public string? Pid { get; init; }
        public string? DocumentId { get; init; }
    }

    /// <summary>六步编排（⑥过程句逐字落地）</summary>
    public static LoggedCallResult Run(
        string toolName, Dictionary<string, object> args,
        DwgMcpConfig cfg, ISendBoundAsync sender,
        TargetBindingOwner? owner = null,
        Func<string, McpError>? clientFold = null)   // ⑧ Client 层折返注入
    {
        var log = new List<string>();

        // ① 只读闸
        var v1 = CallGates.Check(toolName, cfg);
        log.Add($"①只读闸: {v1}");
        if (v1 != GateVerdict.Pass)
            return new LoggedCallResult { PassedGates = false, GateErrorCode = CallGates.ErrorCode(v1), StepLog = log, DispatchPayload = null };

        // ② 代码闸
        log.Add($"②代码闸: {(cfg.SendCodeEnabled ? "开(占位)" : "关")}");
        // ③ 测试注入（测试钩子位——生产恒空）
        log.Add("③测试注入: 无");
        // ④ Capture 惰性绑定（真调 Binding.Capture——M2.1-D2 组件接入）
        if (owner is not null && owner.Binding is not null)
        {
            owner.Binding.Capture(owner.Pid!, owner.DocumentId!);
            log.Add($"④Capture: pid={owner.Pid} doc={owner.DocumentId}");
        }
        else
        {
            log.Add("④Capture: 惰性（无 Binding 场景——查询类直通）");
        }
        // ⑤ 目录单推（≤3 重试不阻塞——server 目录注册属 M2.4 波 1 前置，此处占位如实）
        log.Add("⑤目录单推: ≤3 重试不阻塞（M2.4 波 1 接入——目录站 listing）");
        // ⑤.5 发送前 Validate（⑬字节出栈前最后一道——M2.1-D4 联动接线）
        // （真 Binding 接入由 M2.2 宿主调用侧传入——此处保留扩展点：⑥步内部 Validate 在 Sender 实现里）
        // ⑥ SendBoundAsync
        var cmd = Mapping.ToolCommandMap.ToBridgeCommand(toolName);
        log.Add($"⑥SendBoundAsync: {toolName} → {cmd}");
        log.Add($"⑥id: {CadMcp.Shared.Provenance.MintId("call")}");
        object? payload;
        try
        {
            payload = sender.Send(cmd, args);
        }
        catch (Exception ex) when (ex.Message.Contains("TARGET_CHANGED") ||
                                   ex.Message.Contains("AMBIGUOUS_TARGET") ||
                                   ex.Message.Contains("TARGET_NOT_FOUND"))
        {
            // ⑧ 折返：Client 层错误 → McpException（文案=处置建议——§4.5-D.1 矩阵）
            var folded = clientFold?.Invoke(ex.Message)
                ?? new McpError { Code = ex.Message, Message = ex.Message, Recovery = "按失败处置矩阵处理" };
            log.Add($"⑧折返: {folded.Code}");
            return new LoggedCallResult { PassedGates = true, StepLog = log, DispatchPayload = null, FoldedError = folded };
        }

        return new LoggedCallResult { PassedGates = true, StepLog = log, DispatchPayload = payload };
    }
}
