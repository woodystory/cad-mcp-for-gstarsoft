using CadMcp.Bridge.Execution;
using CadMcp.Shared.Errors;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.5-2 文档锁+真事务——SDP §7.3.1 薄桥⑮⑯验收（锁内复验/Commit/失败回滚 UNDO 零痕迹）</summary>
public class DocumentInvokerTests
{
    /// <summary>Fake 事务：记录 Commit/Rollback 调用（UNDO 零痕迹的替身验证）</summary>
    private sealed class FakeTx : ICadTransaction
    {
        public bool Committed { get; private set; }
        public bool RolledBack { get; private set; }
        public List<string> Ops { get; } = new();
        public T Run<T>(Func<T> work) { Ops.Add("op"); return work(); }
        public void Commit() => Committed = true;
        public void Rollback() => RolledBack = true;
        public void Dispose() { }
    }

    private sealed class FakeTxFactory : ICadTransactionFactory
    {
        public List<FakeTx> Created { get; } = new();
        public ICadTransaction Begin() { var tx = new FakeTx(); Created.Add(tx); return tx; }
    }

    [Fact]
    public void Invoke_Success_Path_Commits()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(() => true);        // 复验通过
        var result = inv.Invoke<string>(tx => { tx.Run<string>(() => "op1"); return "done"; }, factory);
        Assert.Equal("done", result);
        Assert.True(factory.Created[0].Committed);         // Commit ✓
        Assert.False(factory.Created[0].RolledBack);
    }

    [Fact]
    public void Invoke_Work_Throws_Rolls_Back_No_Commit()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(() => true);
        Assert.Throws<InvalidOperationException>(() =>
            inv.Invoke<string>(tx => throw new InvalidOperationException("CAD 内部错误"), factory));
        Assert.True(factory.Created[0].RolledBack);        // 回滚 ✓
        Assert.False(factory.Created[0].Committed);        // 未提交——UNDO 零痕迹（FakeTx 即替身证明）
    }

    [Fact]
    public void Invoke_Revalidate_Fails_No_Transaction_Begins()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(() => false);        // 锁内复验失败（排队期间切图）
        Assert.Throws<TargetChangedException>(() =>
            inv.Invoke<string>(tx => "should-not-run", factory));
        Assert.Empty(factory.Created);                     // 事务根本没开始——零副作用
        var err = ExecutionErrors.ToMcpError(new TargetChangedException());
        Assert.Equal("TARGET_CHANGED", err.Code);          // 错误码映射
    }

    [Fact]
    public void InvokeRead_Does_Not_Begin_Transaction()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(() => true);
        var r = inv.InvokeRead(() => "query-result");
        Assert.Equal("query-result", r);
        Assert.Empty(factory.Created);                     // 读不进事务
    }
}
