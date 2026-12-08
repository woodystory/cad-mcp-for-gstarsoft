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
        var inv = new DocumentInvoker(_ => true);        // 复验通过
        var result = inv.Invoke<string>(tx => { tx.Run<string>(() => "op1"); return "done"; }, factory);
        Assert.Equal("done", result);
        Assert.True(factory.Created[0].Committed);         // Commit ✓
        Assert.False(factory.Created[0].RolledBack);
    }

    [Fact]
    public void Invoke_Work_Throws_Rolls_Back_No_Commit()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(_ => true);
        Assert.Throws<InvalidOperationException>(() =>
            inv.Invoke<string>(tx => throw new InvalidOperationException("CAD 内部错误"), factory));
        Assert.True(factory.Created[0].RolledBack);        // 回滚 ✓
        Assert.False(factory.Created[0].Committed);        // 未提交——UNDO 零痕迹（FakeTx 即替身证明）
    }

    [Fact]
    public void Invoke_Revalidate_Fails_No_Transaction_Begins()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(_ => false);        // 锁内复验失败（排队期间切图）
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
        var inv = new DocumentInvoker(_ => true);
        var r = inv.InvokeRead(() => "query-result");
        Assert.Equal("query-result", r);
        Assert.Empty(factory.Created);                     // 读不进事务
    }

    // ==================== E-02 修（2026-12-04）：期望文档传递 + 真值守卫 ====================

    /// <summary>E-02 复验守卫仿真：壳层 App.SetRevalidate 注入的同款逻辑（期望文档 vs 当前活动文档）</summary>
    private static Func<string?, bool> MakeGuard(string? currentDoc) => expectedDoc =>
    {
        if (string.IsNullOrEmpty(expectedDoc)) return true;   // 未携带绑定放行
        if (string.IsNullOrEmpty(currentDoc)) return false;   // 无活动文档拒写
        return string.Equals(currentDoc, expectedDoc, StringComparison.OrdinalIgnoreCase);
    };

    [Fact]
    public void Invoke_ExpectedDoc_Passed_To_Revalidate()
    {
        var factory = new FakeTxFactory();
        string? received = null;
        var inv = new DocumentInvoker(doc => { received = doc; return true; });
        inv.Invoke<string>(tx => "ok", factory, "E:\\图\\A.dwg");
        Assert.Equal("E:\\图\\A.dwg", received);           // 期望文档直达复验函数（架构断点接通）
    }

    [Fact]
    public void Invoke_NullExpectedDoc_Guard_Passes()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(MakeGuard("E:\\图\\当前.dwg"));
        var r = inv.Invoke<string>(tx => "ok", factory, null);   // 未携带绑定（preflight 域管）
        Assert.Equal("ok", r);
        Assert.True(factory.Created[0].Committed);
    }

    [Fact]
    public void Invoke_DocumentSwitched_Guard_Rejects_TargetChanged()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(MakeGuard("E:\\图\\B新图.dwg"));   // 用户已手动切到 B 图
        var ex = Assert.Throws<TargetChangedException>(() =>
            inv.Invoke<string>(tx => "should-not-run", factory, "E:\\图\\A旧图.dwg"));
        Assert.Contains("A旧图", ex.Message);              // 错误文案带期望文档（自诊断）
        Assert.Empty(factory.Created);                     // 事务零副作用
        var err = ExecutionErrors.ToMcpError(ex);
        Assert.Equal("TARGET_CHANGED", err.Code);
    }

    [Fact]
    public void SetRevalidate_RuntimeSwap_TakesEffect_NextInvoke()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(MakeGuard("E:\\图\\A.dwg"));   // 骨架期桩（恒真语义）或旧守卫
        inv.Invoke<string>(tx => "first", factory, "E:\\图\\A.dwg");   // 桩期通过
        // 壳层 Initialize 注入真值守卫（运行时替换——引用赋值原子）
        inv.SetRevalidate(MakeGuard("E:\\图\\B.dwg"));
        Assert.Throws<TargetChangedException>(() =>
            inv.Invoke<string>(tx => "second", factory, "E:\\图\\A.dwg"));   // 新守卫即刻生效
    }

    [Fact]
    public void Guard_NoActiveDocument_Rejects_Write()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(MakeGuard(null));    // 启动期/切换瞬间无活动文档
        Assert.Throws<TargetChangedException>(() =>
            inv.Invoke<string>(tx => "x", factory, "E:\\图\\A.dwg"));
        Assert.Empty(factory.Created);
    }

    [Fact]
    public void Guard_CaseInsensitive_Path_Matches()
    {
        var factory = new FakeTxFactory();
        var inv = new DocumentInvoker(MakeGuard("E:\\图\\A.DWG"));   // Windows 路径大小写不敏感
        var r = inv.Invoke<string>(tx => "ok", factory, "E:\\图\\a.dwg");
        Assert.Equal("ok", r);
    }
}
