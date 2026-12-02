using CadMcp.Bridge.Lifecycle;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.6-2/3 崩溃自愈+Terminate 清理——SDP §7.3.1 薄桥㉓㉔㉕验收
/// [Collection] 串行：与 DiscoverySafety/TransportDiscovery 共用发现文件目录——防并行互删（序 8 审查修正）</summary>
[Collection("Discovery-Serial")]
public class LifecycleHealTests
{
    private static int _pidSeq = 40000;
    [Fact]
    public void Terminate_Removes_Own_Discovery_Files()
    {
        var token = $"tok-term-{Guid.NewGuid():N}";
        var app = new AcadApp();
        app.Initialize(token, fakePid: _pidSeq++);
        var pid = app.DiscoveryInfoPid();   // 测试辅助（内部 Pid）
        // 初始化后两份文件在
        Assert.True(app.Discovery.ExistsPerPid(pid));
        // Terminate → 自属清理
        app.Terminate(token, fakePid: _pidSeq - 1);
        Assert.False(app.Discovery.ExistsPerPid(pid));
    }

    [Fact]
    public void HealOrphan_Removes_Dead_Instance_Files()
    {
        var token = $"tok-heal-{Guid.NewGuid():N}";
        var app = new AcadApp();
        app.Initialize(token, fakePid: _pidSeq++);                              // 正常启动（pid=A）
        var deadPid = app.DiscoveryInfoPid();
        app.Transport.Close();                              // 模拟崩溃：管道关了但文件残留（无清理机会）
        Assert.True(app.Discovery.ExistsPerPid(deadPid));   // 残留在
        // 新实例启动时自愈：删掉旧 pid 的残留
        var app2 = new AcadApp();
        app2.HealOrphan(token, deadPid);
        Assert.False(app.Discovery.ExistsPerPid(deadPid));  // 孤儿已清
    }

    [Fact]
    public void HealOrphan_Does_Not_Touch_Live_Instance()
    {
        var token = $"tok-live-{Guid.NewGuid():N}";
        var app = new AcadApp();
        app.Initialize(token, fakePid: _pidSeq++);
        var livePid = app.DiscoveryInfoPid();
        var app2 = new AcadApp();
        // 旧实例实际还活着（pid 相同但 process 仍在）——双比对保护：token 匹配才会删
        // 这里模拟"错报死实例"：HealOrphan 用错 token → 不删
        app2.HealOrphan("wrong-token", livePid);
        Assert.True(app.Discovery.ExistsPerPid(livePid));   // 活实例文件保留 ✓
        app.Terminate(token, fakePid: _pidSeq - 1);
    }
}
