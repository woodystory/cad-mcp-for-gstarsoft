using CadMcp.Bridge.Discovery;
using CadMcp.Bridge.Dispatch;
using CadMcp.Bridge.Execution;
using CadMcp.Bridge.Transport;
using CadMcp.Shared.Envelope;   // EnvelopeCodec（M1.6-1 帧处理器挂接）

namespace CadMcp.Bridge.Lifecycle;

/// <summary>
/// SDP §4.4-A / M1.3+M1.6 — 六步启动序 + Terminate 清理 + 崩溃自愈。
/// 序 2 浩辰化（⑨ 前置搬运）：与 AcadApp 逐行同构，仅两处浩辰适配——
/// ① token/版本由壳程序集名推导（cad-mcp-gcad23/2425/26 → 各自版本集，序 6 版本串数据源）；
/// ② Idle 语义差异（闸门 B P1：浩辰 Idle=命令间隙单次触发）→ Inline 占位不挂 Idle（轮询兜底语义先行，序 10/19 正式替换）。
/// </summary>
public sealed class GcadApp
{
    /// <summary>启动步骤追踪（测试断言用——六步每步可达）</summary>
    public List<string> Steps { get; } = new();

    public CommandDispatcher Dispatcher { get; private set; } = new(new Dictionary<string, Commands.IAcadCommand>(), "");
    public MainThreadExecutor Executor { get; private set; } = new(new InlineIdleScheduler());
    /// <summary>骨架默认恒真守卫（期望文档未携带即放行，preflight 域管）——真值守卫由宿主壳 SetRevalidate 注入（E-02 修复）</summary>
    public DocumentInvoker Invoker { get; private set; } = new(_ => true);
    public PipeTransportServer Transport { get; private set; } = new();
    public TransportDiscovery Discovery { get; private set; } = new();

    /// <summary>骨架期 Inline scheduler（真实浩辰调度器挂接 = ⑫ CommandCompletionDriver——序 19 注入；闸门 B：浩辰 Idle 非持续语义，禁抄 acad Idle 写法）</summary>
    public sealed class InlineIdleScheduler : IIdleScheduler
    {
        public void OnIdle(Action work) { /* 序 19a：⑫ 调度器浩辰实现后替换注入 */ }
        public void Reattach() { /* 测试占位——无真实挂接 */ }
    }

    /// <summary>壳程序集名 → 家族 token（cad-mcp 家族隔离：discovery 目录/管道名按 token 区分——对位 acad25 壳 Token 常量，浩辰版由程序集名推导避免三壳源码分叉）</summary>
    public static string TokenFromAssembly(string assemblyName)
    {
        return assemblyName switch
        {
            "gcad23" => "cad-mcp-gcad23",
            "gcad2425" => "cad-mcp-gcad2425",
            "gcad26" => "cad-mcp-gcad26",
            _ => $"cad-mcp-{assemblyName.ToLowerInvariant()}",
        };
    }

    /// <summary>
    /// 六步启动序。
    /// <paramref name="trace"/>：逐步骤探针回调（2026-12-06 补——原实现只在全部成功后一次性输出 ④，
    /// 崩在 step1..step6 任一步时日志停在 ③ 后无声消失，24/25 的崩溃现场因此完全不可诊断）。
    /// 壳注入 BootDiag.Log；acad/单测不传即零开销。
    /// </summary>
    public void Initialize(string token, int? fakePid = null, Dispatch.CadOpContext? cadCtx = null, Execution.IIdleScheduler? idleScheduler = null, string? productYear = null, Action<string>? trace = null)
    {
        Steps.Clear();
        void T(string s)
        {
            Steps.Add(s);
            try { trace?.Invoke(s); } catch { /* 探针绝不干扰主流程 */ }
        }

        DispatcherToken = token;
        T("step1-config");
        if (idleScheduler is not null)
            Executor = new MainThreadExecutor(idleScheduler);   // 壳注入真调度器（序 19 起生效）
        Executor.Initialize();
        T("step2-idle");
        Invoker.Initialize();
        T("step3-doclock");
        var commandCount = BuildCommandTable();
        Dispatcher = new CommandDispatcher(BuildCommandDictionary(), token, cadCtx);
        T($"step4-commands:{commandCount}");
        Transport.CreateReserved($"cad-mcp-gstarsoft-{token}");
        Transport.StartAcceptLoop(frame => EnvelopeCodec.SerializeResponse(Dispatcher.Dispatch(frame)));
        T("step5-transport");
        if (!Transport.Created) throw new InvalidOperationException("六步序违例：⑥ 发现发布先于 ⑤ 建管道——门牌先挂会致 server 扑空");
        if (!Transport.AcceptLoopStarted) throw new InvalidOperationException("六步序违例：⑥ 发现发布先于 ⑤ 收单启动——门牌挂出但无人接单");
        Discovery.Write(new Shared.Discovery.DiscoveryInfo
        {
            Token = token,
            Pid = fakePid ?? System.Diagnostics.Process.GetCurrentProcess().Id,
            ProcessStartUtc = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime(),
            Transport = "pipe",
            Endpoint = $"cad-mcp-gstarsoft-{token}",
            AcadVersion = productYear ?? "2026",   // #48 多版本：壳注入产品年（2023/2024/2025/2026），默认最新——序 6 版本串注入的数据源
            Host = "gstarsoft",                    // 序 4 宿主位（§4.6-A）：发现期甄别字段——gcad server 三态断言数据源
        });
        T("step6-discovery");
        _pid = fakePid ?? System.Diagnostics.Process.GetCurrentProcess().Id;
    }

    private int _pid;
    public int DiscoveryInfoPid() => _pid;

    public int BuildCommandTable()
    {
        var count = typeof(Commands.IAcadCommand).Assembly
            .GetTypes().Where(t => typeof(Commands.IAcadCommand).IsAssignableFrom(t) && !t.IsInterface)
            .Count();
        return count;
    }

    public Dictionary<string, Commands.IAcadCommand> BuildCommandDictionary()
        => typeof(Commands.IAcadCommand).Assembly
            .GetTypes().Where(t => typeof(Commands.IAcadCommand).IsAssignableFrom(t) && !t.IsInterface)
            .Select(t => (Commands.IAcadCommand)Activator.CreateInstance(t)!)
            .ToDictionary(c => c.Name, c => c);

    /// <summary>M1.7 — 六步后补挂 CadOpContext（两段式注入：真 Executor 引用在 Initialize 后才确定）</summary>
    public void AttachCadContext(Dispatch.CadOpContext ctx)
    {
        Dispatcher = new CommandDispatcher(BuildCommandDictionary(), DispatcherToken, ctx);
        Transport.UpdateHandler(frame => EnvelopeCodec.SerializeResponse(Dispatcher.Dispatch(frame)));   // 仅更新 handler 引用（不重复起循环——避免双线程抢管道）
    }

    /// <summary>Initialize 时保存的 token（AttachCadContext 重建 Dispatcher 用）</summary>
    public string DispatcherToken { get; private set; } = "";

    /// <summary>薄桥㉓㉔ Terminate：停收单→Dispose（不 join）→自属清理（pid+token 双比对）</summary>
    public void Terminate(string token, int? fakePid = null)
    {
        Discovery.RemoveSelf(fakePid ?? System.Diagnostics.Process.GetCurrentProcess().Id, token);
        Transport.Close();      // 停收单语义占位（真实 Dispose 在浩辰壳 IExtensionApplication.Terminate——序 19a 事件解挂）
    }

    /// <summary>薄桥㉕ M1.6-2 崩溃自愈：新实例启动时清理同 token 旧残留（pid 不同=旧实例已死）</summary>
    public void HealOrphan(string token, int oldPid)
    {
        Discovery.RemoveSelf(oldPid, token);   // 双比对：oldPid+token 的残留被删（若文件里 pid/token 匹配）
    }
}
