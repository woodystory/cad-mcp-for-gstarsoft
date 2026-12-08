using CadMcp.Bridge.Dispatch;
using CadMcp.Bridge.Execution;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M3.1-D1 · BatchExecutor 六禁/软提示/暂停态/resume</summary>
[Collection("BatchExecutor-Serial")]
public class BatchExecutorTests
{
    private static BatchExecutor NewExec(Func<string, Dictionary<string, object>, McpResponse>? single = null)
    {
        var exec = new BatchExecutor((cmd, p) => single?.Invoke(cmd, p).Result as Dictionary<string, object> ?? new Dictionary<string, object> { ["cmd"] = cmd });
        exec.SetSkipRunner(remaining => exec.Execute(remaining, (cmd, p) => exec.RunSinglePublic(cmd, p), () => new Dictionary<string, object>()));   // 闭包捕获 exec（已赋值）
        return exec;
    }

    [Fact]
    public void Preflight_Empty_Ops_Rejected() =>
        Assert.NotNull(NewExec().Preflight(new List<Dictionary<string, object>>()));

    [Fact]
    public void Preflight_Missing_Cmd_Rejected()
    {
        var ops = new List<Dictionary<string, object>> { new() };
        Assert.NotNull(NewExec().Preflight(ops));
    }

    [Theory]
    [InlineData("batch_execute")]
    [InlineData("resume_batch")]
    [InlineData("run_baked_tool")]
    [InlineData("read_dwg_offline")]
    [InlineData("run_lisp")]
    [InlineData("send_code")]
    public void Preflight_Six_Forbidden(string cmd)
    {
        var ops = new List<Dictionary<string, object>> { new() { ["cmd"] = cmd } };
        var err = NewExec().Preflight(ops);
        Assert.NotNull(err);
        Assert.Contains("禁令", err!.Message);
    }

    [Fact]
    public void Preflight_Legal_Ops_Pass()
    {
        var ops = new List<Dictionary<string, object>>
        {
            new() { ["cmd"] = "create_line", ["params"] = new Dictionary<string, object>() },
        };
        Assert.Null(NewExec().Preflight(ops));
    }

    [Fact]
    public void Execute_All_Success_Summary()
    {
        // §9.1.2 B-07 缺陷修（2026-12-04）：op 内层参数过 SchemaValidator——测试 params 补齐必填字段
        var ops = new List<Dictionary<string, object>>
        {
            new() { ["cmd"] = "create_line", ["params"] = new Dictionary<string, object> { ["p1"] = new Dictionary<string, object> { ["x"] = 0.0, ["y"] = 0.0 }, ["p2"] = new Dictionary<string, object> { ["x"] = 1.0, ["y"] = 1.0 } } },
            new() { ["cmd"] = "create_circle", ["params"] = new Dictionary<string, object> { ["center"] = new Dictionary<string, object> { ["x"] = 5.0, ["y"] = 5.0 }, ["radius"] = 3.0 } },
        };
        var r = NewExec().Execute(ops, (cmd, p) => new Dictionary<string, object>(), () => new Dictionary<string, object>());
        Assert.True(r.Ok);
        Assert.Equal("completed", ((Dictionary<string, object>)r.Result!)["status"]);
        Assert.Equal(2, ((Dictionary<string, object>)r.Result!)["total"]);
    }

    [Fact]
    public void Execute_InvalidOpParam_Triggers_Pause()
    {
        // §9.1.2 B-07：op 内层非法参数（缺 text）→ 校验失败 → 硬失败 → 暂停态（三选项触发——B-07 预期场景）
        var ops = new List<Dictionary<string, object>>
        {
            new() { ["cmd"] = "create_text", ["params"] = new Dictionary<string, object> { ["position"] = new Dictionary<string, object> { ["x"] = 0.0, ["y"] = 0.0 } } },   // 缺 text
        };
        var r = NewExec().Execute(ops, (cmd, p) => new Dictionary<string, object>(), () => new Dictionary<string, object>());
        Assert.True(r.Ok);   // paused 回执设计上 Ok=true（帧合法、批量中间暂停——catch L178）
        var batch = (Dictionary<string, object>)((Dictionary<string, object>)r.Result!)["batch"];
        Assert.Equal("paused", batch["status"]);
        Assert.Contains("缺少必填参数 text", ((Dictionary<string, object>)batch["failed"])["error"].ToString());
    }

    [Fact]
    public void Execute_SoftLimit_Warning_Not_Reject()
    {
        // 501 op 全成功——回执附 warning 不硬拒
        var ops = new List<Dictionary<string, object>>();
        for (var i = 0; i < 501; i++) ops.Add(new Dictionary<string, object> { ["cmd"] = "noop_test" });
        var r = NewExec().Execute(ops, (cmd, p) => new Dictionary<string, object>(), () => new Dictionary<string, object>());
        Assert.True(r.Ok);
        var result = (Dictionary<string, object>)r.Result!;
        Assert.True(((List<string>)result["warnings"]).Count > 0, "超 500 应附 warning");
    }

    [Fact]
    public void Execute_Hard_Fail_Pauses_With_Options()
    {
        var calls = 0;
        var exec = NewExec((cmd, p) =>
        {
            calls++;
            if (calls == 2) throw new InvalidOperationException("第 2 项爆炸");
            return new McpResponse { Id = "", Ok = true, Result = new Dictionary<string, object>() };
        });
        // 用例修正（第 1 轮纪律：预计结果先于执行）——原版误用 NewExec()（无注入，全成功不会暂停）
        var ops = new List<Dictionary<string, object>>
        {
            new() { ["cmd"] = "a1" }, new() { ["cmd"] = "a2" }, new() { ["cmd"] = "a3" },
        };
        var r = exec.Execute(ops, (cmd, p) => exec.RunSinglePublic(cmd, p), () => new Dictionary<string, object>());
        var batch = (Dictionary<string, object>)((Dictionary<string, object>)r.Result!)["batch"];
        Assert.Equal("paused", batch["status"]);
        Assert.Equal(1, batch["completed"]);
        Assert.NotNull(BatchExecutor.CurrentPaused);
        Assert.Equal(1, BatchExecutor.CurrentPaused!.RemainingOps.Count);   // 3 项失败在 idx1 → 剩 1
    }

    [Fact]
    public void Resume_Skip_Continues_Remaining()
    {
        var exec = NewExec((cmd, p) =>
            cmd == "boom"
                ? throw new InvalidOperationException("boom")
                : new McpResponse { Id = "", Ok = true, Result = new Dictionary<string, object>() });
        var ops = new List<Dictionary<string, object>> { new() { ["cmd"] = "ok1" }, new() { ["cmd"] = "boom" }, new() { ["cmd"] = "ok2" } };
        Func<string, Dictionary<string, object>, Dictionary<string, object>> stepFn = (cmd, p) => exec.RunSinglePublic(cmd, p);
        Func<Dictionary<string, object>> capFn = () => new Dictionary<string, object>();
        exec.Execute(ops, stepFn, capFn);   // 暂停在 boom（index 1）
        var batchId = BatchExecutor.CurrentPaused!.BatchId;
        McpResponse r;
        try { r = exec.Resume(batchId, "skip"); }
        catch (NullReferenceException nre) { throw new Exception("Resume NullRef 堆栈: " + nre.StackTrace); }
        Assert.True(r.Ok);
        var result = (Dictionary<string, object>)r.Result!;
        Assert.Equal("completed", result["status"]);   // 剩余 ok2 完成
        Assert.Equal(0, (int)result["failed"]!);
    }

    [Fact]
    public void Resume_Rollback_Notes_Undo()
    {
        // ⑯ 语义更新：rollback = 删除式回退（UNDO 提示为 acad 遗留——浩辰按 handle erase）
        // 场景：真实暂停态（Execute 硬失败）→ 注入 deleteRunner → 回执 delete-by-handle + erased_count
        var ops = new List<Dictionary<string, object>> { new() { ["cmd"] = "x" }, new() { ["cmd"] = "boom" } };
        var bad = NewExec((cmd, p) => cmd == "boom" ? throw new InvalidOperationException("e") : new McpResponse { Id = "", Ok = true, Result = new Dictionary<string, object>() });
        bad.Execute(ops, (cmd, p) => bad.RunSinglePublic(cmd, p), () => new Dictionary<string, object>());
        var batchId = BatchExecutor.CurrentPaused!.BatchId;
        bad.SetDeleteRunner(pb => new BatchExecutor.DeleteRollbackResult { ErasedCount = pb.CompletedHandles.Count, FailedHandles = new() });
        var r = bad.Resume(batchId, "rollback");
        Assert.True(r.Ok, r.Error?.Message);
        var result = (Dictionary<string, object>)r.Result!;
        Assert.Equal("delete-by-handle", result["rollback_style"].ToString()!);   // ⑯ 新键
    }

    [Fact]
    public void Resume_Stop_Keeps_Completed()
    {
        var bad = NewExec((cmd, p) => cmd == "boom" ? throw new InvalidOperationException("e") : new McpResponse { Id = "", Ok = true, Result = new Dictionary<string, object>() });
        bad.Execute(new List<Dictionary<string, object>> { new() { ["cmd"] = "a" }, new() { ["cmd"] = "boom" } }, (cmd, p) => bad.RunSinglePublic(cmd, p), () => new Dictionary<string, object>());
        var batchId = BatchExecutor.CurrentPaused!.BatchId;
        var r = bad.Resume(batchId, "stop");
        var result = (Dictionary<string, object>)r.Result!;
        Assert.Contains("保留已完成", result["note"].ToString()!);
    }

    [Fact]
    public void Resume_Wrong_BatchId_Rejected()
    {
        var bad = NewExec((cmd, p) => cmd == "boom" ? throw new InvalidOperationException("e") : new McpResponse { Id = "", Ok = true, Result = new Dictionary<string, object>() });
        bad.Execute(new List<Dictionary<string, object>> { new() { ["cmd"] = "boom" } }, (cmd, p) => bad.RunSinglePublic(cmd, p), () => new Dictionary<string, object>());
        var r = bad.Resume("wrong-id", "skip");
        Assert.False(r.Ok);
    }

    // ==================== v1.0.1 候选（2026-12-08）：C 族读路径四件 ====================

    [Fact]
    public void Preflight_ReadOnlyOps_Not_Forbidden()
    {
        // C 项闭环上篇（2026-12-08 复盘）：六禁不含只读命令——query_entities/get_entity 可作 batch op（能力存在+测试背书）
        var ops = new List<Dictionary<string, object>>
        {
            new() { ["cmd"] = "query_entities", ["params"] = new Dictionary<string, object> { ["layer"] = "E-TEST" } },
            new() { ["cmd"] = "get_entity", ["params"] = new Dictionary<string, object> { ["handle"] = "2A001" } },
        };
        Assert.Null(NewExec().Preflight(ops));
    }

    [Fact]
    public void Execute_ReadOnly_Ops_Pass_Through()
    {
        // C 项端到端：batch 内只读 op 经 execOpInTxn 路由并逐项回执 result——调度与回执形态验证
        var seen = new List<string>();
        var ops = new List<Dictionary<string, object>>
        {
            new() { ["cmd"] = "query_entities", ["params"] = new Dictionary<string, object> { ["layer"] = "E-TEST" } },
            new() { ["cmd"] = "get_entity", ["params"] = new Dictionary<string, object> { ["handle"] = "2A001" } },
        };
        var r = NewExec().Execute(ops,
            (cmd, p) => { seen.Add(cmd); return new Dictionary<string, object> { ["echo"] = cmd }; },
            () => new Dictionary<string, object>());
        Assert.True(r.Ok);
        var result = (Dictionary<string, object>)r.Result!;
        Assert.Equal("completed", result["status"]);
        Assert.Equal(2, result["total"]);
        Assert.Equal(new[] { "query_entities", "get_entity" }, seen);   // 两只读 op 均路由到执行器
    }
}
