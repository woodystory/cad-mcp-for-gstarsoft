using CadMcp.Bridge.Execution;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑯ BatchExecutor + 删除式回退验收（§7.1.4⑯ / 序 21）：
/// 三决策语义（rollback=删除式 erase / stop=保留 / skip=继续）+ 回执结构不变式。
/// 【用户】暂停态三选项真机 = 19c/G3.3（三 U 联测同窗）。</summary>
public class DeleteStyleRollbackTests
{
    /// <summary>构造带暂停态的 executor：预置 CompletedHandles 快照</summary>
    private static BatchExecutor BuildWithPaused(string batchId, string[] handles, out BatchExecutor.PausedBatch paused)
    {
        var ex = new BatchExecutor((cmd, p) => new Dictionary<string, object> { ["handle"] = "2A999" });   // dispatchSingle 桩（本测试只验决策链）
        paused = new BatchExecutor.PausedBatch
        {
            RemainingOps = new List<Dictionary<string, object>>(),
            FailedItem = new Dictionary<string, object> { ["index"] = 9, ["reason"] = "invalid param" },
            CompletedCount = handles.Length,
            CompletedHandles = handles.ToList(),
            DocumentId = "t.dwg",
        };
        BatchExecutor.TestSeedPaused(batchId, paused);   // internal test hook（InternalsVisibleTo）
        return ex;
    }

    [Fact]
    public void Rollback_Calls_Erase_In_Reverse_Order()
    {
        // 删除式核心：CompletedHandles 逆序逐个 erase——erase 顺序断言
        var ex = BuildWithPaused("rb1", new[] { "2A001", "2A002", "2A003" }, out var paused);
        var erasedOrder = new List<string>();
        ex.SetDeleteRunner(pb =>
        {
            foreach (var h in pb.CompletedHandles.AsEnumerable().Reverse())
            {
                erasedOrder.Add(h);   // 模拟 erase_entity(handle)
            }
            return new BatchExecutor.DeleteRollbackResult { ErasedCount = erasedOrder.Count, FailedHandles = new() };
        });

        var resp = ex.Resume("rb1", "rollback");
        Assert.True(resp.Ok);
        Assert.Equal(new[] { "2A003", "2A002", "2A001" }, erasedOrder);   // 逆序
        var json = System.Text.Json.JsonSerializer.Serialize(resp.Result);
        Assert.Contains("delete-by-handle", json);                        // ⑯ 新键
        Assert.Contains("erased_count", json);
    }

    [Fact]
    public void Rollback_Without_Runner_Returns_EXECUTION_ERROR()
    {
        // 未注入删除回调 → EXECUTION_ERROR（同 skip 模式守护）
        var ex = BuildWithPaused("rb2", new[] { "2A001" }, out _);
        var resp = ex.Resume("rb2", "rollback");
        Assert.False(resp.Ok);
        Assert.Equal("EXECUTION_ERROR", resp.Error!.Code);
    }

    [Fact]
    public void Rollback_Partial_Failure_Reported()
    {
        // 部分失败：2 成功 1 失败——failed_handles 上报，不中断
        var ex = BuildWithPaused("rb3", new[] { "2A001", "2A002", "2A003" }, out _);
        ex.SetDeleteRunner(pb => new BatchExecutor.DeleteRollbackResult
        {
            ErasedCount = 2,
            FailedHandles = new() { "2A002" },
        });
        var resp = ex.Resume("rb3", "rollback");
        Assert.True(resp.Ok);
        var json = System.Text.Json.JsonSerializer.Serialize(resp.Result);
        Assert.Contains("2A002", json);     // 失败 handle 上报
        Assert.Contains("erase_failed", json);
    }

    [Fact]
    public void Stop_Decision_Keeps_Completed()
    {
        // stop：保留已完成项（不 erase）——语义不变式
        var ex = BuildWithPaused("rb4", new[] { "2A001" }, out _);
        var eraseCalled = false;
        ex.SetDeleteRunner(pb => { eraseCalled = true; return new BatchExecutor.DeleteRollbackResult { ErasedCount = 0, FailedHandles = new() }; });
        var resp = ex.Resume("rb4", "stop");
        Assert.True(resp.Ok);
        Assert.False(eraseCalled, "stop 不应触发 erase");
        var json = System.Text.Json.JsonSerializer.Serialize(resp.Result);
        Assert.Contains("\"decision\":\"stop\"", json);
        Assert.False(json.Contains("delete-by-handle"), "stop 不应走删除式回执");
    }

    [Fact]
    public void Resume_Twice_Second_Returns_BATCH_ALREADY_RESOLVED()
    {
        // resume 校验链：已解决的 batch_id → BATCH_ALREADY_RESOLVED
        var ex = BuildWithPaused("rb5", new[] { "2A001" }, out _);
        ex.SetDeleteRunner(pb => new BatchExecutor.DeleteRollbackResult { ErasedCount = 1, FailedHandles = new() });
        ex.Resume("rb5", "rollback");
        var resp2 = ex.Resume("rb5", "rollback");
        Assert.False(resp2.Ok);
        Assert.Equal("BATCH_ALREADY_RESOLVED", resp2.Error!.Code);
    }

    [Fact]
    public void Unknown_Decision_Rejected()
    {
        var ex = BuildWithPaused("rb6", new[] { "2A001" }, out _);
        var resp = ex.Resume("rb6", "undo_everything");
        Assert.False(resp.Ok);
        Assert.Equal("INVALID_PARAMS", resp.Error!.Code);
    }
}
