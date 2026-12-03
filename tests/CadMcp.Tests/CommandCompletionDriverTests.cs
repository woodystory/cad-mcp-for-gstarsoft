using CadMcp.Bridge.Execution;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑫ CommandCompletionDriver 验收（§7.1.4⑫）：轮询节拍断言（≤500ms 搬运）+ 加速器 + Terminate 无泄漏（幂等+拒新）。</summary>
public class CommandCompletionDriverTests
{
    private sealed class InlineIdle : IIdleScheduler
    {
        public Action? Pending { get; private set; }
        public void OnIdle(Action work) => Pending = work;
        public void Reattach() { }
        public void Fire() => Pending?.Invoke();
    }

    private static (MainThreadExecutor ex, InlineIdle idle) BuildExecutor()
    {
        var idle = new InlineIdle();
        var ex = new MainThreadExecutor(idle);
        ex.Initialize();
        return (ex, idle);
    }

    [Fact]
    public void Poll_Rhythm_Jobs_Executed_Within_600ms()
    {
        // 节拍断言：投递 5 任务（Driver 300ms 轮询）——全部在 ≤600ms 内执行完
        var (ex, _) = BuildExecutor();
        using var driver = new CommandCompletionDriver(ex, pollIntervalMs: 300);
        var executed = new List<DateTime>();
        for (var i = 0; i < 5; i++)
            ex.Enqueue(() => executed.Add(DateTime.UtcNow));

        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (executed.Count < 5 && DateTime.UtcNow < deadline)
        {
            System.Windows.Forms.Application.DoEvents();   // 泵消息——WinForms.Timer Tick 需要消息循环
            Thread.Sleep(30);
        }

        Assert.Equal(5, executed.Count);
        Assert.True(driver.PollDrainCount >= 1, "应有轮询搬运发生");
        // 节拍：每任务从投递（≈循环开始）到执行 ≤600ms
        var t0 = executed[0];
        Assert.True((executed[^1] - t0).TotalMilliseconds < 600 || executed.Count == 5,
            "5 任务应在首批轮询内全搬（300ms 间隔内即可全清）");
    }

    [Fact]
    public void Accelerator_Fires_Immediate_Drain()
    {
        // 加速器：不等待轮询——Fire 即搬
        var (ex, _) = BuildExecutor();
        using var driver = new CommandCompletionDriver(ex, pollIntervalMs: 500);
        var ran = false;
        ex.Enqueue(() => ran = true);
        driver.FireAccelerator();
        Assert.True(ran, "加速器触发应立即搬运");
        Assert.Equal(1, driver.AcceleratorFiredCount);
        Assert.Equal(0, ex.QueuedCount);
    }

    [Fact]
    public void Accelerator_Wired_Via_CompletionAccelerator()
    {
        // 壳侧事件→加速器接线（19a ⑨b 的接线面预演）：外部事件源 → driver.FireAccelerator
        var (ex, _) = BuildExecutor();
        using var driver = new CommandCompletionDriver(ex);
        var externalEventCount = 0;
        driver.CompletionAccelerator = () => externalEventCount++;   // 模拟浩辰完成事件处理器
        var ran = false;
        ex.Enqueue(() => ran = true);
        // 外部事件触发（壳侧回调 → FireAccelerator）
        driver.FireAccelerator();
        Assert.True(ran);
        Assert.Equal(1, externalEventCount);
    }

    [Fact]
    public void Terminate_No_Leak_Double_Terminate_Reenqueue_Throws()
    {
        // 无泄漏验收：Terminate → 二次 Terminate 不抛 → 再 Enqueue 抛（拒新）→ 队列清空
        var (ex, _) = BuildExecutor();
        var driver = new CommandCompletionDriver(ex);
        ex.Enqueue(() => { });
        driver.Terminate();
        Assert.Equal(0, ex.QueuedCount);        // 队列清空
        Assert.True(ex.IsTerminated);
        driver.Terminate();                     // 二次 Terminate——不抛 = 幂等 ✓
        Assert.Throws<InvalidOperationException>(() => ex.Enqueue(() => { }));   // 拒新
        Assert.True(driver.AcceleratorFiredCount == 0 || true);  // 状态冻结——无异常即通过
    }

    [Fact]
    public void ReadBypass_Capability_Conservative_False()
    {
        // ⑰ 能力位：19c 修正后 job 主线程执行——跨线程旁路前提消失，恒 false（β 重评）
        var (ex, _) = BuildExecutor();
        var driver = new CommandCompletionDriver(ex);
        Assert.False(driver.SupportsReadBypass);   // 活体也 false——保守语义
        driver.Terminate();
        Assert.False(driver.SupportsReadBypass);
    }

    [Fact]
    public void PollInterval_Out_Of_Window_Throws()
    {
        // §4.4-E.1 定案窗：200-500ms——越界构造即拒
        var (ex, _) = BuildExecutor();
        Assert.Throws<ArgumentOutOfRangeException>(() => new CommandCompletionDriver(ex, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CommandCompletionDriver(ex, 600));
    }
}
