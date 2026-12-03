using CadMcp.Bridge.Lifecycle;
using CadMcp.Bridge.Execution;
#if GCAD_2023_LEGACY
using GrxCAD.Runtime;
#else
using Gssoft.Gscad.Runtime;
#endif

// 【关键】浩辰与 acad 同构：托管壳靠程序集级特性定位入口（IExtensionApplication 反射扫描）。
// 缺这一行 → 加载器认了注册表键却认为"无入口"，静默跳过（acad VM 2026-11-25 实测同款坑——acad SDP §7.1.6 壳①教训继承）。
#if GCAD_2023_LEGACY
[assembly: GrxCAD.Runtime.ExtensionApplication(typeof(GcadShell.App))]
#else
[assembly: Gssoft.Gscad.Runtime.ExtensionApplication(typeof(GcadShell.App))]
#endif

namespace GcadShell;

/// <summary>加载期探针——模块初始化/Initialize 全过程落盘（acad VM 实测诊断手段继承，零依赖，可随包发布）</summary>
internal static class BootDiag
{
    public static string Dir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "cad-mcp-diag");

    public static string LogPath => Path.Combine(Dir, "boot-gcad.log");

    public static void Log(string msg)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] pid={System.Diagnostics.Process.GetCurrentProcess().Id} {msg}\r\n");
        }
        catch { /* 探针自身绝不抛 */ }
    }

    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Init() =>
        Log($"① module loaded (assembly {typeof(BootDiag).Assembly.GetName().Name} v{typeof(BootDiag).Assembly.GetName().Version})");
}

/// <summary>SDP §7.1.6 壳① 浩辰版 — IExtensionApplication 入口（序 2 最小浩辰化）
/// 三壳共享本文件（csproj Link 复用——壳差异 &lt;5% 纪律），运行时身份由程序集名推导。</summary>
public class App : IExtensionApplication
{
    /// <summary>固定 token（单机单实例）——由壳程序集名推导（gcad23/gcad2425/gcad26），三壳零源码分叉</summary>
    public static string Token =>
        CadMcp.Bridge.Lifecycle.GcadApp.TokenFromAssembly(typeof(App).Assembly.GetName().Name);

    private readonly GcadApp _app = new();

    /// <summary>壳① — CAD 加载时六步真跑（两段式：先 Initialize 建真 Executor，再构造 cadCtx 注入 Dispatcher）
    /// 序 10 纪律：不挂 Idle（闸门 B：浩辰 Idle=命令间隙单次触发，语义错配）——Inline 占位 + 轮询兜底先行。</summary>
    public void Initialize()
    {
        BootDiag.Log($"② Initialize entered (assembly={typeof(App).Assembly.GetName().Name})");
        try
        {
            // M5-W1（家族隔离）：本壳家族标识——discovery 目录按 §7.1.2④ 隔离目录常量
            // SDP 定案目录 = %LOCALAPPDATA%\cad-mcp-gstarsoft\discovery\（非 token 级——per-pid/token 文件名已区分实例）
            Environment.SetEnvironmentVariable("CADMCP_FAMILY", "gstarsoft");
            BootDiag.Log($"③ family set -> {CadMcp.Bridge.Discovery.TransportDiscovery.DiscoveryDir}");

            CadMcp.Bridge.Execution.GcadTransactionFactory.MainThreadId = Environment.CurrentManagedThreadId;   // G1 诊断：主线程 ID
            CadMcp.Bridge.Execution.MainThreadExecutor.MainThreadIdOverride = Environment.CurrentManagedThreadId;   // 19c 重入防死锁：主线程注册
            CadOps.ProductYear = ProductYearFromAssembly(typeof(App).Assembly.GetName().Name);   // #48：回执版本字段真源（序 6 版本串注入数据源）
            _app.Initialize(Token, productYear: CadOps.ProductYear);
            BootDiag.Log($"④ six-step done: {string.Join(",", _app.Steps)}");

            // ⑨b 正式接线（序 19a）：⑫ CommandCompletionDriver 替换 Inline 占位——轮询兜底+加速器注册位
            SchedulerDriver = new CadMcp.Bridge.Execution.CommandCompletionDriver(_app.Executor, pollIntervalMs: 300);
            _app.Invoker.SetIdleReattach(() => { });   // 浩辰调度器无 Reattach 语义（P5 F=0）——空操作保留接口形状（调用方无感）
            // #1 COM 代理：主线程创建注册（Initialize 天然主线程——COM RCW 跨线程 marshal 前提）
            new CadOpProxy((cmd, p) => CadOps.Execute(cmd, p), _app.Invoker, new GcadTransactionFactory());   // Current = this（主线程创建）
            var ctx = new CadMcp.Bridge.Dispatch.CadOpContext       // Initialize 后取新 Executor 引用
            {
                Executor = _app.Executor,
                Invoker = _app.Invoker,
                TxFactory = new GcadTransactionFactory(),
                CadOp = (cmd, p) => CadOps.Execute(cmd, p),
            };
            ctx = new CadMcp.Bridge.Dispatch.CadOpContext   // #1 代理回调注入（重建 ctx——CadOpContext 非 record 无 with）
            {
                Executor = ctx.Executor,
                Invoker = ctx.Invoker,
                TxFactory = ctx.TxFactory,
                CadOp = ctx.CadOp,
                ProxyCommand = (cmd, pJson) => CadOpProxy.Current!.ExecuteCommand(cmd, pJson),
            };
            _app.AttachCadContext(ctx);                            // 六步后补挂 Dispatcher ctx
            BootDiag.Log($"⑤ Initialize OK (pid={System.Diagnostics.Process.GetCurrentProcess().Id}, discovery={CadMcp.Bridge.Discovery.TransportDiscovery.DiscoveryDir})");
        }
        catch (System.Exception ex)
        {
            BootDiag.Log($"⑤ FAILED {ex.GetType().FullName}: {ex.Message}\r\n{ex.StackTrace}");
            throw;   // 照旧抛给浩辰（命令行/对话框可见），探针只负责留证
        }
    }

    /// <summary>⑨b 驱动器静态引用（Terminate 逆序解挂用——Initialize 创建）</summary>
    public static CadMcp.Bridge.Execution.CommandCompletionDriver? SchedulerDriver { get; private set; }

    /// <summary>壳① — CAD 卸载时清理（⑨b：Terminate 逆序解挂——先驱动器停轮询/解加速器，再 app 停收单清发现）</summary>
    public void Terminate()
    {
        BootDiag.Log("⑥ Terminate called");
        SchedulerDriver?.Terminate();      // 逆序第一步：驱动器解挂（Timer 停+加速器清+队列清空+拒新）
        _app.Terminate(Token);             // 逆序第二步：停收单→自属清理
    }

    /// <summary>壳程序集名 → 产品年（gcad23=2023 / gcad2425=2024,2025 双版本 / gcad26=2026）——序 6 版本串注入真源</summary>
    public static string ProductYearFromAssembly(string assemblyName) => assemblyName switch
    {
        "gcad23" => "2023",
        "gcad2425" => "2024",      // 壳-2 服务 24/25 双版本——health 版本集见 SupportedVersions
        "gcad26" => "2026",
        _ => "2026",
    };

    /// <summary>壳-2 双版本支持集（§4.5-C：health 握手版本断言的期望值——三壳各自版本集）</summary>
    public static readonly string[] SupportedVersions = typeof(App).Assembly.GetName().Name switch
    {
        "gcad23" => new[] { "2023" },
        "gcad2425" => new[] { "2024", "2025" },
        "gcad26" => new[] { "2026" },
        _ => new[] { "2026" },
    };
}
