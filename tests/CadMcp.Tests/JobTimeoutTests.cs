using CadMcp.Bridge.Execution;
using Xunit;

namespace CadMcp.Tests;

/// <summary>#14 JOB_TIMEOUT（M3.2 收尾）：排队超时→JOB_TIMEOUT 码区分执行超时</summary>
public class JobTimeoutTests
{
    private sealed class DeadIdle : IIdleScheduler
    {
        public Action? Pending { get; private set; }
        public void OnIdle(Action work) => Pending = work;
        public void Reattach() { }
        public void Fire() => Pending?.Invoke();
    }

    [Fact]
    public void Queued_Timeout_Throws_JOB_TIMEOUT()
    {
        var idle = new DeadIdle();
        var exec = new MainThreadExecutor(idle);
        exec.Initialize();
        // 不 Fire（Idle 停发模拟）→ ExecuteOnMainThread 短超时 → job 留 Queued → JOB_TIMEOUT
        var ex = Assert.Throws<TimeoutException>(() =>
            exec.ExecuteOnMainThread<object>(() => new object(), 500));
        Assert.Contains("JOB_TIMEOUT", ex.Message);
    }

    [Fact]
    public void Queued_Timeout_Cleans_Queue()
    {
        var idle = new DeadIdle();
        var exec = new MainThreadExecutor(idle);
        exec.Initialize();
        try { exec.ExecuteOnMainThread<object>(() => new object(), 500); } catch (TimeoutException) { }
        Assert.Equal(0, exec.QueuedCount);   // D0a 清理——队列空（防迟到执行）
    }

    [Fact]
    public void Executing_Timeout_Does_Not_Mislead()
    {
        // job 已开始执行（Running）但 work 卡住 → EXECUTION_TIMEOUT（非 JOB_TIMEOUT）
        var idle = new DeadIdle();
        var exec = new MainThreadExecutor(idle);
        exec.Initialize();
        var blocked = new System.Threading.ManualResetEventSlim(false);
        var fireTask = System.Threading.Tasks.Task.Run(() =>
        {
            System.Threading.Thread.Sleep(50);
            idle.Fire();   // 让 job 开始——work 内阻塞
        });
        var ex = Assert.Throws<TimeoutException>(() =>
            exec.ExecuteOnMainThread<object>(() => { blocked.Wait(20000); return new object(); }, 400));
        fireTask.Wait(21000);
        Assert.DoesNotContain("JOB_TIMEOUT", ex.Message);
        Assert.Contains("EXECUTION_TIMEOUT", ex.Message);
    }
}
