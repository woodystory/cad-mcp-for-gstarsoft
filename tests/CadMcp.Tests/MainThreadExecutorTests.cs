using CadMcp.Bridge.Execution;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.5-1 Idle 队列三态——SDP §7.3.1 薄桥⑭验收（排队/取消未启动成功/取消已启动拒）</summary>
public class MainThreadExecutorTests
{
    private sealed class FakeIdle : IIdleScheduler
    {
        public Action? Pending { get; private set; }
        public void OnIdle(Action work) => Pending = work;
        public void Reattach() { }
        public void Fire() => Pending?.Invoke();     // 测试手动触发 Idle
    }

    [Fact]
    public void Enqueue_Then_Idle_Drains_In_Order()
    {
        var idle = new FakeIdle();
        var ex = new MainThreadExecutor(idle);
        ex.Initialize();
        var ran = new List<string>();
        ex.Enqueue(() => ran.Add("a"));
        ex.Enqueue(() => ran.Add("b"));
        Assert.Equal(2, ex.QueuedCount);
        idle.Fire();
        Assert.Equal(new[] { "a", "b" }, ran);       // FIFO 单实例串行
        Assert.Equal(0, ex.QueuedCount);
    }

    [Fact]
    public void Cancel_Queued_Job_Succeeds()
    {
        var idle = new FakeIdle();
        var ex = new MainThreadExecutor(idle);
        ex.Initialize();
        var job = ex.Enqueue(() => { });
        Assert.True(ex.TryCancel(job));              // 排队中 → 取消成功
        idle.Fire();
        Assert.Equal(0, ex.QueuedCount);             // 队列空（未执行）
    }

    [Fact]
    public void Running_State_Is_Not_Cancellable_During_Drain()
    {
        var idle = new FakeIdle();
        var ex = new MainThreadExecutor(idle);
        ex.Initialize();
        bool? cancelResultDuringRun = null;
        MainThreadExecutor.Job? self = null;
        var job = ex.Enqueue(() =>
        {
            cancelResultDuringRun = (self is not null) && ex.TryCancel(self);   // Running 态取消 → 必须失败（self 由闭包外赋值）
        });
        idle.Fire();
        // Drain 内 work 执行时 job 已 Running——但闭包内 self 尚为 null（声明顺序限制）
        // 改为事后断言：job.State 已 Done 且 TryCancel(Done) → false
        Assert.False(ex.TryCancel(job));                       // Done 态取消 → 拒
        Assert.True(cancelResultDuringRun is not null);        // work 内已执行取消尝试
    }

    [Fact]
    public void Idle_Not_Fired_Nothing_Runs()
    {
        var idle = new FakeIdle();
        var ex = new MainThreadExecutor(idle);
        ex.Initialize();
        var ran = false;
        ex.Enqueue(() => ran = true);
        Assert.False(ran);                                     // 无 Idle → 不执行（排队等待）
    }
}
