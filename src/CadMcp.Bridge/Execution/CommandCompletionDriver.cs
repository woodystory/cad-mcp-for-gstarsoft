using CadMcp.Bridge.Dispatch;

namespace CadMcp.Bridge.Execution;

/// <summary>SDP §4.4-E.1 / 薄桥⑫ CommandCompletionDriver【新建——gcad 移植首个纯新建件】。
/// 浩辰主线程调度驱动器（轮询兜底混合模式——闸门 B-P5 结案 F=0：完成事件不可依赖）。
/// ★ 19c 首测修正（2026-12-03）：System.Timers.Timer 在工作线程 Tick → job 在工作线程执行 →
///   浩辰 DocumentManager 工作线程取文档=null（G1 三事实①复现）——换 **WinForms.Timer**：
///   构造在浩辰主线程（Initialize 六步天然主线程），WinForms.Timer Tick 天然在主线程消息泵执行——
///   **job 回到主线程**，DocumentManager 可取（= acad Idle 的浩辰等价物）。
/// 三机制叠加保证队列不静默驻留：
///   ① 轮询兜底——WinForms.Timer 定时搬运（默认 300ms，200-500ms 窗，主线程 Tick）
///   ② 完成回调加速器——壳侧挂浩辰"命令完成事件"（P5 实测 F=0 不可依赖，加速器角色）
///   ③ Terminate 幂等解挂——停 Timer + 解加速器 + 队列清空（二次 Terminate 不抛）
/// SupportsReadBypass 回归保守 false（19c 修正后 job 主线程执行，跨线程旁路前提消失——β 重评）。</summary>
public sealed class CommandCompletionDriver : ISchedulerDriver, IDisposable
{
    private readonly MainThreadExecutor _executor;
    private readonly System.Windows.Forms.Timer _timer;   // 19c 修正：主线程消息泵 Timer（Tick 天然主线程）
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

        _timer = new System.Windows.Forms.Timer { Interval = pollIntervalMs };
        _timer.Tick += (_, _) =>
        {
            if (_terminated) return;
            PollDrainCount++;
            _executor.Drain();      // 主线程 Tick——job 主线程执行（19c 修正核心）
        };
        _timer.Start();
    }

    /// <summary>⑰ 能力位：19c 修正后 job 主线程执行——读旁路"跨线程"前提消失，回归保守 false（β 重评）。
    /// 接口保留（驱动器活体判定用途不变）。</summary>
    public bool SupportsReadBypass => false;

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
