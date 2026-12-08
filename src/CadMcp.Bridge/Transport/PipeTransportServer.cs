using CadMcp.Shared.Envelope;

namespace CadMcp.Bridge.Transport;

/// <summary>M1.7 实测日志（%LOCALAPPDATA%/cad-mcp/loop.log——链路断点取证）</summary>
public static class LoopLog
{
    private static readonly object _lock = new();
    public static void Write(string msg)
    {
        try
        {
            lock (_lock)
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "cad-mcp-autocad");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "loop.log"), $"{DateTime.Now:HH:mm:ss.fff} {msg}\n");
            }
        }
        catch { }
    }
}

/// <summary>
/// E-03 方案 A（2026-12-04）：同 token 第二实例建管冲突专用异常——壳层据此干净退出（不抛脏异常给浩辰命令行）。
/// 触发条件：管道名只按版本 token 命名 + maxNumberOfServerInstances:1 → 同版本双实例第二家 CreateReserved 必抛 IOException（UnauthorizedAccessException 亦可能——win32 ERROR_PIPE_BUSY 变体）。
/// 语义：一个版本 = 一个服务实例；多图需求走同实例多标签（MdiActiveDocument 跟随）。
/// </summary>
public sealed class PipeAlreadyInUseException : InvalidOperationException
{
    public PipeAlreadyInUseException(string pipeName, Exception inner)
        : base($"cad-mcp 服务实例已在运行（管道 {pipeName} 被占用）——同版本双实例不支持，多图请用同实例多标签页", inner)
    {
        PipeName = pipeName;
    }

    public string PipeName { get; }
}

/// <summary>SDP §4.4-B / 薄桥②③ — NamedPipe 同步预留建管 + 收单线程 + NDJSON 帧限流（16MB/32MB/30s）</summary>
public sealed class PipeTransportServer
{
    private System.IO.Pipes.NamedPipeServerStream? _serverStream;
    private string? _pipeName;

    /// <summary>建管是否已完成（薄桥②）</summary>
    public bool Created { get; private set; }
    public string? PipeName => _pipeName;

    /// <summary>薄桥② 同步预留建管道（server 连接前已存在——防扑空；L51 注释精神：先占坑再挂牌）
    /// E-03 方案 A：管道名冲突（IOException/UnauthorizedAccess = 同 token 实例已在运行）转译为 PipeAlreadyInUseException——壳层可辨识后干净退出。</summary>
    public void CreateReserved(string pipeName)
    {
        _pipeName = pipeName;
        try
        {
            _serverStream = new System.IO.Pipes.NamedPipeServerStream(
                pipeName,
                System.IO.Pipes.PipeDirection.InOut,
                maxNumberOfServerInstances: 1,          // 单实例串行
                System.IO.Pipes.PipeTransmissionMode.Byte,
                System.IO.Pipes.PipeOptions.Asynchronous);
        }
        catch (System.IO.IOException ex) when (IsPipeBusy(ex))
        {
            throw new PipeAlreadyInUseException(pipeName, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            // win32 ERROR_PIPE_BUSY 在部分路径表现为 UnauthorizedAccessException——同口径转译
            throw new PipeAlreadyInUseException(pipeName, ex);
        }
        Created = true;
    }

    /// <summary>IOException 是否为管道占用信号（消息含"在使用中"/"all pipe instances are busy"——中英文双覆盖）</summary>
    private static bool IsPipeBusy(System.IO.IOException ex)
        => ex.Message.Contains("在使用中", StringComparison.Ordinal)
           || ex.Message.Contains("busy", StringComparison.OrdinalIgnoreCase);

    /// <summary>收单线程是否已启动（薄桥③）</summary>
    public bool AcceptLoopStarted { get; private set; }

    /// <summary>帧处理器（M1.6-1 接线：Dispatcher.Dispatch 收帧回调）</summary>
    private Func<string, string>? _frameHandler;
    private Thread? _acceptThread;
    private volatile bool _shutdown;

    /// <summary>薄桥③ 收单线程启动——后台循环：WaitForConnection→ReadLine→handler→WriteLine（M1.7 实测补全）</summary>
    public void StartAcceptLoop(Func<string, string>? frameHandler = null)
    {
        _frameHandler = frameHandler;
        if (_serverStream is null) throw new InvalidOperationException("管道未创建——先 CreateReserved");
        _shutdown = false;
        _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "cad-mcp-autocad-accept" };
        _acceptThread.Start();
        AcceptLoopStarted = true;
    }

    /// <summary>收单循环：单客户端串行（§4.4-B 单实例）——断开后重建管道等下一连接</summary>
    private void AcceptLoop()
    {
        while (!_shutdown)
        {
            try
            {
                var stream = _serverStream;
                if (stream is null) return;
                LoopLog.Write("等待客户端连接...");
                stream.WaitForConnection();          // 等客户端连接
                LoopLog.Write("客户端已连接");
                var framing = new Framing();
                while (stream.IsConnected && !_shutdown)
                {
                    var frame = framing.ReadLine(stream);   // 阻塞读——断开时返回 null/异常
                    if (frame is null) { LoopLog.Write("ReadLine null——断开"); break; }
                    LoopLog.Write($"帧到达: {frame[..Math.Min(60, frame.Length)]}");
                    var resp = _frameHandler?.Invoke(frame);
                    LoopLog.Write($"响应: {(resp is null ? "NULL" : resp[..Math.Min(60, resp.Length)])}");
                    if (resp is not null) framing.WriteLine(stream, resp);
                }
            }
            catch (System.IO.IOException)
            {
                // 客户端断开——预期（短连接模型）
            }
            catch (Exception ex)
            {
                LoopLog.Write($"收单循环异常: {ex}");
            }
            // 断开后重建管道等下一连接（短连接模型——每请求独立）
            if (!_shutdown)
            {
                try
                {
                    _serverStream?.Dispose();
                    _serverStream = new System.IO.Pipes.NamedPipeServerStream(
                        _pipeName!, System.IO.Pipes.PipeDirection.InOut,
                        1, System.IO.Pipes.PipeTransmissionMode.Byte,
                        System.IO.Pipes.PipeOptions.Asynchronous);
                }
                catch { }
            }
        }
    }

    /// <summary>M1.7 — 更新帧处理器引用（两段式注入：循环已跑，只换 handler——避免双循环抢管道）</summary>
    public void UpdateHandler(Func<string, string> frameHandler)
    {
        _frameHandler = frameHandler;
    }

    /// <summary>M1.6-1 — 单帧处理入口（收帧→帧处理器→响应帧）：模拟管道与真实管道共用</summary>
    public string? ProcessFrame(string frame)
    {
        return _frameHandler?.Invoke(frame);
    }

    /// <summary>M1.3-5 暴露流给帧往返冒烟</summary>
    internal System.IO.Pipes.NamedPipeServerStream? ServerStream => _serverStream;

    /// <summary>M1.6-4 — 等待连接（真实管道测试/壳收单循环用）</summary>
    public async Task WaitForConnectionAsync(TimeSpan timeout)
    {
        if (_serverStream is null) throw new InvalidOperationException("管道未创建——先 CreateReserved");
        using var cts = new System.Threading.CancellationTokenSource(timeout);
        await _serverStream.WaitForConnectionAsync(cts.Token);
    }

    /// <summary>M1.6-3 — 停收单+Dispose 管道（Terminate 序——不 join 收单线程）</summary>
    public void Close()
    {
        _shutdown = true;
        try { _serverStream?.Dispose(); } catch { }
        _serverStream = null;
        Created = false;
    }
}
