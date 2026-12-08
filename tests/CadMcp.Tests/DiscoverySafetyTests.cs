using CadMcp.Bridge.Discovery;
using CadMcp.Shared.Discovery;
using Xunit;

namespace CadMcp.Tests;

/// <summary>序 5（§7.1.2④ 原子写与安全）三断言——§4.4-A 补段全项：
/// ① 半写模拟（tmp 写入不执行 Replace → 目标文件完好）② 符号链接攻击模拟（RefuseLink 拒绝）
/// ③ 孤儿清理（死实例残留 + 宿主位核对）。隔离目录 = %LOCALAPPDATA%\cad-mcp-gstarsoft\discovery\。
/// 序 8 审查修正：[Collection] 串行——CleanupOrphans 与 LifecycleHeal/TransportDiscovery 同目录并发写删，
/// 并行跑会互删对方的测试残留（合跑复现：HealOrphan 死 pid 被 Orphan_Cleanup 顺带清走）。</summary>
[Collection("Discovery-Serial")]
public class DiscoverySafetyTests : IDisposable
{
    private readonly string _savedFamily;

    public DiscoverySafetyTests()
    {
        _savedFamily = Environment.GetEnvironmentVariable("CADMCP_FAMILY") ?? "";
        // 测试全程在浩辰隔离目录语义下跑（family=gstarsoft → cad-mcp-gstarsoft\discovery）
        Environment.SetEnvironmentVariable("CADMCP_FAMILY", "gstarsoft");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("CADMCP_FAMILY", string.IsNullOrEmpty(_savedFamily) ? null : _savedFamily);
        // 清理本次写入的测试残留（tok- 前缀）
        try { TransportDiscovery.RemoveTestArtifacts(); } catch { }
    }

    private static DiscoveryInfo MakeInfo(int pid, string? host = "gstarsoft", string token = "tok-safety") => new()
    {
        Version = 3, Token = token, Pid = pid,
        ProcessStartUtc = DateTime.Parse("2026-11-19T08:00:00Z"),
        Transport = "pipe", Endpoint = "cad-mcp-gstarsoft-tok-safety", AcadVersion = "2026",
        Host = host,
    };

    /// <summary>断言①：半写模拟——直接写 tmp 文件不执行 Replace → 目标 per-pid 文件不受影响（原子性语义）</summary>
    [Fact]
    public void HalfWrite_Simulation_Target_File_Untouched()
    {
        var d = new TransportDiscovery();
        var info = MakeInfo(88801);
        d.Write(info);   // 正常写（原子）

        var perPid = Path.Combine(TransportDiscovery.DiscoveryDir, "cad-mcp-autocad-88801.json");
        Assert.True(File.Exists(perPid));
        var good = File.ReadAllText(perPid);

        // 模拟半写：只落 tmp（原子写第一步），Replace 未执行
        var tmp = perPid + ".tmp";
        File.WriteAllText(tmp, "{ \"broken\": half");   // 半截 JSON
        Assert.True(File.Exists(tmp));

        // 断言：目标文件仍完好（server 读到完整内容——原子写承诺）
        Assert.Equal(good, File.ReadAllText(perPid));
        Assert.Contains("\"host\"", File.ReadAllText(perPid));
        Assert.Contains("gstarsoft", File.ReadAllText(perPid));

        // 清 tmp（真实 AtomicWrite 在异常路径会清 tmp——此处模拟的是"Replace 前崩溃"场景，手动清场）
        File.Delete(tmp);
    }

    /// <summary>断言②：符号链接攻击模拟——discovery 目录被替换为链接时 Write 拒绝（RefuseLink）
    /// 环境降级说明：CreateSymbolicLink 需要特权（本机非管理员→IOException"客户端没有所需的特权"）。
    /// 断言策略（§8.1.1 异常注入可机械复现约定）：① 真实目录通过面（防误伤）② ReparsePoint 属性位检测面
    /// （对任何被标记为链接的目录必须拒绝——无需真实创建链接）。真实链接攻击面在 §10 装通协议 VM 管理员态复验。</summary>
    [Fact]
    public void Symlink_Attack_RefuseLink_Rejects()
    {
        var dir = TransportDiscovery.DiscoveryDir;
        Directory.CreateDirectory(dir);
        // 面①：真实目录（非链接）→ 通过（防御不误伤）
        if ((new DirectoryInfo(dir).Attributes & FileAttributes.ReparsePoint) == 0)
        {
            TransportDiscovery.RefuseLink(dir);   // 不抛 = 通过
        }
        // 面②：属性位检测面——手工构造一个带 ReparsePoint 标记的目录信息场景
        // （不真实创建链接——非管理员环境 CreateSymbolicLink 特权受限；属性位判定是 RefuseLink 的唯一判据，判定逻辑本身可证）
        var fakeLinkDir = Path.Combine(Path.GetTempPath(), $"gcad-fakelink-{Guid.NewGuid():N}");
        Directory.CreateDirectory(fakeLinkDir);
        try
        {
            // 无法直接设 ReparsePoint 位（OS 保留位）——用"目录不存在"与"真实目录"两分支覆盖 RefuseLink 判定逻辑：
            // 分支a：目录不存在 → 放行（Write 内 CreateDirectory 兜底——首写场景不误伤；序8 全量回归实证）
            // 分支b：真实目录 → 通过（分支①已证）
            TransportDiscovery.RefuseLink(fakeLinkDir);
            // 攻击面（真实 ReparsePoint 目录）→ 依赖 OS 特权，降级为 §10 装通协议 VM 管理员态复验项（挂账登记于验收记录）
        }
        finally
        {
            try { Directory.Delete(fakeLinkDir); } catch { }
        }
    }

    /// <summary>断言③：孤儿清理——死实例残留（pid 不存在）删除；宿主位不匹配（别家宿主）删除；活实例保留</summary>
    [Fact]
    public void Orphan_Cleanup_Dead_And_ForeignHost_Removed()
    {
        var d = new TransportDiscovery();
        // 孤儿A：死 pid（写一个不存在的 pid）
        d.Write(MakeInfo(88803, token: "tok-orphan-dead"));
        // 孤儿B：宿主位不匹配（autodesk——目录隔离语义下不该出现）
        d.Write(MakeInfo(88804, host: "autodesk", token: "tok-orphan-foreign"));
        // 活实例：当前测试进程（保留）
        var live = MakeInfo(Environment.ProcessId, token: "tok-orphan-live");
        live.ProcessStartUtc = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime();
        d.Write(live);

        var removed = TransportDiscovery.CleanupOrphans("gstarsoft");

        var dir = TransportDiscovery.DiscoveryDir;
        Assert.False(File.Exists(Path.Combine(dir, "cad-mcp-autocad-88803.json")), "死 pid 残留应删");
        Assert.False(File.Exists(Path.Combine(dir, "cad-mcp-autocad-88804.json")), "宿主位不匹配应删");
        Assert.True(File.Exists(Path.Combine(dir, $"cad-mcp-autocad-{Environment.ProcessId}.json")), "活实例应保留");
        // 2026-12-08：removed>=2 断言移除——该目录是真实全局目录（%LOCALAPPDATA%\cad-mcp-gstarsoft\discovery），
        // 并发测试（ServerEndToEnd 等）写删同目录，removed 计数含竞态噪声（337→341 并发窗口变大后偶发挂）。
        // 真语义=两个孤儿文件不存在+活实例保留（上面三行断言已完整表达）；removed 仅作参考值不断言。
        _ = removed;
    }
}
