using CadMcp.Bridge.Commands;
using CadMcp.Bridge.Dispatch;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑪ 协议位编译断言（§7.1.4⑪ 验收后半：协议位编译断言）——两阶段协议位纯预留：
/// 接口可实例化、Pend/Take 语义自洽、Dispatcher 挂载点可达。g1.0 无行为接线。</summary>
public class TwoPhaseProtocolTests
{
    [Fact]
    public void InMemoryStore_Pend_Take_RoundTrip()
    {
        var store = new InMemoryPendingEvalStore();
        Assert.Equal(0, store.Count);

        store.Pend(new EvalPendingRecord
        {
            RequestId = "r-1",
            Command = "eval_probe",
            PendedUtc = DateTime.UtcNow,
        });
        Assert.Equal(1, store.Count);

        var taken = store.Take("r-1");
        Assert.NotNull(taken);
        Assert.Equal("eval_probe", taken!.Command);
        Assert.Equal(0, store.Count);
        Assert.Null(store.Take("r-1"));   // 取走即移除
    }

    [Fact]
    public void Dispatcher_Has_PendingEvalStore_Mounted()
    {
        // 编译断言：Dispatcher 协议位挂载点可达（⑪ 增量—— acad 侧无此成员，gcad 两仓漂移哨兵的合法差异）
        var d = new CommandDispatcher(new Dictionary<string, IAcadCommand>(), "tok");
        Assert.NotNull(d.PendingEvalStore);
        Assert.Equal(0, d.PendingEvalStore.Count);
    }

    [Fact]
    public void Gate3_Unknown_Command_Triggers_Once()
    {
        // §8.1.1 ⑪ 异常用例第三闸：未知命令触发一次（四闸四用例收齐）
        var d = new CommandDispatcher(new Dictionary<string, IAcadCommand>(), "tok");
        var frame = System.Text.Json.JsonSerializer.Serialize(new McpRequest { Id = "g3", Cmd = "definitely_not_registered", Params = new(), AuthToken = "tok" });
        var resp = d.Dispatch(frame);
        Assert.False(resp.Ok);
        Assert.Equal("UNKNOWN_COMMAND", resp.Error!.Code);
    }
}
