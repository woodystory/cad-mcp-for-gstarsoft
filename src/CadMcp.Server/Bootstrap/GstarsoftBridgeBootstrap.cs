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

    /// <summary>
    /// 壳专属部署目录 <c>deploy\&lt;shell&gt;\</c>（B-14，2026-12-06）。
    /// 三壳依赖同名不同版本：net48 壳的 System.Text.Json 8.0.5 = 644,888 字节，
    /// net8 壳（gcad26）输出 = 676,648 字节。曾平铺同一目录 → 后部署覆盖先部署 →
    /// net48 壳加载 net8 版 → JsonSerializer 类型初始化失败 → 浩辰 24/25 启动即崩溃（23 报托管异常、26 正常）。
    /// 隔离后每壳各自成目录，LOADER 指向本目录，依赖探测范围天然不越界。
    /// </summary>
    public static string ShellDeployDir(string shell) => Path.Combine(DeployRoot, shell);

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
        // 布局③：向上最多 6 级找含 shells/ 的根——两种特征任一命中：
        //   开发布局 shells/gcad26/bin/（仓库根）、v2 包布局 shells/gcad26/gcad26.dll（解压根）
        var probe = new DirectoryInfo(serverDir);
        for (var i = 0; i < 6 && probe is not null; i++)
        {
            probe = probe.Parent;
            if (probe is null) break;
            var candidate = Path.Combine(probe.FullName, "shells");
            if (Directory.Exists(Path.Combine(candidate, "gcad26", "bin"))
                || File.Exists(Path.Combine(candidate, "gcad26", "gcad26.dll")))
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
            var srcDir = FindShellSourceDir(shellRoots, shell);
            if (srcDir is null) { missingSources.Add(shell); continue; }

            // B-13（2026-12-05 P-05b 真机抓出）：net48 壳（gcad23/gcad2425）不内置 System.Text.Json——
            // 它依赖 9 个 NuGet DLL（System.Text.Json/Encodings.Web/Memory/Buffers/Numerics.Vectors/
            // Runtime.CompilerServices.Unsafe/Threading.Tasks.Extensions/ValueTuple/Bcl.AsyncInterfaces）。
            // 原实现只拷 {shell}.dll 一个文件 → CAD 侧 Assembly.LoadFrom 抛 FileNotFoundException
            // → 浩辰 autoload 静默吞掉 → 桥不进进程、discovery 无文件、MCP 报 TARGET_NOT_FOUND。
            // 修法：壳 + 同目录全部依赖 DLL 一起部署（依赖探测目录 = assembly 所在目录）。
            // B-14（2026-12-06）：目标改为壳专属子目录——三壳依赖同名不同版本，不得共处一室。
            var failed = DeployShellAndDeps(shell, srcDir, ShellDeployDir(shell));
            if (failed.Count > 0 && !deferred.Contains(shell)) deferred.Add(shell);
        }

        // B-14 迁移清理：旧版把三壳平铺在 deploy\ 根下（污染源本体）。
        // 键已改指子目录后这些文件不再被加载，但留在盘上一会误导诊断
        // （2026-12-06 用户即被此目录坑到：改名 deploy 才恢复 24/25 启动），二会浪费几十 MB。
        // 安全前提：只清理「本次确实迁到子目录成功」的壳；只要有一个壳 Deferred/missing，依赖 DLL 一律不动
        // （老键可能仍指旧文件，提前删会造成 LOADER 指空）。
        var migrated = needShells.Where(s => !missingSources.Contains(s) && !deferred.Contains(s)).ToList();
        var pruned = PruneLegacyFlatLayout(DeployRoot, migrated, allMigrated: migrated.Count == needShells.Count);

        // ③ 每条版本腿写键（LOADER 指向壳专属目录下的壳 DLL）
        var written = new List<string>();
        foreach (var leg in legs)
        {
            var shell = LegToShell[leg];
            var loader = Path.Combine(ShellDeployDir(shell), $"{shell}.dll");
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
            LastStatus = $"Installed: legs[{string.Join(',', written)}] deploy={DeployRoot}"
                + (pruned.Count > 0 ? $" pruned-legacy-flat[{string.Join(',', pruned)}]" : "");
        }
        try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "gcad-bootstrap-status.txt"), LastStatus); } catch { }
        return LastStatus;
    }

    /// <summary>三壳程序集名（部署时用于排除跨壳互拷——依赖 DLL 不应覆盖其它壳）</summary>
    private static readonly HashSet<string> ShellAssemblyNames =
        new(LegToShell.Values, StringComparer.OrdinalIgnoreCase);

    /// <summary>net48 壳的 NuGet 依赖文件名（B-13 清单——B-14 平铺清理白名单用）</summary>
    private static readonly string[] Net48DepNames =
    {
        "System.Text.Json.dll",
        "System.Text.Encodings.Web.dll",
        "System.Memory.dll",
        "System.Buffers.dll",
        "System.Numerics.Vectors.dll",
        "System.Runtime.CompilerServices.Unsafe.dll",
        "System.Threading.Tasks.Extensions.dll",
        "System.ValueTuple.dll",
        "System.Bcl.AsyncInterfaces.dll",
    };

    /// <summary>
    /// B-14 平铺残留清理（旧布局：三壳 + 全部依赖散在 <c>deploy\</c> 根级）。
    /// 只处理根级文件（不递归、不碰 server\ 子目录、不碰未知文件）；
    /// 依赖 DLL 仅在 <paramref name="allMigrated"/> 时删除——否则老键可能仍指向旧平铺文件。
    /// </summary>
    /// <returns>实际删掉的文件名（失败/不存在的不计）</returns>
    public static List<string> PruneLegacyFlatLayout(string deployRoot, IEnumerable<string> migratedShells, bool allMigrated)
    {
        var removed = new List<string>();
        if (!Directory.Exists(deployRoot)) return removed;

        var targets = migratedShells.Select(s => $"{s}.dll").ToList();
        if (allMigrated) targets.AddRange(Net48DepNames);

        foreach (var name in targets.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var path = Path.Combine(deployRoot, name);
            try
            {
                if (!File.Exists(path)) continue;
                File.Delete(path);
                removed.Add(name);
            }
            catch (IOException) { /* 运行中 CAD 锁定——留着，下次首启再清 */ }
            catch (UnauthorizedAccessException) { }
        }
        return removed;
    }

    /// <summary>
    /// 壳 + 同目录依赖部署（B-13 可测化——纯目录操作，EnsureInstalled 与单测共用）。
    /// 拷 srcDir 下全部 *.dll，跳过其它壳程序集（避免 gcad2425.dll 被拷进 gcad23 的部署批）。
    /// B-14：目标必须是「壳专属目录」（<see cref="ShellDeployDir"/>），不得三壳共用——
    /// net48/net8 的 System.Text.Json 同名不同版本，共处一室必然互相覆盖。
    /// </summary>
    /// <param name="deployDir">壳专属部署目录（形如 deploy\gcad23）</param>
    /// <returns>拷贝失败（目标被运行中 CAD 锁定）的文件名列表；空 = 全部成功</returns>
    public static List<string> DeployShellAndDeps(string shell, string srcDir, string deployDir)
    {
        var failed = new List<string>();
        Directory.CreateDirectory(deployDir);
        foreach (var src in Directory.EnumerateFiles(srcDir, "*.dll"))
        {
            var name = Path.GetFileName(src);
            if (ShellAssemblyNames.Contains(Path.GetFileNameWithoutExtension(name))
                && !string.Equals(name, $"{shell}.dll", StringComparison.OrdinalIgnoreCase))
                continue;
            try
            {
                File.Copy(src, Path.Combine(deployDir, name), overwrite: true);
            }
            catch (IOException)
            {
                // 浩辰运行中锁目标 DLL——Deferred（键写入继续做，下次 server 首启补齐）
                // §9.1.2 状态覆盖修（2026-12-04）：Deferred 必须记录并在终态判定中保留——
                // 原实现 Deferred 被随后无条件赋值的 Installed 覆盖，探针谎报 Installed，
                // 旧壳留在 deploy 无人知晓（B-07 复演静默创建空文本即此根因）。
                failed.Add(name);
            }
            catch (UnauthorizedAccessException)
            {
                failed.Add(name);
            }
        }
        return failed;
    }

    /// <summary>
    /// 壳源目录定位：多布局根逐一尝试——返回 <b>目录</b>（B-13：依赖与壳同目录，需整目录部署）。
    /// 优先返回「依赖齐全」的根：zip v1 遗留的 server/shells/ 只有壳 DLL 无 net48 依赖，
    /// 若被优先选中会导致同样的装通失败——故 net48 壳要求目录内有 System.Text.Json.dll。
    /// 全部候选都缺依赖时回退第一个存在的目录（至少能给出可用壳，Deferred 语义在调用侧）。
    /// </summary>
    public static string? FindShellSourceDir(List<string> roots, string shell)
    {
        string? fallback = null;
        foreach (var root in roots)
        {
            var dir = LocateIn(root, shell);
            if (dir is null) continue;
            if (HasShellDeps(shell, dir)) return dir;
            fallback ??= dir;
        }
        return fallback;
    }

    private static string? LocateIn(string root, string shell)
    {
        // 布局 v2（B-14 起，pack 产物）：root\<shell>\ —— 壳与其依赖独占目录，免疫跨壳同名版本覆盖
        var versionedDir = Path.Combine(root, shell);
        if (File.Exists(Path.Combine(versionedDir, $"{shell}.dll"))) return versionedDir;

        // 布局 v1（遗留 zip）：root\ 平铺——三壳依赖混装，System.Text.Json 已被 net8 版覆盖，
        // 仅作兜底（部署层仍会按壳隔离，但依赖本身已是错的版本，故 HasShellDeps 只能验证存在性）
        if (File.Exists(Path.Combine(root, $"{shell}.dll"))) return root;

        // 开发布局：root\<shell>\bin\Release\**
        var binDir = Path.Combine(root, shell, "bin", "Release");
        if (Directory.Exists(binDir))
        {
            var found = Directory.EnumerateFiles(binDir, $"{shell}.dll", SearchOption.AllDirectories).FirstOrDefault();
            if (found is not null) return Path.GetDirectoryName(found);
        }
        return null;
    }

    /// <summary>目录依赖完整性：net8 壳（gcad26）自带框架无外部依赖；net48 壳需 System.Text.Json.dll</summary>
    private static bool HasShellDeps(string shell, string dir)
        => shell == "gcad26" || File.Exists(Path.Combine(dir, "System.Text.Json.dll"));

    /// <summary>
    /// 浩辰信任机制：no-op（seq23 定案——浩辰无 SECURELOAD 等价物，Applications 键 + MANAGED=1 即信任凭据，写键即信任）。
    /// 保留方法占位以保持与 acad 链调用对称（Program 主链结构一致）。
    /// </summary>
    public static void EnsureTrustedGcad()
    {
        // no-op by design — 见 seq23-record.md
    }
}
