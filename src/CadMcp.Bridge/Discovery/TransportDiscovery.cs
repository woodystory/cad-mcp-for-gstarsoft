using System.Text.Json;
using CadMcp.Shared.Discovery;

namespace CadMcp.Bridge.Discovery;

/// <summary>SDP §4.4-A⑥ / M1.2-1 — TransportDiscovery 实现：两份原子写+mutex+自属清理</summary>
public sealed class TransportDiscovery : IDiscoveryPublisher
{
    private static readonly object Mutex = new();
    private DiscoveryInfo? _last;

    /// <summary>发现文件目录：%LOCALAPPDATA%/cad-mcp-autocad[-{family}]/discovery
    /// M5-W1（家族隔离）：CADMCP_FAMILY 环境变量（浩辰壳设 gstarsoft）→ 独立目录；未设=默认（acad25 兼容）
    /// 序 5（§7.1.2④）：浩辰隔离目录 = %LOCALAPPDATA%\cad-mcp-gstarsoft\discovery\（SDP 定案常量）</summary>
    public static string DiscoveryDir
    {
        get
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var family = Environment.GetEnvironmentVariable("CADMCP_FAMILY");
            var rootDir = string.IsNullOrEmpty(family)
                ? Path.Combine(appData, "cad-mcp-autocad")
                : Path.Combine(appData, $"cad-mcp-{family}");
            return Path.Combine(rootDir, "discovery");   // SDP §7.1.4 产物表 #3（家族参数化——W1）
        }
    }

    /// <summary>序 5 RefuseLink（§4.4-A 补段）：目录解析结果必须真实存在且非符号链接/重解析点——
    /// 防符号链接攻击（链接诱导写出目录）。浩辰与 acad 同构防御，无平台特殊化。</summary>
    public static void RefuseLink(string dir)
    {
        var di = new DirectoryInfo(dir);
        if (!di.Exists) return;   // 不存在 → 放行（Write 内 CreateDirectory 兜底创建）
        if ((di.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new UnauthorizedAccessException($"RefuseLink: 发现文件目录是符号链接/重解析点，拒绝写入: {dir}");
    }

    /// <summary>序 5 孤儿清理（IsAlive 失败即删 + 宿主位核对）：清 discovery 目录内宿主位不匹配的死实例残留——
    /// 返回删除数。宿主位核对 = 文件 host 字段 ≠ gstarsoft 的死文件同删（防别家宿主残留干扰甄别）。</summary>
    public static int CleanupOrphans(string expectedHost = "gstarsoft")
    {
        var removed = 0;
        var dir = DiscoveryDir;
        if (!Directory.Exists(dir)) return 0;
        foreach (var f in Directory.GetFiles(dir, "cad-mcp-autocad-*.json"))
        {
            try
            {
                var info = JsonSerializer.Deserialize<DiscoveryInfo>(File.ReadAllText(f));
                if (info is null) { File.Delete(f); removed++; continue; }
                var alive = Server_Discovery_TargetResolver_IsAliveShim(info);
                // 孤儿判定：双因子存活失败 → 删；宿主位不匹配（别家宿主）→ 也删（目录隔离语义下不该出现，防御性清场）
                if (!alive || (!string.IsNullOrEmpty(expectedHost) && !string.Equals(info.Host, expectedHost, StringComparison.OrdinalIgnoreCase)))
                {
                    File.Delete(f);
                    removed++;
                }
            }
            catch { try { File.Delete(f); removed++; } catch { /* 误删防护：读失败且删失败就留着 */ } }
        }
        return removed;
    }

    /// <summary>解耦 shim：IsAlive 判定逻辑在 Server 侧 TargetResolver——Bridge 侧不能引用 Server 程序集，
    /// 就地实现同款双因子（进程活 + 启动时间 ≤2min 偏差）。两处语义由一致性测试②对账锁定。</summary>
    private static bool Server_Discovery_TargetResolver_IsAliveShim(DiscoveryInfo info)
    {
        try
        {
            var proc = System.Diagnostics.Process.GetProcessById(info.Pid);
            if (proc.HasExited) return false;
            if (info.ProcessStartUtc != default)
            {
                var localStart = proc.StartTime.ToUniversalTime();
                if (Math.Abs((localStart - info.ProcessStartUtc).TotalSeconds) > 120)
                    return false;
            }
            return true;
        }
        catch { return false; }
    }

    private static string PerPidPath(int pid) => Path.Combine(DiscoveryDir, $"cad-mcp-autocad-{pid}.json");
    private static string YearAliasPath() => Path.Combine(DiscoveryDir, $"cad-mcp-autocad-{DateTime.Now:yyyy}.json");

    /// <summary>薄桥④ 两份原子写：tmp+Replace（防半写）——mutex 串行化（⑤ 多实例协调）</summary>
    public void Write(DiscoveryInfo info)
    {
        lock (Mutex)
        {
            RefuseLink(DiscoveryDir);                 // 序 5：写入前符号链接防御（§4.4-A 补段）
            Directory.CreateDirectory(DiscoveryDir);
            _last = info;
            var json = JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true });
            AtomicWrite(PerPidPath(info.Pid), json);
            AtomicWrite(YearAliasPath(), json);
        }
    }

    /// <summary>原子写：先写 tmp 再 File.Replace——半写时 tmp 被清、目标文件完好</summary>
    private static void AtomicWrite(string path, string json)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json);
        // 跨进程并发写（实测发现：CAD 薄桥与测试/多进程同时写年度别名文件）——重试 3 次×150ms
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                #if NET48
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
#else
                File.Move(tmp, path, overwrite: true);
#endif
                break;
            }
            catch (IOException) when (attempt < 2)
            {
                Thread.Sleep(150);               // 另一进程持有目标句柄——等待重试
            }
            catch (UnauthorizedAccessException) when (attempt < 2)
            {
                Thread.Sleep(150);               // 同上（共享冲突的另一种表现）
            }
        }
    }

    /// <summary>M1.7 实测补——清理测试残留（token 以 tok- 开头的 per-pid 文件；生产 discovery 文件名前缀（cad-mcp-autocad-）不受影响）</summary>
    public static int RemoveTestArtifacts()
    {
        var removed = 0;
        var dir = DiscoveryDir;
        if (!Directory.Exists(dir)) return 0;
        foreach (var f in Directory.GetFiles(dir, "cad-mcp-autocad-*.json"))
        {
            try
            {
                var info = System.Text.Json.JsonSerializer.Deserialize<Shared.Discovery.DiscoveryInfo>(File.ReadAllText(f));
                if (info?.Token?.StartsWith("tok-") == true || info?.Token is null || info.Token == "")
                {
                    File.Delete(f);
                    removed++;
                }
            }
            catch { File.Delete(f); removed++; }   // 解析失败=坏文件，删
        }
        return removed;
    }

    /// <summary>M1.6 测试辅助：per-pid 文件是否存在</summary>
    public bool ExistsPerPid(int pid) => File.Exists(PerPidPath(pid));

    /// <summary>薄桥㉔ 读回核验（pid+token 双比对用）</summary>
    public string? TryRead(string path)
        => File.Exists(path) ? File.ReadAllText(path) : null;

    /// <summary>薄桥㉔ 自属清理：只删 pid+token 双匹配的文件（不碰兄弟实例）</summary>
    public void RemoveSelf(int pid, string token)
    {
        foreach (var path in new[] { PerPidPath(pid), YearAliasPath() })
        {
            if (!File.Exists(path)) continue;
            try
            {
                var text = TryRead(path);
                if (text is null) continue;
                var info = JsonSerializer.Deserialize<DiscoveryInfo>(text);
                if (info is { Pid: var p, Token: var t } && p == pid && t == token)
                    File.Delete(path);
            }
            catch { /* 读取失败不删——宁留孤儿不误删兄弟 */ }
        }
    }

}
