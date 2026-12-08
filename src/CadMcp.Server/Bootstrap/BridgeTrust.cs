using Microsoft.Win32;

// 本 server 仅面向 Windows（AutoCAD 平台限定）——注册表 API 的平台告警在此文件内抑制，
// 调用方 Program.cs 已有 try/catch 兜底（非 Windows 环境只会记录 Failed，不影响 stdio 主流程）。
#pragma warning disable CA1416

namespace CadMcp.Server.Bootstrap;

/// <summary>
/// M5-#21b — AutoCAD 安全加载信任路径自动配置。
///
/// 背景（2026-11-25 VM 实测发现）：AutoCAD 2025 出厂 <c>SECURELOAD=1</c>，未签名 DLL 若不在受信任位置，
/// autoload 阶段会被<b>静默拒绝</b>——bundle 目录与 PackageContents.xml 都正常、注册表也登记了，
/// 但桥的 Initialize 一行都不会执行（无命名管道、无 discovery 文件、health 恒 TARGET_NOT_FOUND）。
/// 开发机因 SECURELOAD=0 从未暴露，干净环境必现。
///
/// 实测补充（22:38 第二轮）：只写 profile 级 + 不带子目录通配都<b>不生效</b>——
/// ① AutoCAD 同时读 <c>ACAD-xxx\Variables</c>（配置级）与 <c>ACAD-xxx\Profiles\&lt;profile&gt;\Variables</c>（profile 级），
///    VM 上配置级为空时信任不成立，两处都要写；
/// ② 路径必须带 <c>\...</c> 通配（Autodesk 自己的默认值就用 <c>...\</c> 形式），
///    否则只信任该目录下的直接文件，不含 <c>cad-mcp-autocad.bundle\Contents\acad25.dll</c> 这种子目录。
///
/// 约束：AutoCAD 运行时会把内存中的系统变量在退出时回写注册表，覆盖我们的写入——
/// 因此 acad.exe 在跑时一律 Deferred，由下次 server 启动（用户关掉 CAD 后重连）补齐。
///
/// 守卫（2026-12-08 上传内容审计发现）：本文件随 server 全量复制到浩辰版包（单源双产品，见 SHARED-PROVENANCE），
/// 而 Program.cs 的家族路由是「本机无浩辰 → 落到 acad 分支」。因此本方法必须先判<b>包内是否真的带 AutoCAD bundle</b>——
/// 否则在「装了 AutoCAD、没装浩辰」的机器上，本包会为一个它从未安装过的组件去改 Autodesk 的 TRUSTEDPATHS。
/// 同链另两个 acad 方法（EnsureBridgeInstalled / EnsureAutoLoadRegistered）本就各有 bundle/dll 守卫，此前唯独此处漏了。
/// </summary>
public static class BridgeTrust
{
    public static TrustResult? LastResult { get; private set; }

    public sealed record TrustResult(string Action, string Detail)
    {
        public bool IsOk => Action is "Trusted" or "AlreadyTrusted" or "SecureLoadOff" or "NoBundle";

        public string Summary => Action switch
        {
            "Trusted" => "已将 ApplicationPlugins 加入 AutoCAD 受信任位置（含子目录，重启 AutoCAD 生效）",
            "AlreadyTrusted" => "AutoCAD 受信任位置已包含 ApplicationPlugins",
            "SecureLoadOff" => "SECURELOAD=0（安全加载已关闭），未签名 DLL 不会被拦，无需写信任路径",
            "NoBundle" => "包内无 AutoCAD bundle（本包不面向 AutoCAD），未改动本机 AutoCAD 受信任位置",
            "Deferred" => "AutoCAD 正在运行，已跳过受信任位置写入（CAD 退出会回写注册表覆盖）。请关闭 AutoCAD 后重新触发连接器，即自动补齐；或手动：选项→文件→受信任的位置→添加 " + TrustTargetDir,
            "NoProfile" => "未找到 AutoCAD 用户配置（HKCU\\Software\\Autodesk\\AutoCAD\\R*）。请手动添加受信任位置：" + TrustTargetDir,
            "Failed" => "写入受信任位置失败：" + Detail,
            _ => Detail,
        };
    }

    /// <summary>需要被信任的目录（bundle 的父目录）</summary>
    public static string TrustTargetDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Autodesk", "ApplicationPlugins");

    /// <summary>写入受信任位置的实际条目形式——末尾 <c>\...</c> 表示"以及所有子文件夹"</summary>
    public static string TrustEntry => TrustTargetDir.TrimEnd('\\') + @"\...";

    /// <summary>
    /// 包内是否分发 AutoCAD bundle（server 目录下的 <c>bundle/</c> 子目录）。
    /// 与 <see cref="BridgeBootstrap.EnsureBridgeInstalled"/> 的跳过条件同源——bundle 是「本包确实为 AutoCAD 装东西」的唯一结构证据。
    /// </summary>
    public static bool HasPackagedAcadBundle(string serverDir) =>
        Directory.Exists(Path.Combine(serverDir, "bundle"));

    /// <summary>
    /// 入口：server 启动时调用（紧随 BridgeBootstrap 之后——先装文件，再解决信任）。
    /// <paramref name="serverDir"/> 仅为单测注入用，默认取 <see cref="AppContext.BaseDirectory"/>。
    /// </summary>
    public static TrustResult EnsureTrusted(string? serverDir = null)
    {
        // ① 包内无 AutoCAD bundle → 本次启动不得碰本机 AutoCAD 的任何设置（守卫见类注释）
        if (!HasPackagedAcadBundle(serverDir ?? AppContext.BaseDirectory))
        {
            LastResult = new TrustResult("NoBundle", "server 目录无内嵌 AutoCAD bundle");
            return LastResult;
        }

        if (IsAcadRunning())
        {
            LastResult = new TrustResult("Deferred", "acad.exe running");
            return LastResult;
        }

        var added = 0;
        var already = 0;
        var secureOff = 0;
        var errors = new List<string>();
        var varsSeen = 0;

        try
        {
            using var acad = Registry.CurrentUser.OpenSubKey(@"Software\Autodesk\AutoCAD", writable: false);
            if (acad is null)
            {
                LastResult = new TrustResult("NoProfile", "HKCU\\Software\\Autodesk\\AutoCAD 不存在");
                return LastResult;
            }

            foreach (var verName in acad.GetSubKeyNames().Where(n => n.StartsWith("R", StringComparison.OrdinalIgnoreCase)))
            {
                using var ver = acad.OpenSubKey(verName);
                if (ver is null) continue;

                foreach (var prodName in ver.GetSubKeyNames().Where(n => n.StartsWith("ACAD-", StringComparison.OrdinalIgnoreCase)))
                {
                    using var prod = ver.OpenSubKey(prodName);
                    if (prod is null) continue;

                    // ① 配置级（ACAD-xxx\Variables）——AutoCAD 实际生效位置，profile 级为空时以这里为准
                    using (var cfgVars = prod.OpenSubKey("Variables", writable: true))
                    {
                        if (cfgVars is not null)
                        {
                            varsSeen++;
                            Tally(cfgVars, $"{verName}\\{prodName}\\Variables", ref added, ref already, ref secureOff, errors);
                        }
                    }

                    // ② profile 级（ACAD-xxx\Profiles\<profile>\Variables）
                    using var profiles = prod.OpenSubKey("Profiles");
                    if (profiles is null) continue;

                    foreach (var profName in profiles.GetSubKeyNames())
                    {
                        using var prof = profiles.OpenSubKey(profName);
                        using var profVars = prof?.OpenSubKey("Variables", writable: true);
                        if (profVars is null) continue;
                        varsSeen++;
                        Tally(profVars, $"{verName}\\{prodName}\\Profiles\\{profName}", ref added, ref already, ref secureOff, errors);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LastResult = new TrustResult("Failed", ex.Message);
            return LastResult;
        }

        LastResult = (added, already, secureOff, errors.Count, varsSeen) switch
        {
            (0, 0, 0, 0, 0) => new TrustResult("NoProfile", "未找到 R*/ACAD-*/Variables"),
            (> 0, _, _, _, _) => new TrustResult("Trusted", $"写入/升级 {added} 处（配置级+profile 级）"),
            (0, > 0, _, _, _) => new TrustResult("AlreadyTrusted", $"{already} 处已包含"),
            (0, 0, > 0, _, _) => new TrustResult("SecureLoadOff", $"{secureOff} 处 SECURELOAD=0"),
            _ => new TrustResult("Failed", string.Join(" | ", errors.Take(3))),
        };
        return LastResult;
    }

    private static void Tally(RegistryKey vars, string where, ref int added, ref int already,
        ref int secureOff, List<string> errors)
    {
        // SECURELOAD 明确为 0 → 该处无需信任路径
        if (vars.GetValue("SECURELOAD") is string sl && sl.Trim() == "0")
        {
            secureOff++;
            return;
        }

        try
        {
            if (Apply(vars)) added++;
            else already++;
        }
        catch (Exception ex)
        {
            errors.Add($"{where}: {ex.Message}");
        }
    }

    /// <summary>把带 <c>\...</c> 的受信任条目写入（已有正确形式则不动；只有裸路径则升级补通配）。返回是否改动</summary>
    private static bool Apply(RegistryKey vars)
    {
        var target = TrustTargetDir.TrimEnd('\\');
        var entry = TrustEntry;

        var current = vars.GetValue("TRUSTEDPATHS") as string ?? "";
        var entries = current.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(e => e.Trim())
            .Where(e => e.Length > 0)
            .ToList();

        var idx = entries.FindIndex(e => SamePath(e, target));
        if (idx >= 0)
        {
            if (entries[idx].TrimEnd().EndsWith("...", StringComparison.Ordinal))
                return false;              // 已是带通配的正确形式
            entries[idx] = entry;          // 升级：补 \...
        }
        else
        {
            entries.Add(entry);
        }

        vars.SetValue("TRUSTEDPATHS", string.Join(";", entries), RegistryValueKind.String);
        return true;
    }

    /// <summary>比较时忽略大小写、尾部反斜杠与 <c>...</c> 通配</summary>
    private static bool SamePath(string entryCsvItem, string target)
    {
        var a = entryCsvItem.Trim().TrimEnd('\\');
        if (a.EndsWith("...", StringComparison.Ordinal))
            a = a[..^3].TrimEnd('\\', '.');
        return string.Equals(a, target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAcadRunning()
    {
        try { return System.Diagnostics.Process.GetProcessesByName("acad").Length > 0; }
        catch { return false; }
    }
}
