using CadMcp.Shared.Discovery;

namespace CadMcp.Server.Discovery;

/// <summary>SDP §7.1.4⑨⑩⑪ — 目标甄别（M2.1-D1）：枚举+双因子存活+孤儿清理
/// 序 4 宿主位过滤（§7.1.1 契约③ / §4.6-D⑤）：Resolve 步加 host 过滤——
/// gcad server（期望 gstarsoft）三态：host=gstarsoft 通过 / host=autodesk 拒（防串连）/ 缺字段拒（旧版兼容）。
/// 过滤发生在枚举层（ListAvailable）——Resolve 与上游绑定共用同一甄别口径；期望宿主可注入（测试三态断言用）。</summary>
public sealed class TargetResolver
{
    private readonly List<string> _discoveryDirs;
    private readonly string _primaryDir;
    private readonly string? _expectedHost;
    private readonly string? _family;

    /// <summary>期望宿主（null=不过滤——acad 原语义保留；gcad server 传 "gstarsoft"）
    /// appDataRoot：仅单测注入 %LOCALAPPDATA% 根用，生产传 null。</summary>
    public TargetResolver(string? discoveryDir = null, string? expectedHost = null, string? appDataRoot = null)
    {
        _expectedHost = expectedHost;
        // M5-#25 修：空串（cfg 默认"空=默认"注释语义）与 null 同归默认路径——DwgMcpConfig.DiscoveryDir="" 语义承诺兑现
        if (!string.IsNullOrWhiteSpace(discoveryDir))
        {
            // 显式配置 = 用户把口径钉死，只扫它（保持原语义，不多扫）
            _primaryDir = discoveryDir;
            _discoveryDirs = [discoveryDir];
            _family = FamilyOf(discoveryDir);
            return;
        }
        _primaryDir = ResolveDefaultDiscoveryDir(expectedHost, appDataRoot);
        _discoveryDirs = EnumerateFamilyDirs(_primaryDir, appDataRoot);
        _family = FamilyOf(_primaryDir);
    }

    /// <summary>本 resolver 的家族名（gstarsoft / autocad / acad25……）——文案层共用，避免只认 env</summary>
    public string? Family => _family;

    /// <summary>本次实际扫描的目录（升序：主目录在前）——诊断与自证用</summary>
    public IReadOnlyList<string> ScannedDirs => _discoveryDirs;

    /// <summary>M5-W1（家族隔离）：CADMCP_FAMILY 环境变量（浩辰=gstarsoft）→ 独立 discovery 目录；未设=默认（acad25 兼容）
    /// B-16 修（2026-12-06 真机）：env 缺省时不再一律回落 autocad——接着用 expectedHost 推导家族。
    /// 原实现「env 空 → cad-mcp-autocad」在浩辰链上必然扑空：Bootstrap 靠注册表部署了桥，桥写进
    /// cad-mcp-gstarsoft\discovery，server 却去扫不存在的 cad-mcp-autocad\discovery → 恒 TARGET_NOT_FOUND。</summary>
    private static string ResolveDefaultDiscoveryDir(string? expectedHost, string? appDataRoot = null)
    {
        var appData = string.IsNullOrWhiteSpace(appDataRoot)
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : appDataRoot;
        var family = Environment.GetEnvironmentVariable("CADMCP_FAMILY");
        if (string.IsNullOrWhiteSpace(family))
            family = string.Equals(expectedHost, "gstarsoft", StringComparison.OrdinalIgnoreCase) ? "gstarsoft" : "autocad";
        return Path.Combine(appData, $"cad-mcp-{family}", "discovery");
    }

    /// <summary>B-16 修：主目录优先 + 家族根并集（%LOCALAPPDATA%\cad-mcp-*\discovery）。
    /// 甄别仍交给 host 字段——桥写入的硬因子，比 env 可靠（E-07 双产品切换即靠它防串连）。
    /// 注：孤儿删除只对主目录执行，并集里的别家目录只读不删（不越界）。</summary>
    private static List<string> EnumerateFamilyDirs(string primary, string? appDataRoot = null)
    {
        var list = new List<string> { primary };
        try
        {
            var appData = string.IsNullOrWhiteSpace(appDataRoot)
                ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                : appDataRoot;
            foreach (var d in Directory.GetDirectories(appData, "cad-mcp-*"))
            {
                var disc = Path.Combine(d, "discovery");
                if (!Directory.Exists(disc)) continue;
                if (list.Any(x => string.Equals(x, disc, StringComparison.OrdinalIgnoreCase))) continue;
                list.Add(disc);
            }
        }
        catch { /* 枚举失败保留主目录即可——降级不失效 */ }
        return list;
    }

    private static string? FamilyOf(string dir)
    {
        var parent = Path.GetFileName(Path.GetDirectoryName(dir));
        return parent is not null && parent.StartsWith("cad-mcp-", StringComparison.OrdinalIgnoreCase)
            ? parent["cad-mcp-".Length..]
            : null;
    }

    /// <summary>⑨ ListAvailable：枚举+TryReadJson 逐字段（坏文件跳过）+⑩双因子+⑪孤儿顺带删
    /// B-16：多目录枚举（主目录 + 家族并集），孤儿删除仅限主目录。</summary>
    public List<DiscoveryInfo> ListAvailable()
    {
        var result = new List<DiscoveryInfo>();

        foreach (var dir in _discoveryDirs)
        {
            if (!Directory.Exists(dir)) continue;
            var owned = string.Equals(dir, _primaryDir, StringComparison.OrdinalIgnoreCase);

            foreach (var file in Directory.GetFiles(dir, "cad-mcp-autocad-*.json"))
            {
                // ⑪ 孤儿清理前置：坏 JSON 判定。2026-12-08 修：读失败 ≠ 坏文件——并发窗口（Write 的 tmp→Replace 与
                // ReadAllText 相撞）会让健康文件瞬时读抛 IOException，误删活实例（测试实测：Orphan live 被并发
                // ListAvailable 摘走，341 套件偶发"活实例应保留"挂）。语义改为：读/解析失败=跳过不删（保守——
                // 真坏文件下轮枚举仍走此路径；HalfWrite 半截 JSON 由 AtomicWrite 的 tmp 清理兜底，不会成为正式文件）。
                // 空壳（解析成功但 Token 空）=确定性损坏，维持删除。
                DiscoveryInfo? info;
                bool readFailed = false;
                try
                {
                    info = System.Text.Json.JsonSerializer.Deserialize<DiscoveryInfo>(
                        File.ReadAllText(file),
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
                catch
                {
                    readFailed = true;
                    info = null;
                    continue;   // 读失败跳过——不删（并发窗口防误杀）
                }
                if (info is null || string.IsNullOrEmpty(info.Token))
                {
                    if (!readFailed && owned) TryDelete(file);   // 空壳=孤儿（确定性损坏才删）
                    continue;
                }

                // ⑩ 双因子存活：PID 活 + 启动时间匹配（防 PID 回收复用）
                if (!IsAlive(info))
                {
                    if (owned) TryDelete(file);   // 死实例残留=孤儿（⑪"枚举时顺带"）
                    continue;
                }

                // 序 4 宿主位过滤（§4.6-D⑤ 三态）：expectedHost 注入时，host 不匹配或缺失 → 剔除（不删文件——文件本身健康，只是别家宿主）
                if (_expectedHost is not null &&
                    !string.Equals(info.Host, _expectedHost, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                result.Add(info);
            }
        }
        // M1.2 设计：per-pid + year alias 两份原子写——同 endpoint=同一实例的别名，去重（否则自见 AMBIGUOUS）
        return result.GroupBy(r => r.Endpoint).Select(g => g.First()).ToList();
    }

    /// <summary>⑨ Resolve：year/pid:/id: 寻址 → 唯一匹配 / 多匹配不猜（AMBIGUOUS_TARGET）</summary>
    public ResolveResult Resolve(string target)
    {
        var candidates = ListAvailable();

        // pid:N 精确
        if (target.StartsWith("pid:", StringComparison.OrdinalIgnoreCase))
        {
            var pidStr = target[4..];
            candidates = candidates.Where(c => c.Pid.ToString() == pidStr).ToList();
        }
        else if (target == "latest" || target == "any")
        {
            // latest/any：唯一实例语义——多个不猜
        }
        else
        {
            // year 寻址：gcad_version 字段（acad25/AutoCAD 2025）模糊含年份
            candidates = candidates.Where(c => c.AcadVersion.Contains(target)).ToList();
        }

        if (candidates.Count == 0)
            return new ResolveResult { Ok = false, Error = "TARGET_NOT_FOUND", Candidates = [], Recovery = ResolveResult.BuildRecovery("TARGET_NOT_FOUND", 0, _family) };
        if (candidates.Count > 1)
            return new ResolveResult
            {
                Ok = false,
                Error = "AMBIGUOUS_TARGET",
                Candidates = candidates,
                Recovery = ResolveResult.BuildRecovery("AMBIGUOUS_TARGET", candidates.Count, _family),
            };   // ⑨ 多匹配不猜
        return new ResolveResult { Ok = true, Match = candidates[0], Candidates = candidates };
    }

    /// <summary>⑩ 双因子：进程活 + 启动时间匹配（防 PID 回收——启动时间不符=复用 PID 的别进程）</summary>
    public static bool IsAlive(DiscoveryInfo info)
    {
        try
        {
            var proc = System.Diagnostics.Process.GetProcessById(info.Pid);
            if (proc.HasExited) return false;
            // 双因子第二支：启动时间比对（发现文件 ProcessStartUtc vs 进程实际启动时间）
            if (info.ProcessStartUtc != default)
            {
                var localStart = proc.StartTime.ToUniversalTime();
                if (Math.Abs((localStart - info.ProcessStartUtc).TotalSeconds) > 120)
                    return false;   // PID 被回收复用（启动时间差 >2min）
            }
            return true;
        }
        catch (ArgumentException)
        {
            return false;   // PID 不存在
        }
        catch (Exception)
        {
            return false;   // 权限/已退出竞态——保守剔除
        }
    }

    private static void TryDelete(string file)
    {
        try { File.Delete(file); } catch { /* ⑪ 删除失败不阻塞枚举 */ }
    }
}

/// <summary>⑨ Resolve 输出（多匹配不猜——候选列表给 LLM 自选）</summary>
public sealed class ResolveResult
{
    public bool Ok { get; init; }
    public DiscoveryInfo? Match { get; init; }
    public string? Error { get; init; }               // TARGET_NOT_FOUND / AMBIGUOUS_TARGET
    public required List<DiscoveryInfo> Candidates { get; init; }
    public string? Recovery { get; init; }            // ⑮ 错误即文档（16:45 自查补缺——错误自带指引）

    /// <summary>⑮ Recovery 文案生成（按错误类型——AMBIGUOUS/NOT_FOUND 两种）
    /// 文案缺陷修（2026-12-06 用户抓出）：原文案照抄 acad（"AutoCAD 2025/2026/2027"），
    /// 浩辰链上会把排查引到错误方向（报"未加载组件"实际是浩辰）。两套完整文案显式写，不做字符串拼接。
    /// B-16：家族判定 = 本 resolver 实际家族 > env（不再只认 env——env 缺失时文案也会跑偏）。</summary>
    public static string BuildRecovery(string? error, int candidateCount, string? familyHint = null)
    {
        var gcad = string.Equals(familyHint, "gstarsoft", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Environment.GetEnvironmentVariable("CADMCP_FAMILY"), "gstarsoft", StringComparison.OrdinalIgnoreCase);
        return error switch
        {
            "AMBIGUOUS_TARGET" => gcad
                ? $"检测到 {candidateCount} 个运行中的浩辰 CAD 实例——请指定目标: pid:<N>（候选 PID 见列表）或 year:<YYYY>；或关闭多余实例后重试"
                : $"检测到 {candidateCount} 个运行中的 AutoCAD 实例——请指定目标: pid:<N>（候选 PID 见列表）或 year:<YYYY>；或关闭多余实例后重试",

            "TARGET_NOT_FOUND" => gcad
                ? "未发现运行中的浩辰 CAD——请启动对应版本的浩辰 CAD（支持 2023/2024/2025/2026）；若无画布请 Ctrl+N 新建；若浩辰 CAD 已在运行请重启以加载连接器组件。注意：同版本双实例不支持（第二实例不注册服务）——多图请在同一实例内切换标签页"
                : "未发现运行中的 AutoCAD——请启动对应版本的 AutoCAD（支持 2025/2026/2027）；若无画布请 Ctrl+N 新建；若 AutoCAD 已在运行请重启以加载连接器组件。注意：同版本双实例不支持（第二实例不注册服务）——多图请在同一实例内切换标签页",

            _ => "",
        };
    }
}
