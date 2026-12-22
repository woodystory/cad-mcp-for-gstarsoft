using CadMcp.Bridge.Execution;
using CadMcp.Shared.Envelope;
using CadMcp.Shared.Errors;

namespace CadMcp.Bridge.Dispatch;

/// <summary>SDP §4.4-C / M1.4 — 九步流水线（parse→token→四闸→分流→执行→过滤回执）</summary>
public sealed class CommandDispatcher
{
    private readonly Dictionary<string, Commands.IAcadCommand> _commands;
    private readonly string _expectedToken;
    private readonly CadOpContext? _ctx;

    /// <summary>⑪ 挂载：两阶段协议位（§4.4-E.3——求值类 pending 存储，纯预留无行为接线；实现挂 β）
    /// 默认内存实现；β 求值族接入时由壳注入替换。</summary>
    public IPendingEvalStore PendingEvalStore { get; set; } = new InMemoryPendingEvalStore();

    public CommandDispatcher(Dictionary<string, Commands.IAcadCommand> commands, string expectedToken, CadOpContext? ctx = null)
    {
        _commands = commands;
        _expectedToken = expectedToken;
        _ctx = ctx;
    }

    /// <summary>薄桥⑥ token 比对（快速失败不进九步——unauthorized）</summary>
    public bool CheckToken(string auth, string expected) => auth == expected;

    /// <summary>薄桥⑦ 四闸（顺序执行·首个命中即拒）：run_lisp 硬拒 → send_code 占位 → 字典命中 → schema 校验</summary>
    public McpError? RunGates(McpRequest req)
    {
        // 闸 1：run_lisp 硬拒（LispExecutionPolicy——安全红线，永不放行）
        if (req.Cmd == "run_lisp")
            return new McpError { Code = "POLICY_LISP_DENIED", Message = "run_lisp 被安全策略硬拒", Recovery = "不重试（安全红线）" };

        // 闸 2：send_code 未使能占位拒（v1.0 无使能开关——恒拒）
        if (req.Cmd == "send_code")
            return new McpError { Code = "POLICY_SENDCODE_DISABLED", Message = "send_code 未使能", Recovery = "不重试（安全红线）" };

        // 闸 3：命令字典命中（未注册→unknown command）
        if (!_commands.ContainsKey(req.Cmd))
            return new McpError { Code = "UNKNOWN_COMMAND", Message = "命令未注册", Recovery = "tools/list 核对命令名" };

        // 闸 4：SchemaValidator 参数校验（INVALID_PARAMS——四闸最后一道）
        var schema = ParamSchemas.All.TryGetValue(req.Cmd, out var s) ? s : null;
        if (schema is not null)
        {
            var result = SchemaValidator.Validate(req.Params, schema);
            if (!result.IsValid)
                return new McpError
                {
                    Code = "INVALID_PARAMS",
                    Message = "参数非法: " + string.Join("; ", result.Reasons),
                    Recovery = "按 recovery 字段修正参数重试",
                };
        }
        return null;   // 四闸全过
    }

    /// <summary>薄桥⑧ 九步流水线主入口（M1.4 骨架——分流到 Handler 在 M2.3/M3.1 填实现）</summary>
    public McpResponse Dispatch(string frame)
    {
        // ① parse（NDJSON 一行 → McpRequest——解析失败 INVALID_PARAMS）
        McpRequest? req;
        try
        {
            req = EnvelopeCodec.DeserializeRequest(frame);
        }
        catch (System.Text.Json.JsonException)
        {
            return new McpResponse { Id = "", Ok = false, Error = new McpError { Code = "INVALID_PARAMS", Message = "信封解析失败", Recovery = "检查 NDJSON 格式" } };
        }
        if (req is null)
            return new McpResponse { Id = "", Ok = false, Error = new McpError { Code = "INVALID_PARAMS", Message = "信封为空", Recovery = "检查帧内容" } };

        // ② token 比对（⑥）
        if (!CheckToken(req.AuthToken, _expectedToken))
            return new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "unauthorized", Message = "鉴权 token 不符", Recovery = "读发现文件取正确 token 重试" } };

        // ③ 四闸（⑦）
        var gateError = RunGates(req);
        if (gateError is not null)
            return new McpResponse { Id = req.Id, Ok = false, Error = gateError };

        // ④⑤ 双重校验（⑨——锁外 preflight；锁内复验由 DocumentInvoker.Invoke 内承担，M1.5 接入）
        if (!Revalidate(req))
            // 语义修正（M2.3 自查③）：缺 target=绑定未确认（TARGET_UNCONFIRMED——指引"先验证再写"）；
            // TARGET_CHANGED 保留给"有 target 但已变化"（generation/PID 复用——DocumentInvoker 锁内复验路径）
            return new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "TARGET_UNCONFIRMED", Message = "写命令缺少目标绑定信息", Recovery = "先 gcad_health 验证实例与活动图，再重发写命令" } };

        // ⑥ 分流执行（命令表命中 → Handler.Execute——M1.5-3 端到端：经 Executor 入队+Invoker 事务）
        var handler = _commands[req.Cmd];
        McpResponse resp;
        try
        {
            resp = handler.Execute(req);
        }
        catch (NotImplementedException) when (_ctx?.CadOp is not null && (req.Cmd == "batch_execute" || req.Cmd == "resume_batch"))
        {
            // M3.1-D1 真机接线 v2（T2 实证修正）：**共享单事务**——整批包在 Invoke(tx=>...) 里，暂停时 tx 存薄桥内存（§6.2 事务保持打开）
            // 19c 修正（2026-12-03 盲区二）：浩辰无 COM marshal——本分支原在收单线程直接 Invoke（tid=12 取文档 null，batch 首帧即败）。
            // 整体投递主线程（⑫ WinForms.Timer 链 ExecuteOnMainThread）——与 C 族同链；事务/暂停态跨请求语义不变。
            resp = _ctx.Executor.ExecuteOnMainThread<McpResponse>(() =>
            {
                McpResponse innerResp = null!;
                try
            {
                if (req.Cmd == "batch_execute")
                {
                    var opsEl = (System.Text.Json.JsonElement)req.Params!["ops"];
                    var ops = new List<Dictionary<string, object>>();
                    foreach (var opEl in opsEl.EnumerateArray())
                    {
                        var op = new Dictionary<string, object>();
                        foreach (var prop in opEl.EnumerateObject())
                        {
                            if (prop.Name == "params")
                                op["params"] = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(prop.Value.GetRawText()) ?? new Dictionary<string, object>();
                            else
                                op[prop.Name] = prop.Value.GetString() ?? prop.Value.GetRawText();
                        }
                        ops.Add(op);
                    }
                            innerResp = _ctx.Invoker.Invoke<object>(
                        tx =>
                        {
                            var executor = new Execution.BatchExecutor((cmd, p) =>
                            {
                                var r = _ctx.CadOp(cmd, p);
                                return r is Dictionary<string, object> dd ? dd : new Dictionary<string, object> { ["raw"] = r };
                            });
                            executor.SetSkipRunner(remaining =>
                            {
                                var ex2 = new Execution.BatchExecutor((cmd2, p2) =>
                                {
                                    var r2 = _ctx.CadOp(cmd2, p2);
                                    return r2 is Dictionary<string, object> d2 ? d2 : new Dictionary<string, object> { ["raw"] = r2 };
                                });
                                return ex2.Execute(remaining,
                                    (cmd2, p2) => { var r3 = _ctx.CadOp(cmd2, p2); return r3 is Dictionary<string, object> d3 ? d3 : new Dictionary<string, object> { ["raw"] = r3 }; },
                                    () => _ctx.CadOp("_target_stamp", new Dictionary<string, object>()) as Dictionary<string, object> ?? new Dictionary<string, object>());
                            });
                            // ⑯ 删除式回退接线（19c 审计注记兑现）：逆序 erase CompletedHandles——经 CadOps erase_entity（事务上下文内）
                            executor.SetDeleteRunner(pb =>
                            {
                                var erased = 0;
                                var failed = new List<string>();
                                foreach (var h in pb.CompletedHandles.AsEnumerable().Reverse())
                                {
                                    try
                                    {
                                        var r = _ctx.CadOp("erase_entity", new Dictionary<string, object> { ["handle"] = h });
                                        if (r is Dictionary<string, object> rd && (!rd.TryGetValue("ok", out var okv) || okv is true || okv?.ToString() == "True"))
                                            erased++;
                                        else
                                            failed.Add(h);
                                    }
                                    catch { failed.Add(h); }
                                }
                                return new Execution.BatchExecutor.DeleteRollbackResult { ErasedCount = erased, FailedHandles = failed };
                            });
                            var result = executor.Execute(ops,
                                (cmd, p) => { var r = _ctx.CadOp(cmd, p); return r is Dictionary<string, object> d ? d : new Dictionary<string, object> { ["raw"] = r }; },
                                () => _ctx.CadOp("_target_stamp", new Dictionary<string, object>()) as Dictionary<string, object> ?? new Dictionary<string, object>());
                            if (result.Result is Dictionary<string, object> rr && rr.TryGetValue("batch", out var bObj) && bObj is Dictionary<string, object> bb && bb.TryGetValue("status", out var st) && st.ToString() == "paused")
                            {
                                var bid = bb["batch_id"].ToString()!;
                                bb["completed_handles"] = Execution.BatchExecutor.CurrentPausedById(bid)?.CompletedHandles ?? new List<string>();
                                var cur = Execution.BatchExecutor.CurrentPausedById(bid);
                                if (cur is not null) cur.SharedTxn = tx;
                                // M5-#39 防切图校验：暂停时写活动图指纹（§6.2 设计）
                                // #40 修（三轮）：batch paused 的 result 无 _target（raw 里也没有）——
                                // 直接调 _target_stamp 取当前活动图指纹（本分支在主线程 Invoke 内——CadOp 可达）
                                var stampNow = _ctx.CadOp("_target_stamp", new Dictionary<string, object>()) as Dictionary<string, object>;
                                if (stampNow is not null && stampNow.TryGetValue("document_id", out var docIdObj))
                                    cur.DocumentId = docIdObj?.ToString();
                                // M5-#41 诊断：暂停回执带写入指纹（验证 DocumentId 写入是否生效）
                                bb["paused_doc_id"] = cur.DocumentId ?? "(写入失败:null)";
                            }
                            return result;
                        },
                        _ctx.TxFactory,
                        req.Target?.DocumentId) as McpResponse ?? new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "EXECUTION_ERROR", Message = "批量执行返回空" } };   // E-02 修：锁内复验带期望文档
                }
                else
                {
                    var batchId = req.Params!.TryGetValue("batch_id", out var bid) ? bid.ToString() ?? "" : "";
                    var decision = req.Params.TryGetValue("decision", out var dec) ? dec.ToString() ?? "" : "";
                    var paused = Execution.BatchExecutor.CurrentPausedById(batchId);
                    // M5-#39 防切图校验（独立 if——DOCUMENT_CHANGED 硬拦；同图则继续走下方决策链）
                    if (paused is not null && !string.IsNullOrEmpty(paused.DocumentId))
                    {
                        // M5-#41 修：_target_stamp 需活动事务（暂停态无事务→throw"无活动事务"）——
                        // 改用 get_doc_info（C 族读——无事务依赖）
                        var curStamp = _ctx.CadOp("get_doc_info", new Dictionary<string, object>()) as Dictionary<string, object>;
                        string? curDocId = null;
                        if (curStamp is not null)
                        {
                            // M5-#41 修 v3：GetDocInfo 返回键=name（doc.Name 全路径——与 DocumentId 同源）
                            if (curStamp.TryGetValue("name", out var nmv)) curDocId = nmv?.ToString();
                            else if (curStamp.TryGetValue("raw", out var rawS))
                            {
                                try
                                {
                                    var pEl = System.Text.Json.JsonDocument.Parse(rawS?.ToString() ?? "{}").RootElement;
                                    if (pEl.TryGetProperty("result", out var rEl) && rEl.TryGetProperty("data", out var dEl) && dEl.TryGetProperty("name", out var nmEl))
                                        curDocId = nmEl.GetString();
                                }
                                catch { }
                            }
                        }
                        if (!string.IsNullOrEmpty(curDocId) && !string.Equals(curDocId, paused.DocumentId, StringComparison.OrdinalIgnoreCase))
                        {
                            innerResp = new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "DOCUMENT_CHANGED", Message = $"暂停时图 {paused.DocumentId}，当前图 {curDocId}——切回后重发或确认改批", Recovery = "切回暂停时的活动图后重发 resume_batch" } };
                            return innerResp;
                        }
                    }
                    if (paused is null)
                    {
                        innerResp = new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "BATCH_ALREADY_RESOLVED", Message = "无暂停中的批量或 batch_id 不匹配", Recovery = "使用 paused 回执中的 batch_id" } };
                    }
                    else if (decision == "skip" && _ctx.ProxyCommand is not null)
                            {
                            // #31⑦ skip 代理版（MainChannelDead 块内可达——原分支在块外不可达）

                            // #4 ③跳过语义（COM 代理版）：失败项跳过——剩余项逐个走代理执行（含 _target 捕获）                            // #31⑦：先 Rollback 悬挂共享事务（同 rollback——清崩溃源）
                            // #31⑦：先 Rollback 悬挂共享事务（同 rollback——清崩溃源）

                            var done = new List<Dictionary<string, object>>();
                            var failList = new List<Dictionary<string, object>>();
                            foreach (var op in paused.RemainingOps)
                            {
                                var cmd2 = op.TryGetValue("cmd", out var cc) ? cc?.ToString() ?? "" : "";
                                var p2 = op.TryGetValue("params", out var pp) && pp is System.Text.Json.JsonElement je2
                                    ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(je2.GetRawText()) ?? new Dictionary<string, object>()
                                    : op.TryGetValue("params", out var p3) && p3 is Dictionary<string, object> pd ? pd : new Dictionary<string, object>();
                                try
                                {
                                    var pJson = System.Text.Json.JsonSerializer.Serialize(p2);
                                    var respJson = _ctx.ProxyCommand(cmd2, pJson);
                                    var d2 = System.Text.Json.JsonDocument.Parse(respJson);
                                    var rr2 = new Dictionary<string, object>();
                                    foreach (var prop in d2.RootElement.EnumerateObject()) rr2[prop.Name] = prop.Value.Clone();
                                    done.Add(new Dictionary<string, object> { ["cmd"] = cmd2, ["status"] = "ok", ["result"] = rr2 });
                                }
                                catch (Exception ex3)
                                {
                                    failList.Add(new Dictionary<string, object> { ["cmd"] = cmd2, ["status"] = "failed", ["error"] = ex3.Message });
                                }
                            }
                            // M5-#38：SharedTxn 显式收尾（防句柄泄漏——外层已 Commit 场景=无操作）
                            var txnEndA = paused.SharedTxn;
                            if (txnEndA is not null)
                            {
                                try { txnEndA.GetType().GetMethod("Abort")?.Invoke(txnEndA, null); }
                                catch { try { txnEndA.GetType().GetMethod("Commit")?.Invoke(txnEndA, null); } catch { } }
                            }
                            paused.SharedTxn = null;
                            paused.SharedTxnPending = false;
                            Execution.BatchExecutor.ResolvePaused(batchId);
                            innerResp = new McpResponse { Id = req.Id, Ok = true, Result = new Dictionary<string, object> { ["batch_id"] = batchId, ["decision"] = "skip", ["completed"] = done.Count, ["failed"] = failList.Count, ["results"] = done, ["failures"] = failList, ["note"] = $"跳过失败项——剩余 {done.Count + failList.Count} 项已逐个经 COM 代理执行完成" } };
                            }
                            else
                    {
                        if (CadOpContext.MainChannelDead && _ctx.ProxyCommand is not null)
                        {
                            // #31⑦ 修复：COM 代理分支按 decision 分派（原先硬编码 rollback——stop/skip 被丢弃）
                            if (decision == "stop")
                            {
                                // #31⑦ 架构修正终版（11:35 取证）：外层事务在 paused 返回时已 Commit——已完成项已固化——
                                // stop 语义天然达成（保留=不擦除）——剩余项放弃——无悬挂事务（SharedTxn=null 已清）
                                // M5-#38：SharedTxn 显式收尾（防句柄泄漏——外层已 Commit 场景=无操作）
                            var txnEndB = paused.SharedTxn;
                            if (txnEndB is not null)
                            {
                                try { txnEndB.GetType().GetMethod("Abort")?.Invoke(txnEndB, null); }
                                catch { try { txnEndB.GetType().GetMethod("Commit")?.Invoke(txnEndB, null); } catch { } }
                            }
                            paused.SharedTxn = null;
                            paused.SharedTxnPending = false;
                            Execution.BatchExecutor.ResolvePaused(batchId);
                                innerResp = new McpResponse { Id = req.Id, Ok = true, Result = new Dictionary<string, object> { ["batch_id"] = batchId, ["decision"] = "stop", ["kept"] = paused.CompletedHandles.Count, ["remaining_dropped"] = paused.RemainingOps.Count, ["note"] = $"停止完成——已完成 {paused.CompletedHandles.Count} 项保留（已固化），剩余 {paused.RemainingOps.Count} 项放弃" } };
                                goto __resume_done;
                            }
                            // decision == "rollback"（默认）：COM 代理删除式回退（逐 handle 一次代理调用）
                            // #31⑦：先 Rollback 悬挂共享事务（rollback 分支同防崩溃源）
                            var erased = new List<string>();
                            var failed = new List<string>();
                            foreach (var h in paused.CompletedHandles)
                            {
                                try
                                {
                                    _ctx.ProxyCommand("erase_entity", System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { ["handle"] = h }));
                                    erased.Add(h);
                                }
                                catch (Exception ex2) { failed.Add($"{h}:{ex2.Message}"); }
                            }
                            innerResp = new McpResponse { Id = req.Id, Ok = true, Result = new Dictionary<string, object> { ["batch_id"] = batchId, ["decision"] = "rollback", ["erased"] = erased.Count, ["failed_erase"] = failed, ["note"] = $"删除式回退完成（COM 代理通道）——已擦除 {erased.Count}/{paused.CompletedHandles.Count} 项", ["verify_hint"] = "query_entities 核对" } };
                            // M5-#38：SharedTxn 显式收尾（防句柄泄漏——外层已 Commit 场景=无操作）
                            var txnEndC = paused.SharedTxn;
                            if (txnEndC is not null)
                            {
                                try { txnEndC.GetType().GetMethod("Abort")?.Invoke(txnEndC, null); }
                                catch { try { txnEndC.GetType().GetMethod("Commit")?.Invoke(txnEndC, null); } catch { } }
                            }
                            paused.SharedTxn = null;
                            paused.SharedTxnPending = false;
                            Execution.BatchExecutor.ResolvePaused(batchId);   // B2.3 自查修复：代理回退后清态（幂等保证——重复 rollback 走 BATCH_ALREADY_RESOLVED）
                            __resume_done: ;
                        }
                        else if (decision == "skip" && _ctx.ProxyCommand is not null)
                        {
                            // #4 ③跳过语义（COM 代理版）：失败项跳过——剩余项逐个走代理执行（含 _target 捕获）
                            var done = new List<Dictionary<string, object>>();
                            var failList = new List<Dictionary<string, object>>();
                            foreach (var op in paused.RemainingOps)
                            {
                                var cmd2 = op.TryGetValue("cmd", out var cc) ? cc?.ToString() ?? "" : "";
                                var p2 = op.TryGetValue("params", out var pp) && pp is System.Text.Json.JsonElement je2
                                    ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(je2.GetRawText()) ?? new Dictionary<string, object>()
                                    : op.TryGetValue("params", out var p3) && p3 is Dictionary<string, object> pd ? pd : new Dictionary<string, object>();
                                try
                                {
                                    var pJson = System.Text.Json.JsonSerializer.Serialize(p2);
                                    var respJson = _ctx.ProxyCommand(cmd2, pJson);
                                    var d2 = System.Text.Json.JsonDocument.Parse(respJson);
                                    var rr2 = new Dictionary<string, object>();
                                    foreach (var prop in d2.RootElement.EnumerateObject()) rr2[prop.Name] = prop.Value.Clone();
                                    done.Add(new Dictionary<string, object> { ["cmd"] = cmd2, ["status"] = "ok", ["result"] = rr2 });
                                }
                                catch (Exception ex3)
                                {
                                    failList.Add(new Dictionary<string, object> { ["cmd"] = cmd2, ["status"] = "failed", ["error"] = ex3.Message });
                                }
                            }
                            // M5-#38：SharedTxn 显式收尾（防句柄泄漏——外层已 Commit 场景=无操作）
                            var txnEndD = paused.SharedTxn;
                            if (txnEndD is not null)
                            {
                                try { txnEndD.GetType().GetMethod("Abort")?.Invoke(txnEndD, null); }
                                catch { try { txnEndD.GetType().GetMethod("Commit")?.Invoke(txnEndD, null); } catch { } }
                            }
                            paused.SharedTxn = null;
                            paused.SharedTxnPending = false;
                            Execution.BatchExecutor.ResolvePaused(batchId);
                            innerResp = new McpResponse { Id = req.Id, Ok = true, Result = new Dictionary<string, object> { ["batch_id"] = batchId, ["decision"] = "skip", ["completed"] = done.Count, ["failed"] = failList.Count, ["results"] = done, ["failures"] = failList, ["note"] = $"跳过失败项——剩余 {done.Count + failList.Count} 项已逐个经 COM 代理执行完成" } };
                        }
                        else
                        {
                        var txn = paused.SharedTxn;   // object（壳层 Transaction——Bridge 不引 CAD）
                        // M3.2 自查修复（①线程纪律）：resume 的 tx 操作必须主线程调（acdbmgd 铁律）——ExecuteOnMainThread 包裹
                        var mainResp = _ctx.Executor.ExecuteOnMainThread<object>(() =>
                        {
                            switch (decision)
                            {
                                case "rollback":
                                    // 回退 v2 删除式：主线程+独立事务逐个 erase（收单线程无事务上下文——线程纪律修复）
                                    var eraseResult = _ctx.Executor.ExecuteOnMainThread<object>(() =>
                                    {
                                        var erased = new List<string>();
                                        var failed = new List<string>();
                                        foreach (var h in paused.CompletedHandles)
                                        {
                                            try
                                            {
                                                // 每个 erase 独立小事务（逐个提交——部分失败不影响已完成部分）
                                                // E-02 修：rollback 期望文档=暂停时的活动图（非当前请求 target——跨请求回退语义）
                                                var rr = _ctx.Invoker.Invoke<object>(
                                                    tx => _ctx.CadOp("erase_entity", new Dictionary<string, object> { ["handle"] = h }),
                                                    _ctx.TxFactory,
                                                    paused.DocumentId);
                                                erased.Add(h);
                                            }
                                            catch (Exception ex2) { failed.Add($"{h}:{ex2.Message}"); }
                                        }
                                        return new Dictionary<string, object> { ["erased"] = erased, ["failed_erase"] = failed };
                                    }, 60000);
                                    var erDict = (Dictionary<string, object>)eraseResult;
                                    return (object)new Dictionary<string, object> { ["batch_id"] = batchId, ["decision"] = "rollback", ["erased"] = ((List<string>)erDict["erased"]).Count, ["failed_erase"] = erDict["failed_erase"], ["note"] = $"删除式回退完成——已擦除本批 {((List<string>)erDict["erased"]).Count}/{paused.CompletedHandles.Count} 项产物（handle 精确·独立事务）", ["verify_hint"] = "query_entities 核对（产物 handle 应全部消失）" };
                                case "stop":
                                    // #31⑦ 架构修正（12:08 崩溃实锤）：外层 Invoke 的 tx 已在 paused 返回时 Commit——
                                    // 已完成项已固化——"保留"=不再操作事务（反射 Commit 死事务=0xc0000005 崩溃源根除）
                                    return (object)new Dictionary<string, object> { ["batch_id"] = batchId, ["decision"] = "stop", ["note"] = $"停止完成——已完成 {paused.CompletedCount} 项保留（外层事务已固化）；剩余 {paused.RemainingOps.Count} 项丢弃" };
                                default:
                                    throw new InvalidOperationException($"决策 {decision} 跨请求续跑需薄桥内存 runner 直通——当前版本占位");
                            }
                        }, 8000);   // 快速失败（8s）——超时标记死→LLM 重发走代理
                        // 超时时 paused 保留（重发走代理需要）——正常完成才清
                        innerResp = new McpResponse { Id = req.Id, Ok = true, Result = mainResp as Dictionary<string, object> ?? new Dictionary<string, object> { ["raw"] = mainResp } };
                        }   // else（通道选择）闭合
                    }
                }
            }
            catch (TimeoutException)
            {
                CadOpContext.MainChannelDead = true;   // resume 超时也标记——LLM 重发走代理
                innerResp = new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "EXECUTION_TIMEOUT", Message = "主线程队列超时（已切换 COM 代理通道）", Recovery = "重发本 resume_batch——下一帧起走代理通道" } };
            }
            catch (Exception ex)
            {
                innerResp = new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "EXECUTION_ERROR", Message = ex.Message, Recovery = "检查 ops 结构后重试；文档状态已回滚" } };
            }
                return innerResp;
            });   // ExecuteOnMainThread 主线程投递闭合（19c 盲区二修正）
        }
        catch (NotImplementedException) when (_ctx?.CadOp is not null && ParamSchemas.All.ContainsKey(req.Cmd))
        {
            // M1.7 骨架期直通：create 族真画线——经主线程执行（acdbmgd 主线程铁律：Idle 队列 Enqueue→Wait）
            Dictionary<string, object>? targetStamp = null;
            try
            {
                if (CadOpContext.MainChannelDead && _ctx.ProxyCommand is not null)
                {
                    // #1 通道选择：主线程队列已证死（超时一次）→ COM 代理通道（Idle 无关）
                    var pJson = System.Text.Json.JsonSerializer.Serialize(req.Params ?? new Dictionary<string, object>());
                    var respJson = _ctx.ProxyCommand(req.Cmd, pJson);
                    var doc = System.Text.Json.JsonDocument.Parse(respJson);
                    var resultDict = new Dictionary<string, object>();
                    foreach (var prop in doc.RootElement.EnumerateObject())
                        resultDict[prop.Name] = prop.Value.Clone();
                    // v1.1 热修（2026-12-22）：代理成功即复位 MainChannelDead（自愈）——原设计置位后
                    // 无任何复位路径，一次超时永久污染（health active_document=null 链）。
                    // 超时多为"忙"而非"死"（重扫描占主线程）——任务完成后主线程照常调度。
                    if (string.Equals(resultDict.TryGetValue("ok", out var okEl) ? okEl?.ToString() : null, "True", StringComparison.OrdinalIgnoreCase))
                        CadOpContext.MainChannelDead = false;
                    if (resultDict.TryGetValue("_target", out var tVal))
                        targetStamp = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(tVal.ToString() ?? "{}");
                    resp = new McpResponse { Id = req.Id, Ok = true, Result = resultDict.TryGetValue("data", out var dVal) && dVal is Dictionary<string, object> dD ? dD : resultDict };
                }
                else if (req.Cmd == "health")
                {
                    // M5-#44 修：health 无活动文档时也要返回真值（空会话死锁链根除——
                    // health 是 C 族读真值——不该被事务工厂的"无活动文档"throw 拦住）
                    // 主线程执行（CAD API 铁律）但不进事务（无文档时事务工厂会 throw）
                    var probe = _ctx.Executor.ExecuteOnMainThread<object>(() =>
                        _ctx.CadOp("health", req.Params ?? new Dictionary<string, object>()));
                    resp = new McpResponse
                    {
                        Id = req.Id,
                        Ok = true,
                        Result = probe is Dictionary<string, object> pd ? pd : new Dictionary<string, object> { ["raw"] = probe?.ToString() ?? "" }
                    };
                }
                else
                {
                // v1.1 热修（2026-12-22）：O(N) 重命令（purge/stats 千块图扫描分钟级）超时提升 30s→300s——
                // 防 EXECUTION_TIMEOUT 误判 + MainChannelDead 永久污染（本日 1,260 块图实证三连瘫）
                var heavyTimeoutMs = (req.Cmd == "purge_drawing" || req.Cmd == "get_block_usage_stats") ? 300_000 : 30_000;
                var result = _ctx.Executor.ExecuteOnMainThread<object>(() =>
                    _ctx.Invoker.Invoke<object>(
                        tx =>
                        {
                            // D0b（§9.3-#17）：_target 自证捕获——事务内（锁内）取真值
                            targetStamp = _ctx.CadOp("_target_stamp", req.Params ?? new Dictionary<string, object>()) as Dictionary<string, object>;
                            return _ctx.CadOp(req.Cmd, req.Params ?? new Dictionary<string, object>());
                        },
                        _ctx.TxFactory,
                        req.Target?.DocumentId),
                    heavyTimeoutMs);   // E-02 修：锁内复验带期望文档（target 携带则比对，未带=null 由 preflight 域管）
                var dataResult = result is Dictionary<string, object> d ? d : new Dictionary<string, object> { ["raw"] = result };
                resp = new McpResponse
                {
                    Id = req.Id,
                    Ok = true,
                    Result = targetStamp is not null
                        ? new Dictionary<string, object> { ["_target"] = targetStamp, ["data"] = dataResult }
                        : dataResult,
                };
                }   // else（通道选择）闭合
            }
            catch (TimeoutException tex)
            {
                // #1 通道标记：主线程队列超时一次 → 死 → 后续帧走 COM 代理
                CadOpContext.MainChannelDead = true;
                var isJobTimeout = tex.Message.Contains("JOB_TIMEOUT");
                resp = new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = isJobTimeout ? "JOB_TIMEOUT" : "EXECUTION_TIMEOUT", Message = tex.Message + "（已切换 COM 代理通道）", Recovery = "重发本命令——下一帧起走代理通道" } };
            }
            catch (Exception ex)   // 业务异常（含事务内失败——D-3 Rollback 后 rethrow）→ 错误帧回执（不断连接）
            {
                // ⑬ diag 附加（A13 内建）：参数型异常携带原始值+类型——非法 handle 类错误直接可定位
                var diag = NsMapper.BuildDiagFromException(ex, req.Params);
                resp = new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "EXECUTION_ERROR", Message = ex.Message, Recovery = "检查参数后重试；文档状态已回滚（UNDO 零痕迹）", Diag = diag is null ? null : new Dictionary<string, object>(diag) } };
            }
        }
        catch (NotImplementedException ex)
        {
            // 骨架阶段：未实现命令返回明确占位错误（M2.3/M3.1 填充后此分支消失）
            resp = new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "UNKNOWN_COMMAND", Message = $"命令已注册但未实现: {ex.Message}", Recovery = "等待对应里程碑实现" } };
        }
        catch (Execution.TargetChangedException tex)
        {
            resp = new McpResponse { Id = req.Id, Ok = false, Error = ExecutionErrors.ToMcpError(tex) };
        }
        catch (Exception ex)   // ⑬ diag 直通分支通用 catch（无 ctx 场景——模拟管道/测试+真机直通）：A13 诊断附加
        {
            var diag = NsMapper.BuildDiagFromException(ex, req.Params);
            resp = new McpResponse { Id = req.Id, Ok = false, Error = new McpError { Code = "EXECUTION_ERROR", Message = ex.Message, Recovery = "检查参数后重试", Diag = diag is null ? null : new Dictionary<string, object>(diag) } };
        }

        // ⑦⑧⑨ 隐私过滤+回执组装（⑩）
        return Sanitize(resp);
    }

    /// <summary>薄桥⑨ 双重校验（锁外 preflight 部分——target 协议戳 presence 检查；锁内复验 M1.5 接入）</summary>
    public bool Revalidate(McpRequest req)
    {
        // M1.4 最小实现：写命令必须带 target（写前验证纪律——DOCUMENT_UNCONFIRMED 语义前置）
        // v1.1 Track1.2：+delete_block_definition（B 族写门禁——无 target 不早拒则门禁失效）
        // v1.1 走查收口（2026-12-19 20:27 用户批复）：erase_entity/delete_layer 正式纳入——C3 审查撤回项落地（写门禁缺口清零）
        // v1.1 Track1.3：+purge_drawing（白盒清理批量删除——dry_run 快照也是写面操作，门禁同构）
        var isWrite = ParamSchemas.All.TryGetValue(req.Cmd, out var schema) && schema.Required.Count > 0
                      && req.Cmd.StartsWith("create") || req.Cmd == "modify_entity" || req.Cmd == "write_xdata"
                      || req.Cmd == "set_layer_props" || req.Cmd == "add_group" || req.Cmd == "delete_group"
                      || req.Cmd == "insert_block" || req.Cmd == "set_entity_visibility" || req.Cmd == "resume_batch"
                      || req.Cmd == "delete_block_definition"
                      || req.Cmd == "erase_entity" || req.Cmd == "delete_layer"
                      || req.Cmd == "purge_drawing";
        if (isWrite && req.Target is null)
            return false;
        // 第 1 轮 A3 修复：写命令 target.pid 活性校验（PID 不存在=TARGET_LOST——防幽灵 PID 写入）
        if (isWrite && req.Target is not null)
        {
            try
            {
                var p = System.Diagnostics.Process.GetProcessById(req.Target.Pid);
                if (p.HasExited) return false;
            }
            catch (ArgumentException) { return false; }   // PID 不存在
        }
        return true;
    }

    /// <summary>薄桥⑩ 隐私过滤+回执组装（M1.4 最小实现：路径脱敏占位——完整规则 M2.3 查询类接入时补）</summary>
    public McpResponse Sanitize(McpResponse resp)
    {
        // 路径脱敏占位：result 中含本地路径字段时替换（M2.3 实现完整规则）
        return resp;
    }                            // #31⑦：先 Rollback 悬挂共享事务（防 GC 访问死原生对象——0xc0000005 崩溃源）

}
