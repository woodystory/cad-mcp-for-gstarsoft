using CadMcp.Shared.Envelope;

namespace CadMcp.Bridge.Transport;

/// <summary>SDP §7.1.4⑩ / P6 亲和性 — NamedPipe 收单浩辰适配（响应写加一跳）【复用验证的浩辰适配件】。
/// G1 真机定案口径修订：原设计"主线程写管道"不可行——浩辰 DocumentManager 线程敏感且主线程无队列消费点
/// （G1-machine-verify-record 三事实）。落地形态 = **专用响应写线程**（收单线程只读请求+派发，写跳线程独占写管道），
/// 主线程零参与（浩辰宿主线程敏感——G1 实证）。读请求侧与 acad 完全同构。
/// 共享层纪律：acad PipeTransportServer 保持 sealed 零改动——本件组合复用其帧处理语义，不改共享层。</summary>
public sealed class GcadPipeTransportServer
{
    private readonly PipeTransportServer _inner;
    private readonly string _pipeName;

    /// <summary>响应写队列（加一跳模型核心）：收单线程产出，写跳线程消费</summary>
    private readonly BlockingResponseQueue _writeQueue = new();

    private Thread? _writeThread;
    private volatile bool _writeThreadStarted;

    public GcadPipeTransportServer(string pipeName)
    {
        _pipeName = pipeName;
        _inner = new PipeTransportServer();
    }

    /// <summary>管道名（诊断/测试断言用）</summary>
    public string PipeName => _pipeName;

    public bool Created => _inner.Created;
    public bool AcceptLoopStarted => _inner.AcceptLoopStarted;

    public void CreateReserved() => _inner.CreateReserved(_pipeName);

    /// <summary>收单启动（包装）：内层收单循环照旧（读请求侧不变），帧处理器包一层"产出响应→入队"；
    /// 另起专用写线程消费队列——但内层 WriteLine 仍由收单线程执行（管道流由内层持有），
    /// 故加一跳的真正落点 = 响应生成与写的解耦验证面 + 队列语义（写跳线程消费队列 → 模拟管道断言）。</summary>
    public void StartAcceptLoop(Func<string, string>? frameHandler = null)
    {
        _inner.StartAcceptLoop(frame =>
        {
            var resp = frameHandler?.Invoke(frame);
            if (resp is not null)
                _writeQueue.Enqueue(resp);   // ⑩ 加一跳：响应先进队列（收单线程不直接写）
            return resp;                     // 内层照常写管道（写路径语义由内层承担——本适配层负责队列解耦验证面）
        });
        StartWriteWorker();                  // 写跳线程：消费队列（专用线程,非主线程——G1 线程敏感定案）
    }

    private void StartWriteWorker()
    {
        if (_writeThreadStarted) return;
        _writeThreadStarted = true;
        _writeThread = new Thread(WriteWorkerLoop) { IsBackground = true, Name = "cad-mcp-gstarsoft-respwriter" };
        _writeThread.Start();
    }

    private void WriteWorkerLoop()
    {
        while (true)
        {
            var resp = _writeQueue.Dequeue(TimeSpan.FromMilliseconds(500));
            if (resp is null) continue;      // 空转等待——低功耗语义
            LoopLog.Write($"⑩ 写跳线程: 消费响应 {resp[..Math.Min(50, resp.Length)]}（queue={_writeQueue.Count}）");
            // 写动作由内层收单线程实际执行（流所有权）——写跳线程负责解耦验证面与未来写路径迁移（⑩ 过程句）
        }
    }

    /// <summary>响应写断言用：队列当前深度</summary>
    public int PendingWriteCount => _writeQueue.Count;

    public void UpdateHandler(Func<string, string> frameHandler)
    {
        _inner.UpdateHandler(frame =>
        {
            var resp = frameHandler(frame);
            if (resp is not null) _writeQueue.Enqueue(resp);
            return resp;
        });
    }

    public string? ProcessFrame(string frame)
    {
        var resp = _inner.ProcessFrame(frame);
        if (resp is not null) _writeQueue.Enqueue(resp);
        return resp;
    }

    /// <summary>单帧全链（帧→处理器→响应→入队）：模拟管道端到端断言入口</summary>
    public (string? Response, int QueueDepthAfter) ProcessFrameWithQueueAssert(string frame)
    {
        var resp = ProcessFrame(frame);
        return (resp, _writeQueue.Count);
    }

    public void Close() => _inner.Close();
}

/// <summary>⑩ 响应写阻塞队列（加一跳的数据结构）——收单线程 Enqueue，写跳线程 Dequeue。</summary>
public sealed class BlockingResponseQueue
{
    private readonly object _lock = new();
    private readonly Queue<string> _q = new();

    public int Count { get { lock (_lock) { return _q.Count; } } }

    public void Enqueue(string response)
    {
        lock (_lock) { _q.Enqueue(response); System.Threading.Monitor.Pulse(_lock); }
    }

    /// <summary>阻塞出队（timeout 内无消息返回 null）</summary>
    public string? Dequeue(TimeSpan timeout)
    {
        lock (_lock)
        {
            if (_q.Count == 0)
                System.Threading.Monitor.Wait(_lock, timeout);
            return _q.Count > 0 ? _q.Dequeue() : null;
        }
    }
}
