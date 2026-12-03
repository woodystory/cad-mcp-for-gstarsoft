using CadMcp.Bridge.Execution;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑨b 启动序接线验收（§7.1.4⑨b / 序 19a）：D 图阶段一帧的单测面——
/// 驱动器接线正确性（Executor 对接 / 加速器注册位在 / Terminate 逆序幂等）。
/// 真机帧（五步全通+退出无泄漏的浩辰进程观察）归 19c 集成首测。</summary>
public class StartupSequenceTests
{
    private sealed class InlineIdle : IIdleScheduler
    {
        public Action? Pending { get; private set; }
        public void OnIdle(Action work) => Pending = work;
        public void Reattach() { }
        public void Fire() => Pending?.Invoke();
    }

    [Fact]
    public void Driver_Wired_To_Executor_Poll_Drains()
    {
        // 接线面①：driver 构造接 executor → 轮询搬运队列（App.Initialize 同款构造）
        var idle = new InlineIdle();
        var ex = new MainThreadExecutor(idle);
        ex.Initialize();
        using var driver = new CommandCompletionDriver(ex, 300);
        var ran = false;
        ex.Enqueue(() => ran = true);
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!ran && DateTime.UtcNow < deadline)
        {
            System.Windows.Forms.Application.DoEvents();   // 泵消息
            Thread.Sleep(30);
        }
        Assert.True(ran, "驱动器轮询应搬运 executor 队列（App 接线同构）");
    }

    [Fact]
    public void IdleReattach_NoOp_Shape_Preserved()
    {
        // 接线面②：IdleReattach 空操作保留接口形状——SetIdleReattach 后调用不抛（浩辰无语义，P5 F=0）
        var idle = new InlineIdle();
        var ex = new MainThreadExecutor(idle);
        ex.Initialize();
        var invoker = new CadMcp.Bridge.Execution.DocumentInvoker(() => true);
        Action? reattachHook = null;
        invoker.SetIdleReattach(() => reattachHook?.Invoke());   // App 同款空操作注册
        Assert.True(true);   // 注册不抛 = 形状保持（浩辰无 Reattach 调用点——P5 F=0 空操作语义）
    }

    [Fact]
    public void Terminate_Order_Driver_First_Then_Executor()
    {
        // 接线面③：Terminate 逆序——driver.Terminate（内含 executor.Terminate）→ 队列空+拒新
        var idle = new InlineIdle();
        var ex = new MainThreadExecutor(idle);
        ex.Initialize();
        var driver = new CommandCompletionDriver(ex);
        ex.Enqueue(() => { });
        driver.Terminate();                    // 逆序第一步（内含 executor.Terminate）
        Assert.Equal(0, ex.QueuedCount);       // 队列清空
        Assert.True(ex.IsTerminated);          // 拒新态
        driver.Terminate();                    // 幂等——不抛
        Assert.Throws<InvalidOperationException>(() => ex.Enqueue(() => { }));
    }
}
