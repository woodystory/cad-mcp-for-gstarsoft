using CadMcp.Server.Bootstrap;

namespace CadMcp.Server.Bootstrap;

/// <summary>
/// 浩辰（GStarCAD）薄桥自动安装 · §9.1.0 P-01 通用场景（2026-12-03 拍板）。
/// 用户只做"解压 zip + 宿主注册 MCP"——server 首启自动：检测浩辰版本腿 → 部署壳 DLL → 写注册表键。
/// 与 acad BridgeBootstrap 隔离（双产品并存互不触碰——§4.4 家族隔离原则）。
/// </summary>
public static class GstarsoftBridgeBootstrap
{
    /// <summary>部署根（家族隔离目录——与 install-gstarsoft.ps1 同一目标，安装器可视为本类的手动版）</summary>
    public static string DeployRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "cad-mcp-gstarsoft", "deploy");

    public static string LastStatus { get; private set; } = "not-run";

    /// <summary>版本腿→壳映射：R23→gcad23 / R24,R25→gcad2425 / R26→gcad26</summary>
    private static readonly Dictionary<string, string> LegToShell = new()
    {
        ["R23"] = "gcad23",
        ["R24"] = "gcad2425",
        ["R25"] = "gcad2425",
        ["R26"] = "gcad26",
    };

    /// <summary>检测本机已安装的浩辰版本腿（读 HKCU\Software\Gstarsoft\GstarCAD 子键）</summary>
    public static List<string> DetectLegs()
    {
        var legs = new List<string>();
        var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Gstarsoft\GstarCAD");
        if (root is null) return legs;
        foreach (var name in root.GetSubKeyNames())
        {
            var norm = name.ToUpperInvariant();
            if (LegToShell.ContainsKey(norm)) legs.Add(norm);
        }
        return legs;
    }

    /// <summary>
    /// server 首启自动安装：定位壳源 → 部署 → 写键。
    /// 三态：Installed（写了键+部署 DLL）/ Upgraded（键在但 DLL 版本更新）/ Skipped（无浩辰或无源）。
    /// 浩辰运行中锁 DLL：键写入仍执行（键无锁），DLL 复制失败记 Deferred。
    /// </summary>
    public static string EnsureInstalled()
    {
        // ① 版本腿检测（无浩辰→Skip—— acad 机器上装 gcad server 也走这里，降级正确）
        var legs = DetectLegs();
        if (legs.Count == 0)
        {
            LastStatus = "Skipped: no GStarCAD detected";
            return LastStatus;
        }

        // ② 壳源定位（三布局：①exe 同目录 shells/ 子夹（pack v2/测试）②zip server/ 与 shells/ 同级（pack v1——'..' 上跳）③开发布局仓库根 fallback）
        var serverDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var shellRoots = new List<string>
        {
            Path.Combine(serverDir, "shells"),                          // 布局①：exe 旁
            Path.GetFullPath(Path.Combine(serverDir, "..", "shells")),  // 布局②：zip 根/server 的同级
        };
        // 布局③：开发布局——从 exe 位置向上最多 6 级找 shells/gcad26/bin 结构（仓库根）
        var probe = new DirectoryInfo(serverDir);
        for (var i = 0; i < 6 && probe is not null; i++)
        {
            probe = probe.Parent;
            if (probe is null) break;
            var candidate = Path.Combine(probe.FullName, "shells");
            if (Directory.Exists(Path.Combine(candidate, "gcad26", "bin")))
            {
                shellRoots.Add(candidate);
                break;
            }
        }
        var needShells = legs.Select(l => LegToShell[l]).Distinct().ToList();
        var missingSources = new List<string>();

        var deferred = new List<string>();

        foreach (var shell in needShells)
        {
            var src = FindShellSource(shellRoots, shell);
            if (src is null) { missingSources.Add(shell); continue; }

            var dst = Path.Combine(DeployRoot, $"{shell}.dll");
            Directory.CreateDirectory(DeployRoot);
            try
            {
                File.Copy(src, dst, overwrite: true);
            }
            catch (IOException)
            {
                // 浩辰运行中锁目标 DLL——Deferred（键写入继续做，下次 server 首启补齐）
                // §9.1.2 状态覆盖修（2026-12-04）：Deferred 必须记录并在终态判定中保留——
                // 原实现 Deferred 被随后无条件赋值的 Installed 覆盖，探针谎报 Installed，
                // 旧壳留在 deploy 无人知晓（B-07 复演静默创建空文本即此根因）。
                deferred.Add(shell);
            }
        }

        // ③ 每条版本腿写键（LOADER 指向 deploy 目录对应壳 DLL）
        var written = new List<string>();
        foreach (var leg in legs)
        {
            var shell = LegToShell[leg];
            var loader = Path.Combine(DeployRoot, $"{shell}.dll");
            if (!File.Exists(loader)) continue;   // 部署失败的腿不写键（避免指空）

            var keyPath = $@"Software\Gstarsoft\GstarCAD\{leg}\zh-CN\Applications\cad-mcp-gstarsoft";
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(keyPath);
            if (key is null) continue;
            key.SetValue("LOADER", loader, Microsoft.Win32.RegistryValueKind.String);
            key.SetValue("MANAGED", 1, Microsoft.Win32.RegistryValueKind.DWord);
            key.SetValue("DESCRIPTION", $"cad-mcp-for-gstarsoft AI bridge ({shell.Substring(4)})",
                Microsoft.Win32.RegistryValueKind.String);
            written.Add(leg);
        }

        if (missingSources.Count > 0 && written.Count == 0)
        {
            LastStatus = $"Skipped: shell sources missing ({string.Join(',', missingSources)}) roots=[{string.Join(';', shellRoots)}]";
        }
        else if (deferred.Count > 0)
        {
            // Deferred 是部分失败态：键可能写了但 DLL 未更新（旧版在位）——必须压过 Installed
            LastStatus = $"Deferred: {string.Join(',', deferred)} locked by running GStarCAD (deploy DLL NOT updated, restart GStarCAD then re-spawn server)";
        }
        else
        {
            LastStatus = $"Installed: legs[{string.Join(',', written)}] deploy={DeployRoot}";
        }
        try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "gcad-bootstrap-status.txt"), LastStatus); } catch { }
        return LastStatus;
    }

    /// <summary>壳源定位：多布局根逐一尝试——根/&lt;shell&gt;.dll 打平 或 根/&lt;shell&gt;/bin/** 递归</summary>
    private static string? FindShellSource(List<string> roots, string shell)
    {
        foreach (var root in roots)
        {
            var flat = Path.Combine(root, $"{shell}.dll");
            if (File.Exists(flat)) return flat;

            var binDir = Path.Combine(root, shell, "bin", "Release");
            if (Directory.Exists(binDir))
            {
                var found = Directory.EnumerateFiles(binDir, $"{shell}.dll", SearchOption.AllDirectories).FirstOrDefault();
                if (found is not null) return found;
            }
        }
        return null;
    }

    /// <summary>
    /// 浩辰信任机制：no-op（seq23 定案——浩辰无 SECURELOAD 等价物，Applications 键 + MANAGED=1 即信任凭据，写键即信任）。
    /// 保留方法占位以保持与 acad 链调用对称（Program 主链结构一致）。
    /// </summary>
    public static void EnsureTrustedGcad()
    {
        // no-op by design — 见 seq23-record.md
    }
}
