using CadMcp.Bridge.Lifecycle;
using CadMcp.Bridge.Execution;
#if GCAD_2023_LEGACY
using GssoftApp = GrxCAD.ApplicationServices.Application;
#else
using GssoftApp = Gssoft.Gscad.ApplicationServices.Application;
#endif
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
    internal static void Init()
    {
        // B-15（2026-12-06 P-05b 真机抓出）：绑定接管必须早于任何 JSON 类型触达。
        // ModuleInitializer 是壳代码能执行的最早时机（早于 App 静态构造、早于 Initialize）——
        // 放在这里才能在 ②b 自检、六步、命令分发全部路径上前置生效。
        ShellAssemblyResolver.Install();
        Log($"① module loaded (assembly {typeof(BootDiag).Assembly.GetName().Name} v{typeof(BootDiag).Assembly.GetName().Version})");
    }
}

/// <summary>
/// B-15 依赖绑定接管（2026-12-06 P-05b 真机定案）。真根因不是缺文件，是「强名称版本不匹配 + 无 bindingRedirect」：
///   目录里 System.Runtime.CompilerServices.Unsafe.dll 是 6.0.0.0，
///   而 System.Text.Json 8.0.5 的 PerTypeValues&lt;T&gt; 明确要求 Unsafe 4.0.4.1。
///   net48 的版本重定向靠 app.config 的 bindingRedirect——我们是被宿主 Assembly.LoadFrom 加载的插件 DLL，
///   进程的 config 属于浩辰，我们既改不了也不该改 → 绑定必然失败：
///     FileNotFoundException(Unsafe 4.0.4.1) → TypeInitializationException(PerTypeValues`1)
///     → TypeInitializationException(JsonSerializer)
///   2023：被 DepsProbe 的 try/catch 接住 → 「②c DEPS BROKEN」优雅跳过（CAD 活着）。
///   2024/2025：同一失败点，进程级消失（无托管异常记录）——推测浩辰 24/25 自己的 AssemblyResolve
///   处理器接到同一次请求后崩掉；我们的处理器排在链首且返回 null，等于把请求交给了它。
/// 修法：在 Resolve 链首直接接管——按「简单名」映射到壳目录同名 DLL，不校验版本。
///   程序集简单名相同即可由宿主替代，这正是 bindingRedirect 的手动等价物；忽略版本是刻意的
///   （目录里同名程序集只有一个，按版本匹配反而会拒掉唯一可用的候选）。
/// 安全性：只读壳自身目录、只按简单名找、防重入（LoadFrom 可能再触发 Resolve）、失败一律返回 null 回落默认绑定。
/// </summary>
internal static class ShellAssemblyResolver
{
    private static readonly object Gate = new object();
    private static readonly HashSet<string> Inflight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static string _shellDir = string.Empty;
    private static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        try
        {
            _shellDir = Path.GetDirectoryName(typeof(ShellAssemblyResolver).Assembly.Location) ?? string.Empty;
        }
        catch { _shellDir = string.Empty; }
        try { AppDomain.CurrentDomain.AssemblyResolve += OnResolve; }
        catch { /* 注册失败不阻断加载——退化为默认绑定行为 */ }
    }

    private static System.Reflection.Assembly OnResolve(object sender, ResolveEventArgs e)
    {
        if (_shellDir.Length == 0 || e is null || string.IsNullOrEmpty(e.Name)) return null;

        string simple;
        try { simple = new System.Reflection.AssemblyName(e.Name).Name; }
        catch { return null; }
        if (string.IsNullOrEmpty(simple)) return null;

        // 框架程序集不接管（mscorlib/System/System.Core 等由 CLR 自治，
        // 从壳目录找同名文件反而可能引入非框架副本）
        if (IsFrameworkName(simple)) return null;

        lock (Gate)
        {
            if (!Inflight.Add(simple)) return null;   // 防重入：LoadFrom 期间再次触发同一简单名的 Resolve
        }
        try
        {
            var cand = Path.Combine(_shellDir, simple + ".dll");
            if (!File.Exists(cand)) return null;

            var asm = System.Reflection.Assembly.LoadFrom(cand);
            BootDiag.Log($"⓪ r RESOLVED {e.Name} -> {asm.GetName().Version} ({asm.Location})");
            return asm;
        }
        catch (System.Exception ex)
        {
            BootDiag.Log($"⓪ r RESOLVE FAILED {e.Name}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
        finally
        {
            lock (Gate) { Inflight.Remove(simple); }
        }
    }

    /// <summary>框架自带的程序集名（前缀判定）——这些绝不从壳目录接管，否则等于给 CLR 塞一份山寨框架</summary>
    private static bool IsFrameworkName(string simple) =>
        simple is "mscorlib" or "System" or "System.Core" or "System.Xml" or "System.Data"
            or "System.Drawing" or "System.Windows.Forms" or "System.Runtime" or "System.Runtime.InteropServices"
        || simple.StartsWith("System.Windows", StringComparison.OrdinalIgnoreCase)
        || simple.StartsWith("System.Web", StringComparison.OrdinalIgnoreCase)
        || simple.StartsWith("System.Configuration", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// B-14 依赖自检（2026-12-06）。原缺陷：deploy 平铺目录里 net8 版 System.Text.Json（676,648 字节）
/// 覆盖 net48 版（644,888 字节）→ net48 壳（gcad23/gcad2425）类型初始化失败 →
/// 2023 报托管异常、24/25 直接进程崩溃（无托管异常记录，事件日志只有一个 0xc0000005）。
/// 部署层已按壳隔离，本探针为二次保险：崩点前置到 Initialize 早段，失败时留明确日志并干净退出，
/// 绝不把脏异常抛给浩辰（CAD 侧必须保持可用）。
/// 关键实现约束：全程反射，不在本类出现 System.Text.Json 的编译期类型引用——
/// 否则 JIT 在本方法入口即解析类型，连日志都来不及写。
/// </summary>
internal static class DepsProbe
{
    /// <summary>需要盯的程序集（STJ 8.x 的 net48 依赖族 + 框架核心）</summary>
    private static readonly string[] Watched =
    {
        "System.Text.Json", "System.Text.Encodings.Web", "System.Memory", "System.Buffers",
        "System.Numerics.Vectors", "System.Runtime.CompilerServices.Unsafe",
        "System.Threading.Tasks.Extensions", "System.ValueTuple", "Microsoft.Bcl.AsyncInterfaces",
        "mscorlib",
    };

    /// <summary>STJ 8.0.5 在 net46 上的完整依赖组（名 + 强名称全限定串——用于强绑定预检）</summary>
    private static readonly (string Short, string Full)[] Deps =
    {
        ("System.Memory",                        "System.Memory, Version=4.0.1.2, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51"),
        ("System.Buffers",                       "System.Buffers, Version=4.0.3.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51"),
        ("System.Numerics.Vectors",              "System.Numerics.Vectors, Version=4.1.4.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a"),
        ("System.Runtime.CompilerServices.Unsafe","System.Runtime.CompilerServices.Unsafe, Version=6.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a"),
        ("System.Threading.Tasks.Extensions",    "System.Threading.Tasks.Extensions, Version=4.2.0.1, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51"),
        ("System.ValueTuple",                    "System.ValueTuple, Version=4.0.3.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51"),
        ("System.Text.Encodings.Web",            "System.Text.Encodings.Web, Version=8.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51"),
        ("Microsoft.Bcl.AsyncInterfaces",        "Microsoft.Bcl.AsyncInterfaces, Version=8.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51"),
    };

    public static (bool Ok, string Detail) Run()
    {
        var shellDir = Path.GetDirectoryName(typeof(App).Assembly.Location) ?? "<unknown>";
        var head = $"clr={Environment.Version} is64={Environment.Is64BitProcess} shellDir={shellDir}";
        try
        {
            var t = Type.GetType("System.Text.Json.JsonSerializer, System.Text.Json", throwOnError: false);
            if (t is null) return (false, head + " json-assembly MISSING");

            var asm = t.Assembly;
            var loc = string.IsNullOrEmpty(asm.Location) ? "<framework>" : asm.Location;
            var sameDir = !string.IsNullOrEmpty(asm.Location)
                && string.Equals(Path.GetDirectoryName(asm.Location), shellDir, StringComparison.OrdinalIgnoreCase);

            // 2026-12-06 增补：把「进程里已经躺着哪些同名程序集」直接写进日志。
            var loaded = LoadedSnapshot();
            head += $" json={asm.GetName().Version} loc={loc} sameDir={sameDir} loaded[{loaded}]";

            // 2026-12-06 增补②：逐依赖强绑定预检——带完整版本名（含 PublicKeyToken）强绑定，
            // 哪个依赖绑不上会在这里点名，而不是被 STJ 包装成一句"类型初始值设定项引发异常"。
            head += $" bind[{BindCheck()}]";

            // 命中非泛型重载 Serialize(object, Type, JsonSerializerOptions) —— 触发类型初始化（原崩点）
            System.Reflection.MethodInfo? m = null;
            foreach (var cand in t.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (cand.Name != "Serialize") continue;
                var ps = cand.GetParameters();
                if (ps.Length == 3 && ps[0].ParameterType == typeof(object) && ps[1].ParameterType == typeof(Type))
                { m = cand; break; }
            }
            if (m is null) return (true, head + " smoke=skipped(no-overload)");

            // 2026-12-06 增补③：FirstChanceException 捕获——类型初始化失败时，CLR 会先抛一个真正原因
            // （FileLoadException / TypeLoadException），再被包成 TypeInitializationException。
            // 只在外层看永远看不到根因；此处临时挂 3 秒窗口内收集，finally 必摘（不污染宿主）。
            var first = new List<string>();
            EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> h = (_, e) =>
            {
                if (first.Count < 8)
                    first.Add(e.Exception.GetType().Name + ": " + Short(e.Exception.Message, 220));
            };
            AppDomain.CurrentDomain.FirstChanceException += h;
            try
            {
                var s = m.Invoke(null, new object?[] { 1, typeof(int), null });
                return (true, head + $" smoke=ok({s}) firstchance={first.Count}");
            }
            catch (System.Reflection.TargetInvocationException ex)
            {
                // 关键：展开 InnerException 全链（最多 5 层）——外层那句"类型初始值设定项引发异常"没有诊断价值
                return (false, head + " smoke=" + Chain(ex)
                    + " firstchance[" + (first.Count == 0 ? "none" : string.Join(" || ", first)) + "]");
            }
            finally
            {
                AppDomain.CurrentDomain.FirstChanceException -= h;
            }
        }
        catch (System.Exception ex)
        {
            return (false, head + " probe-crashed " + Chain(ex));
        }
    }

    /// <summary>逐依赖强绑定预检（点名失败项——ok@版本 / MISMATCH / FAIL 类型: 消息）</summary>
    /// 注意：Assembly.Load(全限定名) 在 .NET Framework 下会先查 AppDomain 已加载列表并按「简单名」命中，
    /// 于是「请求 4.0.4.1、目录只有 6.0.0.0」会返回 ok@6.0.0.0 的假阳性（2026-12-06 实测踩过：
    /// bind 全 ok 但 smoke 崩，把排查带偏到「宿主已加载旧版」）。
    /// 因此这里必须回校验版本：返回值版本 ≠ 请求版本 → 记 MISMATCH（真实绑定仍是失败）。
    private static string BindCheck()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var (shortName, full) in Deps)
        {
            if (sb.Length > 0) sb.Append(" | ");
            try
            {
                var a = System.Reflection.Assembly.Load(full);
                var got = a.GetName().Version;
                var req = new System.Reflection.AssemblyName(full).Version;
                if (req is not null && got is not null && req != got)
                    sb.Append(shortName).Append("=MISMATCH req=").Append(req).Append(" got=").Append(got);
                else
                    sb.Append(shortName).Append("=ok@").Append(got);
            }
            catch (System.Exception ex)
            {
                sb.Append(shortName).Append("=FAIL ").Append(ex.GetType().Name).Append(": ")
                  .Append(Short(ex.Message, 160));
            }
        }
        return sb.ToString();
    }

    private static string Short(string s, int max) => s.Length <= max ? s : s.Substring(0, max) + "…";

    /// <summary>进程内已加载的受关注程序集快照（名=版本@文件名）</summary>
    private static string LoadedSnapshot()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            var n = a.GetName();
            if (!Array.Exists(Watched, w => string.Equals(w, n.Name, StringComparison.OrdinalIgnoreCase))) continue;
            string loc;
            try { loc = string.IsNullOrEmpty(a.Location) ? "<none>" : Path.GetFileName(a.Location); }
            catch { loc = "<err>"; }
            if (sb.Length > 0) sb.Append(" | ");
            sb.Append(n.Name).Append('=').Append(n.Version).Append('@').Append(loc);
        }
        return sb.Length == 0 ? "empty" : sb.ToString();
    }

    /// <summary>异常链展开（含 InvalidOperationException 内层诊断）</summary>
    private static string Chain(System.Exception ex)
    {
        var sb = new System.Text.StringBuilder();
        System.Exception? e = ex;
        for (var depth = 0; e is not null && depth < 5; depth++)
        {
            if (sb.Length > 0) sb.Append(" <- ");
            sb.Append(e.GetType().Name).Append(": ").Append(e.Message);
            e = e.InnerException;
        }
        return sb.ToString();
    }
}

/// <summary>SDP §7.1.6 壳① 浩辰版 — IExtensionApplication 入口（序 2 最小浩辰化）
/// 三壳共享本文件（csproj Link 复用——壳差异 &lt;5% 纪律），运行时身份由程序集名推导。
///
/// 【探针完整性 · 2026-12-06】（用户要求：把所有需要观察的地方插桩，后期可整体移除）
/// 生命周期与探针点位：
///   ⓪ 静态构造（类型初始化失败前的最后落点）
///   ① ModuleInitializer（程序集已加载、模块已初始化）
///   ② Initialize 进入
///   ②b DepsProbe（依赖版本/已加载快照/逐依赖绑定预检/首险异常）
///   ②c 依赖破损 → 放弃安装（保 CAD 不崩）
///   ③ family set
///   ③b~③z 六步 step1..step6 逐步（原先只在全成功后输出 ④——崩在中途等于无日志）
///   ④ six-step done / ⑤ OK / ⑤ SKIPPED / ⑤ FAILED
///   ⑥ Terminate
/// 另有：⓪b AssemblyResolve 观察、⓪u UnhandledException 兜底、启动横幅（dll 全路径+文件版本）。
/// 移除方式：删本文件内 BootDiag 调用点 + DepsProbe 类 + static 构造块即可，不触碰业务逻辑。
/// </summary>
public class App : IExtensionApplication
{
    static App()
    {
        // ⓪ 静态构造探针：浩辰扫描 [ExtensionApplication] 特性 → new App() 之间若崩（字段/特性/类型初始化），
        // 这是唯一能留痕的点。放在静态构造里，必然早于 ② 执行。
        BootDiag.Log($"⓪ App static ctor (asm={typeof(App).Assembly.GetName().Name} ver={typeof(App).Assembly.GetName().Version})");
        BootDiag.Log($"⓪ a shell: loc={typeof(App).Assembly.Location} fileVer={FileVersionOf(typeof(App).Assembly)}");
        BootDiag.Log($"⓪ a host: clr={Environment.Version} is64={Environment.Is64BitProcess} dir={AppDomain.CurrentDomain.BaseDirectory}");

        // ⓪ b 程序集解析观察：任何依赖绑定走默认流程时被请求的程序集名会落盘。
        // 只观察不接管（返回 null = 交给 CLR 原有逻辑），零行为改变——但能直接看到"要什么版本"。
        try
        {
            AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
            {
                BootDiag.Log($"⓪ b AssemblyResolve REQUEST {e.Name}");
                return null;
            };
        }
        catch { }

        // ⓪ u 未处理异常兜底：托管异常导致进程退出前最后一条记录（native crash 不保证触发）
        try
        {
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                var ex = e.ExceptionObject as System.Exception;
                BootDiag.Log($"⓪ u UNHANDLED terminating={e.IsTerminating} {ex?.GetType().FullName}: {ex?.Message}\r\n{ex?.StackTrace}");
            };
        }
        catch { }
    }

    private static string FileVersionOf(System.Reflection.Assembly a)
    {
        try
        {
            var fv = System.Diagnostics.FileVersionInfo.GetVersionInfo(a.Location);
            return fv.FileVersion ?? "?";
        }
        catch { return "?"; }
    }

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
            // B-14 前置自检：依赖版本错配是「24/25 崩溃、23 托管异常、26 正常」的分界根因。
            // 放在 ③ 之前（③ 之后即崩区）——失败则本次不装桥，CAD 继续可用。
            // begin 标记先行：若崩在探针内部（强绑定/首险异常触发点），日志停在 begin 而不是整段缺失。
            BootDiag.Log("② b deps probe begin");
            var (depsOk, depsDetail) = DepsProbe.Run();
            BootDiag.Log($"② b deps: {depsDetail}");
            if (!depsOk)
            {
                BootDiag.Log("② c DEPS BROKEN — 跳过桥安装（CAD 保持可用）。修法：删除 "
                    + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "cad-mcp-gstarsoft", "deploy")
                    + " 整个目录后重启宿主，让 server 按壳隔离重建（B-14）");
                _instanceSkipped = true;
                return;
            }

            // M5-W1（家族隔离）：本壳家族标识——discovery 目录按 §7.1.2④ 隔离目录常量
            // SDP 定案目录 = %LOCALAPPDATA%\cad-mcp-gstarsoft\discovery\（非 token 级——per-pid/token 文件名已区分实例）
            Environment.SetEnvironmentVariable("CADMCP_FAMILY", "gstarsoft");
            BootDiag.Log($"③ family set -> {CadMcp.Bridge.Discovery.TransportDiscovery.DiscoveryDir}");

            CadMcp.Bridge.Execution.GcadTransactionFactory.MainThreadId = Environment.CurrentManagedThreadId;   // G1 诊断：主线程 ID
            CadMcp.Bridge.Execution.MainThreadExecutor.MainThreadIdOverride = Environment.CurrentManagedThreadId;   // 19c 重入防死锁：主线程注册
            BootDiag.Log("③ y thread ids registered");
            // B-18 修（2026-12-06 真机用户抓出）：gcad2425 单壳服务 24/25 双版本，原实现按壳名硬编码返回
            // "2024" → 浩辰 2025 的 health / get_doc_info / discovery 三渠道全报 2024。
            // 改为运行期取真值（FileVersion 主版本 → exe 目录名 → 壳名兜底），来源随回执上报便于现场核对。
            var (probeExe, probeMajor) = ProductYearProbe.ProbeCurrentProcess();
            var (resolvedYear, resolvedSource) = ProductYearProbe.Resolve(
                typeof(App).Assembly.GetName().Name, probeExe, probeMajor);
            CadOps.ProductYear = resolvedYear;
            CadOps.VersionSource = resolvedSource;
            BootDiag.Log($"③ y productYear set -> {CadOps.ProductYear} (source={CadOps.VersionSource}, fileMajor={probeMajor}, exe={probeExe})");
            // 六步逐段落盘（trace 回调）：崩在 step1..step6 任一步时，日志停在最后一个 "③ s stepN" 而不是只剩 "③"
            BootDiag.Log("③ z six-step begin");
            _app.Initialize(Token, productYear: CadOps.ProductYear, trace: m => BootDiag.Log("③ s " + m));
            BootDiag.Log("③ z six-step end");
            BootDiag.Log($"④ six-step done: {string.Join(",", _app.Steps)}");

            // ⑨b 正式接线（序 19a）：⑫ CommandCompletionDriver 替换 Inline 占位——轮询兜底+加速器注册位
            SchedulerDriver = new CadMcp.Bridge.Execution.CommandCompletionDriver(_app.Executor, pollIntervalMs: 300);
            BootDiag.Log("③ y scheduler driver created");
            _app.Invoker.SetIdleReattach(() => { });   // 浩辰调度器无 Reattach 语义（P5 F=0）——空操作保留接口形状（调用方无感）
            // E-02 修（2026-12-04）：锁内复验真值注入——替换 M1.5 骨架期恒真桩（() => true）。
            // 语义：请求绑定文档非空时必须与当前活动图一致（OrdinalIgnoreCase——Windows 路径不区分大小写）；
            // 空期望放行（null 判定归薄桥 preflight Revalidate 职责域）。
            // 主线程执行保证（Invoke 链全在主线程——直通 ExecuteOnMainThread + COM 代理 marshal），MdiActiveDocument 可达（G1 约束满足）。
            // 防写错图闭环：server SessionBinding 只在 health 刷新 → 用户 GUI 手动切图后写命令带旧绑定 → 此守卫拒（TARGET_CHANGED）。
            _app.Invoker.SetRevalidate(expectedDoc =>
            {
                if (string.IsNullOrEmpty(expectedDoc)) return true;   // 未携带绑定——锁内不复验（preflight 域判定）
                var doc = GssoftApp.DocumentManager?.MdiActiveDocument;
                var cur = doc?.Name;
                if (string.IsNullOrEmpty(cur)) return false;         // 无活动文档（启动期/切换瞬间）——一律拒写
                return string.Equals(cur, expectedDoc, StringComparison.OrdinalIgnoreCase);
            });
            // #1 COM 代理：主线程创建注册（Initialize 天然主线程——COM RCW 跨线程 marshal 前提）
            BootDiag.Log("③ y creating CadOpProxy");
            new CadOpProxy((cmd, p) => CadOps.Execute(cmd, p), _app.Invoker, new GcadTransactionFactory());   // Current = this（主线程创建）
            BootDiag.Log("③ y CadOpProxy created");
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
            BootDiag.Log("③ y attaching CadOpContext");
            _app.AttachCadContext(ctx);                            // 六步后补挂 Dispatcher ctx
            BootDiag.Log($"⑤ Initialize OK (pid={System.Diagnostics.Process.GetCurrentProcess().Id}, discovery={CadMcp.Bridge.Discovery.TransportDiscovery.DiscoveryDir})");
        }
        catch (CadMcp.Bridge.Transport.PipeAlreadyInUseException ex)
        {
            // E-03 方案 A（2026-12-04 用户拍板）：同版本第二实例 = 明确告知不支持，干净退出加载。
            // 语义：一个版本 = 一个服务实例；第二实例不注册（无管道、无 discovery 文件、server 永远只见单实例）。
            // 不重抛——脏异常冒到浩辰命令行且无用户提示是原缺陷（⑤ FAILED IOException）。
            BootDiag.Log($"⑤ SKIPPED single-instance guard: {ex.Message} (pipe={ex.PipeName}) — 本实例不提供 cad-mcp 服务（首实例已在运行）");
            _instanceSkipped = true;
            return;   // Initialize 正常返回——浩辰侧零异常零提示；本实例所有 cad-mcp 功能缺席
        }
        catch (System.Exception ex)
        {
            BootDiag.Log($"⑤ FAILED {ex.GetType().FullName}: {ex.Message}\r\n{ex.StackTrace}");
            throw;   // 照旧抛给浩辰（命令行/对话框可见），探针只负责留证
        }
    }

    /// <summary>E-03 方案 A：本实例是否因单实例守卫被跳过（诊断/测试断言位）</summary>
    public static bool InstanceSkipped => _instanceSkipped;
    private static bool _instanceSkipped;

    /// <summary>⑨b 驱动器静态引用（Terminate 逆序解挂用——Initialize 创建）</summary>
    public static CadMcp.Bridge.Execution.CommandCompletionDriver? SchedulerDriver { get; private set; }

    /// <summary>壳① — CAD 卸载时清理（⑨b：Terminate 逆序解挂——先驱动器停轮询/解加速器，再 app 停收单清发现）</summary>
    public void Terminate()
    {
        BootDiag.Log("⑥ Terminate called");
        if (_instanceSkipped) return;   // E-03 方案 A：被守卫跳过的实例无资源需清理（Initialize 未达建管即返回）
        SchedulerDriver?.Terminate();      // 逆序第一步：驱动器解挂（Timer 停+加速器清+队列清空+拒新）
        BootDiag.Log("⑥ b driver terminated");
        _app.Terminate(Token);             // 逆序第二步：停收单→自属清理
        BootDiag.Log("⑥ c app terminated");
    }

    /// <summary>壳程序集名 → 产品年（gcad23=2023 / gcad2425=2024,2025 双版本 / gcad26=2026）
    /// B-18：仅作兜底——真值由 ProductYearProbe 运行期探测（FileVersion/exe 路径），此处与 Probe 同源不另立口径。</summary>
    public static string ProductYearFromAssembly(string assemblyName) => ProductYearProbe.FromAssemblyName(assemblyName);

    /// <summary>壳-2 双版本支持集（§4.5-C：health 握手版本断言的期望值——三壳各自版本集）</summary>
    public static readonly string[] SupportedVersions = typeof(App).Assembly.GetName().Name switch
    {
        "gcad23" => new[] { "2023" },
        "gcad2425" => new[] { "2024", "2025" },
        "gcad26" => new[] { "2026" },
        _ => new[] { "2026" },
    };
}
