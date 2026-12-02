using System.Xml.Linq;
using Microsoft.Win32;

#pragma warning disable CA1416

namespace CadMcp.Server.Bootstrap;

/// <summary>M5-#21 C+B 复合——薄桥 bundle 自检/安装/升级/降级（server 入口同步执行）</summary>
public static class BridgeBootstrap
{
    /// <summary>最近一次自检结果（TARGET_NOT_FOUND recovery 文案与 health note 引用）</summary>
    public static BootstrapResult? LastResult { get; private set; }

    public sealed record BootstrapResult(
        string Action,          // Skip | Installed | Upgraded | Degraded
        string? SourceVersion,
        string? TargetVersion,
        string? DegradedReason,
        string? ManualGuide)
    {
        public string Summary => Action switch
        {
            "Skip" => "连接器组件自检跳过（server 目录无内嵌 bundle——开发模式）",
            "Installed" => $"连接器组件全新安装成功（v{SourceVersion}）——请重启 AutoCAD 初始化建立连接",
            "Upgraded" => $"连接器组件升级成功（v{TargetVersion} → v{SourceVersion}）——请重启 AutoCAD 初始化建立连接",
            "Degraded" => $"连接器组件自动安装失败：{DegradedReason}。手动补救：{ManualGuide}",
            _ => Action
        };
    }

    /// <summary>目标位置（AutoCAD ApplicationPlugins 约定目录）</summary>
    public static string TargetDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Autodesk", "ApplicationPlugins", "cad-mcp-autocad.bundle");

    /// <summary>
    /// 薄桥版本（**代码内唯一真源**）。
    /// M5-#21d：不再从源 PackageContents.xml 读版本——企业 DLP/加密软件会在文件落盘瞬间把 .xml 加密成密文
    /// （实测 1734B、可打印率 35%、连 git blob 都是密文），一旦读到密文就 version=null，
    /// 既判不出"要不要升级"，复制出去的也是废文件（AutoCAD 解析不了 → 静默不加载）。
    /// </summary>
    public const string BridgeVersion = "1.0.0";

    /// <summary>
    /// PackageContents.xml 模板（代码内生成，不读磁盘）。
    /// 说明：Platform 用 "AutoCAD*" 兼容 Mechanical/Electrical 等变体；SeriesMin/Max 覆盖 2025–2027。
    /// </summary>
    private static string PackageContentsXml => $$"""
<?xml version="1.0" encoding="utf-8"?>
<ApplicationPackage SchemaVersion="1.0"
    AppVersion="{{BridgeVersion}}" Name="CAD-MCP" Description="AutoCAD via MCP"
    ProductCode="{C436E145-D603-48FB-AC59-E1CE7CD8FA83}" AppNameSpace="urn:autodesk:Autodesk.AutoCAD.ApplicationModules.AddIn">
  <CompanyDetails Name="CAD-MCP Project" Email="woody0123@126.com"/>
  <Components Description="AutoCAD 2025/2026/2027">
    <RuntimeRequirements OS="Win64" Platform="AutoCAD*" SeriesMin="R25.0" SeriesMax="R26.0"/>
    <ComponentEntry AppName="CadMcpAcad25" ModuleName="./Contents/acad25.dll" AppType="NET" LoadOnCommandInvocation="True" LoadOnAutoCADStartup="True" LoadOnRequest="True"/>
    <ComponentEntry AppName="CadMcpAcad26" ModuleName="./Contents/acad26.dll" AppType="NET" LoadOnCommandInvocation="True" LoadOnAutoCADStartup="True" LoadOnRequest="True"/>
    <ComponentEntry AppName="CadMcpAcad27" ModuleName="./Contents/acad27.dll" AppType="NET" LoadOnCommandInvocation="True" LoadOnAutoCADStartup="True" LoadOnRequest="True"/>
  </Components>
</ApplicationPackage>
""";

    /// <summary>
    /// M5-#21e — 写 AutoCAD 原生「应用程序自动加载」注册表（Applications\&lt;name&gt; + LOADCTRLS=2 + MANAGED=1）。
    ///
    /// 为什么需要这一层（2026-11-25 VM 实测结论）：
    /// bundle 的 autoload 在 AutoCAD 2025 上不可靠——PackageContents.xml 合法、程序集入口特性齐全、
    /// 压成单文件无依赖，autoloader 仍然只登记 Loaded 键而不加载模块（静默，无任何报错）。
    /// 而 Applications 注册表走的是 Assembly.LoadFrom，与手动 NETLOAD 完全同一条路径，稳定生效。
    /// 因此两条腿走路：bundle 负责分发元数据，注册表负责真正把它拉起来。
    /// </summary>
    public static string LastAutoLoadStatus { get; private set; } = "not-run";

    public static bool EnsureAutoLoadRegistered()
    {
        try
        {
            // #48 多版本：注册表系列 → 壳 dll 映射（VM 实测 2026-11-26——R{N} 不可直推：
            // R25.0=2025(acmgd 25.0.0.0) / R25.1=2026(25.1.0.0) / R26.0=2027(26.0.0.0)，R27.0 不存在）
            var seriesMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["R25.0"] = "25",
                ["R25.1"] = "26",
                ["R26.0"] = "27",
            };
            var contentsDir = Path.Combine(TargetDir, "Contents");
            var skipped = new List<string>();

            using var acad = Registry.CurrentUser.OpenSubKey(@"Software\Autodesk\AutoCAD", writable: false);
            if (acad is null) { LastAutoLoadStatus = "no AutoCAD key"; return false; }

            var count = 0;
            var errors = new List<string>();
            foreach (var verName in acad.GetSubKeyNames().Where(n => n.StartsWith("R", StringComparison.OrdinalIgnoreCase)))
            {
                if (!seriesMap.TryGetValue(verName, out var shell)) { skipped.Add($"{verName}:no-shell-mapping"); continue; }
                var dll = Path.Combine(contentsDir, $"acad{shell}.dll");
                if (!File.Exists(dll)) { skipped.Add($"{verName}:acad{shell}.dll missing"); continue; }

                using var ver = acad.OpenSubKey(verName);
                if (ver is null) continue;
                foreach (var prodName in ver.GetSubKeyNames().Where(n => n.StartsWith("ACAD-", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        using var prod = ver.OpenSubKey(prodName, writable: true);
                        using var apps = prod?.CreateSubKey("Applications");
                        using var key = apps?.CreateSubKey($"CadMcpBridge.Acad{shell}");
                        if (key is null) continue;

                        key.SetValue("LOADER", dll, RegistryValueKind.String);
                        key.SetValue("DESCRIPTION", $"CAD-MCP Bridge (AutoCAD {GetProductYear(shell)})");
                        key.SetValue("LOADCTRLS", 2, RegistryValueKind.DWord);   // 2 = AutoCAD 启动时加载
                        key.SetValue("MANAGED", 1, RegistryValueKind.DWord);     // 1 = .NET 程序集
                        count++;
                    }
                    catch (Exception ex) { errors.Add($"{verName}/{prodName}: {ex.Message}"); }
                }
            }

            LastAutoLoadStatus = count > 0
                ? $"registered {count} product(s)" + (skipped.Count > 0 ? $" (skipped: {string.Join(", ", skipped)})" : "")
                : "no ACAD-* product key found" + (skipped.Count > 0 ? $" (skipped: {string.Join(", ", skipped)})" : "");
            if (count == 0 && errors.Count > 0) LastAutoLoadStatus = string.Join(" | ", errors.Take(2));
            return count > 0;
        }
        catch (Exception ex)
        {
            LastAutoLoadStatus = ex.Message;
            return false;
        }
    }

    /// <summary>#50：壳号 → 产品年（25→2025 / 26→2026 / 27→2027）</summary>
    private static string GetProductYear(string shell) =>
        int.TryParse(shell, out var n) ? (2000 + n).ToString() : "unknown";

    /// <summary>
    /// #50 — TARGET_NOT_FOUND 的 recovery 文案四态判定（纯函数——BridgeAIFunction catch 消费，可单测）。
    /// 关键洞察：TrustResult.Deferred 本身就是「server 启动（注册连接器）时 AutoCAD 正在运行」的持久化事实，
    /// 无需进程二次检测。Skip（组件已装）+ trust 异常 = 直接重启会被 SECURELOAD 静默拦截——必须给三步全序。
    /// </summary>
    public static string BuildTargetNotFoundRecovery(BootstrapResult? lr, BridgeTrust.TrustResult? tr)
    {
        // ① 刚装完/刚升级（首次注册 CAD 在跑）——Summary 自带重启指引
        if (lr is { } l && l.Action is "Installed" or "Upgraded")
            return l.Summary;

        // ② 稳态（Skip）+ 信任未就绪（Deferred=CAD 当时在跑 / NoProfile / Failed）——三步全序，防 SECURELOAD 拦截
        if (tr is { } t && !t.IsOk)
            return "AutoCAD 正在运行但连接器组件未加载，且受信任位置尚未写入（注册连接器时 AutoCAD 已在运行，写入被推迟）——直接重启会被 AutoCAD 安全机制静默拦截。正确顺序：①关闭 AutoCAD ②重新触发本连接器（自动补齐受信任位置）③再启动 AutoCAD";

        // ③ 稳态 + 信任已就绪——组件早装好，CAD 实例启动早于加载，直接重启即可
        return $"连接器组件已就绪（v{BridgeVersion}）——当前 AutoCAD 实例未加载组件，请重启 AutoCAD 初始化建立连接";
    }

    /// <summary>入口：server 启动首行调用（同步——本地复制 <100ms，启动期单线程窗口零并发问题）</summary>
    public static BootstrapResult EnsureBridgeInstalled()
    {
        // ① 定位源 bundle（server.exe 同目录 bundle/ 子目录——发布包结构）
        var serverDir = AppContext.BaseDirectory;
        var sourceDir = Path.Combine(serverDir, "bundle");
        if (!Directory.Exists(sourceDir))
        {
            LastResult = new BootstrapResult("Skip", null, null, null, null);
            return LastResult;
        }

        var sourceVersion = BridgeVersion;   // 代码常量（不读磁盘，防 DLP 密文）

        // ② 读目标版本
        var targetPc = Path.Combine(TargetDir, "PackageContents.xml");
        string? targetVersion = File.Exists(targetPc) ? ReadAppVersion(targetPc) : null;

        // ③ 判定
        var needInstall = targetVersion is null;
        var needUpgrade = targetVersion is not null && targetVersion != sourceVersion;

        if (!needInstall && !needUpgrade)
        {
            // 版本已是最新，但仍做一次幂等清理：历史升级（如 0.1.1 三程序集 → 0.1.2 单文件）留下的
            // 陈旧文件需要被自愈掉，否则会一直躺在目标目录里。
            PruneStaleFiles(sourceDir, TargetDir);
            LastResult = new BootstrapResult("Skip", sourceVersion, targetVersion, null, null);
            return LastResult;
        }

        var action = needInstall ? "Installed" : "Upgraded";
        try
        {
            Directory.CreateDirectory(TargetDir);
            CopyDirectory(sourceDir, TargetDir, overwrite: true);
            PruneStaleFiles(sourceDir, TargetDir);  // 升级后清掉源目录已不存在的旧文件
            WritePackageContents(TargetDir);   // 关键：覆盖掉可能被 DLP 加密的 XML，保证 AutoCAD 能解析
            LastResult = new BootstrapResult(action, sourceVersion, targetVersion, null, null);
            return LastResult;
        }
        catch (Exception ex)
        {
            // ④ 降级 B
            var guide = "①关闭 AutoCAD 后重启本连接器（自动重试安装）；②或手动复制 bundle 目录到 %APPDATA%\\Autodesk\\ApplicationPlugins\\ 后重启 AutoCAD";
            LastResult = new BootstrapResult("Degraded", sourceVersion, targetVersion, ex.Message, guide);            return LastResult;
        }
    }

    /// <summary>
    /// 用代码内置模板重写两处 PackageContents.xml。
    /// 目的：源文件可能已被企业加密软件改成密文，复制出去 AutoCAD 解析不了（静默不加载）；
    /// 这里不信任磁盘内容，直接用干净文本覆盖，保证目标端一定是合法 UTF-8（无 BOM）XML。
    /// </summary>
    private static void WritePackageContents(string targetDir)
    {
        var utf8 = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var xml = PackageContentsXml;
        File.WriteAllText(Path.Combine(targetDir, "PackageContents.xml"), xml, utf8);
        var contents = Path.Combine(targetDir, "Contents");
        if (Directory.Exists(contents))
            File.WriteAllText(Path.Combine(contents, "PackageContents.xml"), xml, utf8);
    }

    private static string? ReadAppVersion(string pcPath)
    {
        try
        {
            if (!File.Exists(pcPath)) return null;
            var doc = XDocument.Load(pcPath);
            return doc.Root?.Attribute("AppVersion")?.Value;
        }
        catch { return null; }
    }

    private static void CopyDirectory(string src, string dst, bool overwrite)
    {
        Directory.CreateDirectory(dst);
        foreach (var file in Directory.GetFiles(src))
            File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite);
        foreach (var dir in Directory.GetDirectories(src))
            CopyDirectory(dir, Path.Combine(dst, Path.GetFileName(dir)), overwrite);
    }

    /// <summary>
    /// 按源目录白名单清理目标目录里的陈旧文件（幂等，每次 server 启动都可执行）。
    ///
    /// 背景：CopyDirectory 只覆盖不删除。0.1.1（acad25 + CadMcp.Bridge + CadMcp.Shared 三个 dll）
    /// 升级到 0.1.2（三者合并为单个 acad25.dll）后，目标端会残留 CadMcp.Bridge.dll /
    /// CadMcp.Shared.dll 及其 pdb，越升级越多。
    ///
    /// 安全约束：
    /// ① 目标路径必须包含 "ApplicationPlugins" 才动手（防路径异常误删）；
    /// ② 只删目标目录内部、且相对路径不在源白名单里的文件；
    /// ③ 删除失败一律忽略——AutoCAD 运行时 dll 被锁属正常，下次启动会再清。
    /// </summary>
    private static void PruneStaleFiles(string sourceDir, string targetDir)
    {
        try
        {
            if (targetDir.IndexOf("ApplicationPlugins", StringComparison.OrdinalIgnoreCase) < 0) return;
            if (!Directory.Exists(sourceDir) || !Directory.Exists(targetDir)) return;

            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
                keep.Add(Path.GetRelativePath(sourceDir, f));

            foreach (var f in Directory.GetFiles(targetDir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(targetDir, f);
                if (keep.Contains(rel)) continue;
                // AutoCAD autoloader 自己的缓存文件以 # 开头（如 #AssemblyMappings），不碰
                if (Path.GetFileName(f).StartsWith("#", StringComparison.Ordinal)) continue;
                try { File.Delete(f); } catch { /* 被 CAD 占用——下次再清 */ }
            }

            // 自底向上删空目录（Contents 等仍有用，非空所以不会命中）
            try
            {
                foreach (var d in Directory.GetDirectories(targetDir, "*", SearchOption.AllDirectories)
                             .OrderByDescending(p => p.Length))
                {
                    if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
                }
            }
            catch { /* 目录删除失败不影响主流程 */ }
        }
        catch { /* 清理是尽力而为，任何异常都不能阻断安装 */ }
    }
}
