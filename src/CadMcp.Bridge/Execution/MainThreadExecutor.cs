using CadMcp.Bridge.Transport;

namespace CadMcp.Bridge.Execution;

/// <summary>Idle 挂接抽象（测试注入 FakeIdle；生产由 acad25 壳注入 AutoCAD Idle 事件）</summary>
public interface IIdleScheduler
{
    /// <summary>CAD 空闲时回调（Idle 事件）——实现方保证在 CAD 主线程触发</summary>
    void OnIdle(Action work);

    /// <summary>M3.2 自查③（#16 修复路径 C）：事务边界后重挂——幂等（Detach+重挂）</summary>
    void Reattach();
}

/// <summary>SDP §4.4-D / M1.5-1 — MainThreadExecutor（薄桥⑭）：Idle 队列三态 CAS</summary>
public sealed class MainThreadExecutor
{
    /// <summary>队列项三态：Queued（排队未启动）/ Running（已启动不可取消）/ Done</summary>
    public enum JobState { Queued, Running, Done }

    public sealed class Job
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public Action Work { get; set; } = () => { };
        public JobState State { get; internal set; } = JobState.Queued;
        public DateTime EnqueuedAt { get; init; } = DateTime.UtcNow;   // #14 JOB_TIMEOUT：排队起点
    }

    private readonly object _gate = new();
    private readonly Queue<Job> _queue = new();
    private readonly IIdleScheduler _scheduler;
    private Job? _current;

    public MainThreadExecutor(IIdleScheduler scheduler) => _scheduler = scheduler;

    public void Initialize()
    {
        // Idle 挂接：CAD 空闲时 drain 队列（真实挂接由壳注入 scheduler——此处注册 drain 回调）
        _scheduler.OnIdle(Drain);
    }

    /// <summary>入队（排队）</summary>
    public Job Enqueue(Action work)
    {
        lock (_gate)
        {
            if (_terminated)
                throw new InvalidOperationException("MainThreadExecutor 已 Terminate——拒绝新任务（⑫ 无泄漏验收面）");
            var job = new Job { Work = work };
            _queue.Enqueue(job);
            return job;
        }
    }

    /// <summary>取消——三态 CAS：Queued→移除成功；Running/Done→拒绝</summary>
    public bool TryCancel(Job job)
    {
        lock (_gate)
        {
            if (job.State != JobState.Queued) return false;      // 已启动/已完成 → 拒
            var remaining = new Queue<Job>(_queue.Where(j => j != job));
            _queue.Clear();
            foreach (var j in remaining) _queue.Enqueue(j);
            return true;                                          // 未启动 → 取消成功
        }
    }

    /// <summary>Idle 时逐个 drain（单实例串行——§4.4-B）</summary>
    public void Drain()
    {
        while (true)
        {
            Job? job = null;
            lock (_gate)
            {
                if (_queue.Count == 0)
                {
                    LoopLog.Write($"Drain: 队列空 inst={GetHashCode():X}");
                    return;
                }
                job = _queue.Dequeue();
                job.State = JobState.Running;      // CAS：排队→运行（此处后不可取消）
                _current = job;
            }
            try
            {
                job.Work();                        // CAD 主线程执行
            }
            finally
            {
                lock (_gate)
                {
                    job.State = JobState.Done;
                    _current = null;
                }
            }
        }
    }


    /// <summary>M3.2 路径 B：kick 回调（Idle 停发时踢醒主线程——壳注入 COM SendCommand）</summary>
    public static Action? IdleKick { get; set; }

    /// <summary>M1.7 实测补——同步主线程执行（收单线程调用：Enqueue→Idle 主线程跑→Wait→结果）——acdbmgd 主线程铁律</summary>
    public T ExecuteOnMainThread<T>(Func<T> work, int timeoutMs = 30000)
    {
        // 19c 修正（2026-12-03 死锁实证）：主线程投递内嵌套主线程投递=自死锁
        // （外层 job 占主线程 → 消息泵阻塞 → 内层 Tick 永不来 → 8s JOB_TIMEOUT）
        // 解法 = Send 语义：当前线程已是主线程时直接内联执行（不排队）
        if (Environment.CurrentManagedThreadId == MainThreadIdOverride && MainThreadIdOverride != 0)
        {
            LoopLog.Write("ExecuteOnMainThread: 已在主线程——内联直执行（重入防死锁）");
            return work();
        }
        var done = new ManualResetEventSlim(false);
        T result = default!;
        Exception? error = null;
        LoopLog.Write($"ExecuteOnMainThread: 入队 inst={GetHashCode():X} queued={QueuedCount + 1}");
        var myJob = Enqueue(() =>
        {
            try { LoopLog.Write("主线程执行开始"); result = work(); LoopLog.Write("主线程执行完成"); }
            catch (Exception ex) { LoopLog.Write($"主线程执行异常: {ex}"); error = ex; }
            finally { done.Set(); }
        });
        var kicked = false;
        var kickTimer = new System.Threading.Timer(_ =>
        {
            if (!kicked && !done.IsSet && IdleKick is not null)
            {
                kicked = true;
                LoopLog.Write("ExecuteOnMainThread: 5s 未消费——kick 踢醒主线程");
                try { IdleKick(); } catch (Exception ex) { LoopLog.Write($"kick 异常: {ex.Message}"); }
            }
        }, null, 5000, System.Threading.Timeout.Infinite);
        var waitOk = done.Wait(timeoutMs);
        kickTimer.Dispose();
        LoopLog.Write($"ExecuteOnMainThread: Wait 完成 error={(error is not null ? error.Message : "无")} ok={waitOk}");
        if (!waitOk)
        {
            // #14 JOB_TIMEOUT 区分：job 从未开始（Queued）=排队超时→JOB_TIMEOUT；已开始（Running）=执行超时→EXECUTION_TIMEOUT
            var wasQueued = myJob.State == JobState.Queued;
            lock (_gate)
            {
                if (myJob.State == JobState.Queued)
                {
                    // 排队超时——从队列移除（D0a 防迟到执行）
                    var remaining = new Queue<Job>();
                    while (_queue.Count > 0)
                    {
                        var j = _queue.Dequeue();
                        if (!ReferenceEquals(j, myJob)) remaining.Enqueue(j);
                    }
                    while (remaining.Count > 0) _queue.Enqueue(remaining.Dequeue());
                    myJob.State = JobState.Done;
                }
                LoopLog.Write($"ExecuteOnMainThread: 超时 job 清理 queued={_queue.Count} wasQueued={wasQueued}");
            }
            LoopLog.Write($"ExecuteOnMainThread: 超时 {timeoutMs}ms——{(wasQueued ? "排队未消费（JOB_TIMEOUT）" : "执行未完成（EXECUTION_TIMEOUT）")}");
            if (wasQueued)
                throw new TimeoutException($"JOB_TIMEOUT：排队 {timeoutMs}ms 未获调度——任务已取消（幻影写防护）");
            throw new TimeoutException($"EXECUTION_TIMEOUT：主线程执行超时（{timeoutMs}ms）——任务已中止");
        }
        if (error is not null) throw error;
        return result;
    }

    /// <summary>测试/状态查询：当前排队数</summary>
    private volatile bool _terminated;

    /// <summary>19c 重入检测：主线程 ID（壳 Initialize 主线程注入——0=未注入则不启用重入内联）</summary>
    public static int MainThreadIdOverride { get; set; }

    /// <summary>⑫ Terminate：队列清空 + 拒新入队（幂等——二次调用不抛）。壳退出时由驱动器统一调。</summary>
    public void Terminate()
    {
        lock (_gate)
        {
            if (_terminated) return;            // 幂等
            _terminated = true;
            _queue.Clear();
        }
        LoopLog.Write("MainThreadExecutor.Terminate: 队列清空+拒新");
    }

    /// <summary>Terminate 后拒新入队（⑫ 无泄漏验收面）</summary>
    public bool IsTerminated { get { lock (_gate) { return _terminated; } } }

    public int QueuedCount { get { lock (_gate) { return _queue.Count; } } }
}
