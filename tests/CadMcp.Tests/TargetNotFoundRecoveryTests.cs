using CadMcp.Server.Bootstrap;
using Xunit;

namespace CadMcp.Tests;

/// <summary>
/// #50 — TARGET_NOT_FOUND recovery 四态判定（2026-11-26 用户 VM 实测驱动）：
/// 用户场景「组件早装好（Skip）+ CAD 后开」曾回退到误导性「请启动 AutoCAD」——本组回归锁。
/// </summary>
public class TargetNotFoundRecoveryTests
{
    private static BridgeBootstrap.BootstrapResult Res(string action) =>
        new(action, "0.1.3", action == "Upgraded" ? "0.1.2" : null, null, null);

    private static BridgeTrust.TrustResult Trust(string action) =>
        new(action, action == "Deferred" ? "acad.exe running" : "detail");

    [Fact]
    public void Installed_Cad_Running_First_Registration()
    {
        // 首次注册（CAD 在跑）——Summary 自带重启指引
        var text = BridgeBootstrap.BuildTargetNotFoundRecovery(Res("Installed"), Trust("Deferred"));
        Assert.Contains("连接器组件全新安装成功", text);
        Assert.Contains("请重启 AutoCAD 初始化建立连接", text);
    }

    [Fact]
    public void Skip_TrustDeferred_User_Actual_Scenario()
    {
        // ★ 用户实测场景回归锁：组件早装好（Skip）+ CAD 后开（trust=Deferred）
        // 曾错误回退「请启动 AutoCAD」——必须给三步全序（防 SECURELOAD 静默拦截）
        var text = BridgeBootstrap.BuildTargetNotFoundRecovery(Res("Skip"), Trust("Deferred"));
        Assert.Contains("①关闭 AutoCAD", text);
        Assert.Contains("②重新触发本连接器", text);
        Assert.Contains("③再启动 AutoCAD", text);
        Assert.DoesNotContain("请启动对应版本的 AutoCAD", text);   // 旧误导文案必须消失
    }

    [Fact]
    public void Skip_TrustOk_Steady_State_Restart()
    {
        // 稳态：组件已装 + 信任已写入——直接重启即可
        var text = BridgeBootstrap.BuildTargetNotFoundRecovery(Res("Skip"), Trust("AlreadyTrusted"));
        Assert.Contains("连接器组件已就绪", text);
        Assert.Contains("请重启 AutoCAD 初始化建立连接", text);
    }

    [Fact]
    public void Upgraded_Uses_Summary()
    {
        var text = BridgeBootstrap.BuildTargetNotFoundRecovery(Res("Upgraded"), Trust("AlreadyTrusted"));
        Assert.Contains("连接器组件升级成功", text);
    }

    [Fact]
    public void Degraded_Never_Routed_Here()
    {
        // Degraded 不在本判定范围（走 health 回执 bridge_bootstrap 通道）——若误入按稳态兜底，不崩
        var text = BridgeBootstrap.BuildTargetNotFoundRecovery(Res("Degraded"), Trust("AlreadyTrusted"));
        Assert.Contains("连接器组件已就绪", text);
    }
}
