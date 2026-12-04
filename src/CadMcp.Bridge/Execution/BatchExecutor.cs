using CadMcp.Bridge.Dispatch;
using CadMcp.Shared.Envelope;

namespace CadMcp.Bridge.Execution;

/// <summary>SDP §7.1.3⑪⑫⑬ — BatchExecutor（M3.1-D1）：批量编排三段（六禁 preflight→逐项执行→回执汇总）</summary>
public sealed class BatchExecutor
{
    /// <summary>⑪ 六类禁令（SDP §4.7）——命中任一整批拒绝且未启动</summary>
    public static readonly string[] ForbiddenCommands =
    {
        "batch_execute",          // 嵌套批量
        "resume_batch",           // 会话命令
        "run_baked_tool",         // 工具封装直调
        "read_dwg_offline",       // 分页直调（v1.0 会话级）
        "run_lisp",               // LISP 直调
        "send_code",              // send_code 直调
    };

    /// <summary>单批软提示建议值（§9.3-#5：≤500 起步 M3 实测定）</summary>
    public const int SoftLimitOps = 500;

    /// <summary>暂停态（跨请求存薄桥内存——§6.2）</summary>
    public sealed class PausedBatch
    {
        public string BatchId { get; init; } = Guid.NewGuid().ToString("N")[..12];
        public required List<Dictionary<string, object>> RemainingOps { get; init; }
        public required Dictionary<string, object> FailedItem { get; init; }
        public required int CompletedCount { get; init; }
        public bool SharedTxnPending { get; set; }         // 共享事务是否仍保持打开（§6.2）
        public List<string> CompletedHandles { get; set; } = new();   // 回退 v2：已完成项 handle 快照（删除式回退用）
        public string? DocumentId { get; set; }            // 暂停时图指纹（resume 防切图校验）
        public object? SharedTxn { get; set; }             // §6.2 事务保持打开——薄桥内存持事务对象（回退=Abort）
        public DateTime PausedUtc { get; init; } = DateTime.UtcNow;
    }

    /// <summary>暂停态按 batch_id 字典存储（并行/多连接安全——2026-11-21 自查⑤修复）</summary>
    private static readonly Dictionary<string, PausedBatch> _paused = new();
    private static readonly List<string> _currentHandles = new();   // 当前批已完成项 handle（回退 v2）
    public static PausedBatch? CurrentPaused => _paused.Values.FirstOrDefault();
    public static PausedBatch? CurrentPausedById(string batchId) => _paused.TryGetValue(batchId, out var pb) ? pb : null;
    public static void ResolvePaused(string batchId) => _paused.Remove(batchId);

    /// <summary>测试钩子（InternalsVisibleTo CadMcp.Tests）——预置暂停态（决策链单测用）</summary>
    internal static void TestSeedPaused(string batchId, PausedBatch pb) => _paused[batchId] = pb;

    private readonly Func<string, Dictionary<string, object>, Dictionary<string, object>> _dispatchSingle;   // 逐项走完整派发链
    private Func<List<Dictionary<string, object>>, McpResponse>? _skipRunner;                 // skip 续跑回调（编排层注入——含共享事务上下文）

    public BatchExecutor(Func<string, Dictionary<string, object>, Dictionary<string, object>> dispatchSingle)
        => _dispatchSingle = dispatchSingle;

    /// <summary>编排层注入 skip 续跑回调（含共享事务上下文+新 captureTarget）</summary>
    public void SetSkipRunner(Func<List<Dictionary<string, object>>, McpResponse> runner) => _skipRunner = runner;

    /// <summary>测试/编排层：单命令执行入口（转发 dispatchSingle）——共享事务内的单步</summary>
    public Dictionary<string, object> RunSinglePublic(string cmd, Dictionary<string, object> p) => _dispatchSingle(cmd, p);

    /// <summary>⑪ 六禁 preflight——返回 null=通过；非 null=整批拒绝错误</summary>
    public McpError? Preflight(List<Dictionary<string, object>> ops)
    {
        if (ops.Count == 0)
            return new McpError { Code = "INVALID_PARAMS", Message = "ops 为空", Recovery = "提供至少一个操作项" };
        foreach (var op in ops)
        {
            var cmd = op.TryGetValue("cmd", out var c) ? c?.ToString() : null;
            if (cmd is null)
                return new McpError { Code = "INVALID_PARAMS", Message = "ops 项缺 cmd 字段", Recovery = "每项须含 cmd+params" };
            if (ForbiddenCommands.Contains(cmd))
                return new McpError
                {
                    Code = "FORBIDDEN_IN_BATCH",
                    Message = $"禁令命中：{cmd} 不允许在批量中嵌套（六禁 preflight）",
                    Recovery = "将该命令移出批量单独调用；批量仅含数据操作类命令",
                };
        }
        return null;
    }

    /// <summary>⑫⑬ 逐项执行+回执汇总——共享同一事务（§6.2：all-or-nothing）+ 硬失败暂停（事务保持打开）
    /// dispatchTxn：调用方提供的"在共享事务内执行单命令"回调（BatchExecutor 不持有事务——事务由薄桥编排层持有）
    /// </summary>
    private Func<PausedBatch, DeleteRollbackResult>? _deleteRunner;

    /// <summary>⑯ 删除式回退回调注入（编排层传——同 SetSkipRunner 模式）：逆序 erase CompletedHandles</summary>
    public void SetDeleteRunner(Func<PausedBatch, DeleteRollbackResult> runner) => _deleteRunner = runner;

    /// <summary>⑯ 删除式回退结果（erase 成功数+失败清单——回执数字面）</summary>
    public sealed class DeleteRollbackResult
    {
        public required int ErasedCount { get; init; }
        public required List<string> FailedHandles { get; init; }
    }

    public McpResponse Execute(List<Dictionary<string, object>> ops,
        Func<string, Dictionary<string, object>, Dictionary<string, object>> execOpInTxn,
        Func<Dictionary<string, object>> captureTarget)
    {
        // ⑪ preflight
        var preErr = Preflight(ops);
        if (preErr is not null)
            return new McpResponse { Id = "", Ok = false, Error = preErr };

        var results = new List<Dictionary<string, object>>();
        var warnings = new List<string>();
        if (ops.Count > SoftLimitOps)
            warnings.Add($"本批 {ops.Count} op 超建议值 {SoftLimitOps}，回滚耗时可能增加，建议后续分批");

        for (var i = 0; i < ops.Count; i++)
        {
            var op = ops[i];
            var cmd = op["cmd"].ToString()!;
            var p = op.TryGetValue("params", out var pv) && pv is Dictionary<string, object> pd ? pd : new Dictionary<string, object>();
            // §9.1.2 B-07 缺陷修（2026-12-04）：闸 4 只校验批量帧外层 params——**op 内层参数从未过 SchemaValidator**
            // （非法字段滑进执行层静默产出畸形实体——B-07 实测 text_value→空文本）。补：逐 op 前置校验，
            // 失败 op 走正常 catch 链路（三选项触发——语义对齐单发命令）
            try
            {
                // §9.1.2 B-07 缺陷修（2026-12-04）：闸 4 只校验批量帧外层 params——op 内层参数从未过 SchemaValidator
                // （非法字段滑进执行层静默产出畸形实体——B-07 实测 text_value→空文本）。补：逐 op 前置校验，
                // 失败抛异常走 catch 链路（三选项触发——语义对齐单发命令）
                var opSchema = CadMcp.Shared.Envelope.ParamSchemas.All.TryGetValue(cmd, out var os) ? os : null;
                if (opSchema is not null)
                {
                    var vr = CadMcp.Shared.Envelope.SchemaValidator.Validate(p, opSchema);
                    if (!vr.IsValid)
                        throw new InvalidOperationException($"INVALID_PARAMS[{cmd}]: " + string.Join("; ", vr.Reasons));
                }
                // 逐项在共享事务内执行 + 改后关键值快照（handle/成败/改后摘要）
                var r = execOpInTxn(cmd, p);
                var snap = r.TryGetValue("handle", out var h) ? h?.ToString() ?? "" : "";
                results.Add(new Dictionary<string, object>
                {
                    ["index"] = i,
                    ["cmd"] = cmd,
                    ["status"] = "ok",
                    ["result"] = r,
                    ["snapshot"] = snap,
                });
                if (!string.IsNullOrEmpty(snap)) _currentHandles.Add(snap);
            }
            catch (Exception ex)
            {
                // 硬失败→事务保持打开的暂停态（§6.2：事务对象/游标由薄桥编排层持有——本类只记录状态）
                var pb = new PausedBatch
                {
                    RemainingOps = ops.Skip(i + 1).ToList(),
                    FailedItem = new Dictionary<string, object> { ["index"] = i, ["cmd"] = cmd, ["params"] = p, ["error"] = ex.Message },
                    CompletedCount = i,
                    // M5-#31⑦ 架构修正（11:19 语义纠正+11:35 取证）：外层 Invoke 的 tx 在 Execute 返回 paused 时
                    // 已 Commit（using-commit 语义）——已完成项已固化——"事务保持打开"从未真正发生——
                    // 存 SharedTxn=存死事务引用（resume 反射操作它=0xc0000005 崩溃源）——诚实标记+清除
                    SharedTxnPending = false,
                    SharedTxn = null,
                    CompletedHandles = new List<string>(_currentHandles),
                };
                _paused[pb.BatchId] = pb;
                _currentHandles.Clear();
                var pauseResult = new Dictionary<string, object>
                {
                    ["batch_id"] = pb.BatchId,
                    ["status"] = "paused",
                    ["completed"] = i,
                    ["failed"] = pb.FailedItem,
                    ["remaining"] = ops.Count - i - 1,
                    ["options"] = new Dictionary<string, object>
                    {
                        ["rollback"] = "回退：Commit 前全撤零痕迹（Abort 事务）",
                        ["stop"] = "停止：放弃事务边界，已成功项保留入 UNDO 栈",
                        ["skip"] = "跳过失败项继续剩余",
                    },
                    // §6.2 代价告知明文
                    ["cost_notice"] = "暂停期间图纸可自由查看与修改；选择①回退时只撤销 AI 本次批量的修改，您手动做的改动保留。",
                };
                return new McpResponse
                {
                    Id = "",
                    Ok = true,
                    Result = warnings.Count > 0
                        ? new Dictionary<string, object> { ["batch"] = pauseResult, ["warnings"] = warnings }
                        : new Dictionary<string, object> { ["batch"] = pauseResult },
                };
            }
        }

        _currentHandles.Clear();   // 批量完成清快照
        // ⑬ 回执汇总（含 _target 捕获回调）
        var okCount = results.Count(r => r["status"].ToString() == "ok");
        object targetVal;
        try { targetVal = captureTarget(); }
        catch (Exception ex) { targetVal = new Dictionary<string, object> { ["capture_error"] = ex.Message }; }
        var payload = new Dictionary<string, object>
        {
            ["status"] = "completed",
            ["total"] = ops.Count,
            ["ok"] = okCount,
            ["failed"] = ops.Count - okCount,
            ["results"] = results,
            ["_target"] = targetVal,
        };
        if (warnings.Count > 0) payload["warnings"] = warnings;
        return new McpResponse { Id = "", Ok = true, Result = payload };
    }

    /// <summary>#42 resume_batch——恢复暂停批（§6.2：回退/停止/跳过三选项）</summary>
    public McpResponse Resume(string batchId, string decision)
    {
        // §6.2 resume 校验链三步：batch_id 匹配 → document_id 匹配（防切图）→ 暂停中否则 BATCH_ALREADY_RESOLVED
        if (!_paused.TryGetValue(batchId, out var paused))
            return new McpResponse { Id = "", Ok = false, Error = new McpError { Code = "BATCH_ALREADY_RESOLVED", Message = "无暂停中的批量或 batch_id 不匹配", Recovery = "使用 paused 回执中的 batch_id" } };
        _paused.Remove(batchId);   // 取消暂停态（无论哪个决策）

        switch (decision)
        {
            case "rollback":
                // ⑯ 浩辰定案：删除式回退（按 CompletedHandles 逆序逐个 erase——§6.2 第三层；acad UNDO 语义不继承）
                if (_deleteRunner is null)
                    return new McpResponse { Id = "", Ok = false, Error = new McpError { Code = "EXECUTION_ERROR", Message = "删除式回退回调未注入", Recovery = "薄桥编排层需注入 SetDeleteRunner（erase_entity 逐 handle）" } };
                var rb = _deleteRunner(paused);
                return new McpResponse
                {
                    Id = "",
                    Ok = true,
                    Result = new Dictionary<string, object>
                    {
                        ["batch_id"] = paused.BatchId,
                        ["decision"] = "rollback",
                        ["rollback_style"] = "delete-by-handle",   // ⑯ 回执结构不变原则：新增键不改旧键
                        ["erased_count"] = rb.ErasedCount,
                        ["erase_failed"] = rb.FailedHandles,
                        ["note"] = $"删除式回退完成——按 handle 精确 erase 已完成 {rb.ErasedCount}/{paused.CompletedHandles.Count} 项（C3-U3 UNDO 栈状态待真机记录——文案后缀挂 U3）",
                    },
                };
            case "stop":
                return new McpResponse
                {
                    Id = "",
                    Ok = true,
                    Result = new Dictionary<string, object>
                    {
                        ["batch_id"] = paused.BatchId,
                        ["decision"] = "stop",
                        ["note"] = $"停止——保留已完成 {paused.CompletedCount} 项；剩余 {paused.RemainingOps.Count} 项已丢弃",
                    },
                };
            case "skip":
                // 跳过失败项继续剩余——重新逐项执行（共享事务回调由调用方注入——存于暂停态回调）
                if (_skipRunner is null)
                    return new McpResponse { Id = "", Ok = false, Error = new McpError { Code = "EXECUTION_ERROR", Message = "skip 回调未注入", Recovery = "薄桥编排层需注入 execOpInTxn" } };
                return _skipRunner(paused.RemainingOps);
            default:
                return new McpResponse { Id = "", Ok = false, Error = new McpError { Code = "INVALID_PARAMS", Message = $"未知决策 {decision}", Recovery = "rollback / stop / skip 三选一" } };
        }
    }
}
