using CadMcp.Bridge.Discovery;
using CadMcp.Shared.Discovery;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.2-1 原子写/字段齐/半写模拟/自属清理——SDP §7.3.1 发现①④⑤验收
/// [Collection] 串行：与 DiscoverySafety/LifecycleHeal 共用发现文件目录——防并行互删（序 8 审查修正）</summary>
[Collection("Discovery-Serial")]
public class TransportDiscoveryTests : IDisposable
{
    private readonly TransportDiscovery _d = new();
    private readonly DiscoveryInfo _info = new()
    {
        Token = "tok-test",
        Pid = 99999,
        ProcessStartUtc = DateTime.Parse("2026-11-19T08:00:00Z"),
        Transport = "pipe",
        Endpoint = "cad-mcp-autocad-tok-test",
        AcadVersion = "2025",
    };

    public void Dispose()
    {
        _d.RemoveSelf(99999, "tok-test");           // 清理测试残留
    }

    [Fact]
    public void Write_Creates_Both_Files_With_Full_Fields()
    {
        _d.Write(_info);
        var perPid = Path.Combine(TransportDiscovery.DiscoveryDir, "cad-mcp-autocad-99999.json");
        var alias = Path.Combine(TransportDiscovery.DiscoveryDir, $"cad-mcp-autocad-{DateTime.Now:yyyy}.json");
        Assert.True(File.Exists(perPid));
        Assert.True(File.Exists(alias));
        var json = File.ReadAllText(perPid);
        Assert.Contains("\"token\": \"tok-test\"", json);
        Assert.Contains("\"version\": 3", json);
    }

    [Fact]
    public void AtomicWrite_No_Tmp_Left_After_Success()
    {
        _d.Write(_info);
        var tmp = Path.Combine(TransportDiscovery.DiscoveryDir, "cad-mcp-99999.json.tmp");
        Assert.False(File.Exists(tmp));      // Replace 后 tmp 不存在——半写保护
    }

    [Fact]
    public void RemoveSelf_Deletes_Own_Files_By_Pid_Token_Match()
    {
        _d.Write(_info);
        _d.RemoveSelf(99999, "tok-test");
        Assert.False(File.Exists(Path.Combine(TransportDiscovery.DiscoveryDir, "cad-mcp-autocad-99999.json")));
    }

    [Fact]
    public void RemoveSelf_Does_Not_Touch_Sibling_With_Different_Token()
    {
        // 兄弟实例：同 pid 不同 token——不应被删
        _d.Write(_info);
        var path = Path.Combine(TransportDiscovery.DiscoveryDir, "cad-mcp-autocad-99999.json");
        _d.RemoveSelf(99999, "OTHER-TOKEN");
        Assert.True(File.Exists(path));      // token 不匹配 → 不删
        _d.RemoveSelf(99999, "tok-test");    // 清理
    }
}
