using CadMcp.Shared.Envelope;
using CadMcp.Shared.Errors;

namespace CadMcp.Bridge.Execution;

/// <summary>事务抽象（测试注入 FakeTransaction；生产由 acad25 壳注入 AutoCAD Transaction）</summary>
public interface ICadTransaction : IDisposable
{
    /// <summary>在事务内执行 CAD 操作（画线/改属性等——返回业务结果）</summary>
    T Run<T>(Func<T> work);
    /// <summary>提交（UNDO 栈合并为一条记录）</summary>
    void Commit();
    /// <summary>回滚（UNDO 零痕迹）</summary>
    void Rollback();
}

/// <summary>事务工厂抽象（薄桥持有一个"事务还没开始"的工厂——开始时才创建）</summary>
public interface ICadTransactionFactory
{
    ICadTransaction Begin();
}

/// <summary>SDP §4.4-D / M1.5-2 — DocumentInvoker（薄桥⑮）：ReaderWriterLockSlim 文档锁+锁内复验</summary>
public sealed class DocumentInvoker
{
    private readonly ReaderWriterLockSlim _lock = new(LockRecursionPolicy.NoRecursion);
    private readonly Func<bool> _revalidate;      // 锁内复验函数（排队期间活动图可能已变）

    public DocumentInvoker(Func<bool> revalidate) => _revalidate = revalidate;

    /// <summary>M3.2 自查③（#16）：事务边界后 Idle 重挂回调（壳注入——可空=测试环境）</summary>
    private Action? _reattachIdle;
    public void SetIdleReattach(Action reattach) => _reattachIdle = reattach;

    public void Initialize() { /* 锁对象已建（字段初始化即完成——空实现保持） */ }

    /// <summary>锁内执行：写锁 + 锁内复验 + 事务包裹（⑯ 联动）——复验失败 TARGET_CHANGED</summary>
    public TResult Invoke<TResult>(Func<ICadTransaction, TResult> work, ICadTransactionFactory factory)
    {
        _lock.EnterWriteLock();
        try
        {
            // ⑨ 锁内复验：排队期间目标可能已变（活动图切换等）——失败即 TARGET_CHANGED 拒
            if (!_revalidate())
                throw new TargetChangedException();

            // ⑯ 真事务包裹：all-or-nothing
            using var tx = factory.Begin();
            try
            {
                var result = tx.Run(() => work(tx));
                tx.Commit();
                return result;
            }
            catch
            {
                tx.Rollback();                 // UNDO 零痕迹
                throw;
            }
        }
        finally
        {
            _lock.ExitWriteLock();
            _reattachIdle?.Invoke();   // #16 修复：事务边界后重挂 Idle（三次复现根因——Commit/Abort 打断挂接）
        }
    }

    /// <summary>读锁执行（C 族查询——不进事务，只持读锁）</summary>
    public TResult InvokeRead<TResult>(Func<TResult> work)
    {
        _lock.EnterReadLock();
        try { return work(); }
        finally { _lock.ExitReadLock(); }
    }
}

/// <summary>锁内复验失败（→ TARGET_CHANGED 错误码）</summary>
public sealed class TargetChangedException : Exception
{
    public TargetChangedException() : base("锁内复验失败——排队期间目标已变化") { }
}

/// <summary>编排层适配：TargetChangedException → McpError（Dispatcher ⑧ 折返用）</summary>
public static class ExecutionErrors
{
    public static McpError ToMcpError(TargetChangedException ex)
        => new McpError { Code = "TARGET_CHANGED", Message = ex.Message, Recovery = "重新绑定后重发" };
}
