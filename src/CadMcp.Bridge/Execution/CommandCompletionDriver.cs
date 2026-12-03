using CadMcp.Bridge.Dispatch;

namespace CadMcp.Bridge.Execution;

/// <summary>SDP §4.4-E.1 / 薄桥⑫ CommandCompletionDriver【新建——gcad 移植首个纯新建件】。
/// 浩辰主线程调度驱动器（轮询兜底混合模式——闸门 B-P5 结案 F=0：完成事件不可依赖）。
/// 三机制叠加保证队列不静默驻留：
///   ① 轮询兜底——System.Timers.Timer 定时搬运（默认 300ms，200-500ms 窗）
///   ② 完成回调加速器——壳侧挂浩辰"命令完成事件"（P5 实测交互间隙才可能触发），触发即立即搬运
///   ③ Terminate 幂等解挂——停止 Timer + 解除加速器 + 队列清空（二次 Terminate 不抛）
/// 接口形状对 acad IdleDriver 语义（Enqueue/DriverIdle/Terminate 不变——调用方无感）。
/// SupportsReadBypass=true（⑰ §4.8 能力位——浩辰只读可跨线程，闸门 B-P2 实测）。</summary>
public sealed class CommandCompletionDriver : ISchedulerDriver, IDisposable
{
    private readonly MainThreadExecutor _executor;
    private readonly System.Timers.Timer _timer;
    private volatile bool _terminated;

    /// <summary>加速器回调注册位：壳侧（19a ⑨b 接线）把浩辰命令完成事件挂到 Action；触发即立即 Drain。
    /// P5 结案：F=0 不可依赖——只作加速器，不作为唯一驱动源。</summary>
    public Action? CompletionAccelerator { get; set; }

    /// <summary>轮询间隔（默认 300ms——SDP 200-500ms 窗中值）</summary>
    public int PollIntervalMs { get; }

    /// <summary>加速器触发次数（诊断/验收观察位）</summary>
    public int AcceleratorFiredCount { get; private set; }

    /// <summary>轮询搬运次数（诊断/验收观察位）</summary>
    public int PollDrainCount { get; private set; }

    public CommandCompletionDriver(MainThreadExecutor executor, int pollIntervalMs = 300)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        if (pollIntervalMs is < 200 or > 500)
            throw new ArgumentOutOfRangeException(nameof(pollIntervalMs), "轮询间隔必须在 200-500ms 窗内（§4.4-E.1 定案）");
        PollIntervalMs = pollIntervalMs;

        _timer = new System.Timers.Timer(pollIntervalMs) { AutoReset = true };
        _timer.Elapsed += (_, _) =>
        {
            if (_terminated) return;
            PollDrainCount++;
            _executor.Drain();      // 线程安全：Drain 内部 lock(_gate)
        };
        _timer.Start();
    }

    /// <summary>⑰ 能力位：浩辰只读跨线程成立（P2 实测）——旁路绕队不绕锁</summary>
    public bool SupportsReadBypass => !_terminated;

    /// <summary>⑰ ReadDirect：工作线程直读（旁路语义——当前阶段占位直执行，锁纪律由 Invoker 读锁承担）</summary>
    public T ReadDirect<T>(Func<T> readWork) => readWork();

    /// <summary>加速器触发（壳侧事件回调调此方法；测试直接调）——立即搬运一次</summary>
    public void FireAccelerator()
    {
        if (_terminated) return;
        AcceleratorFiredCount++;
        CompletionAccelerator?.Invoke();
        _executor.Drain();
    }

    /// <summary>Terminate 幂等解挂：停 Timer + 解加速器 + 队列清空 + 二次调用不抛（⑫ 验收核心）</summary>
    public void Terminate()
    {
        if (_terminated) return;            // 幂等：二次调用直接返回
        _terminated = true;
        _timer.Stop();
        _timer.Dispose();
        CompletionAccelerator = null;
        _executor.Terminate();              // 队列清空 + 拒新（MainThreadExecutor 侧）
    }

    public void Dispose() => Terminate();
}
