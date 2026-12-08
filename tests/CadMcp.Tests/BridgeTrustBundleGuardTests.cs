using CadMcp.Server.Bootstrap;
using Xunit;

namespace CadMcp.Tests;

/// <summary>
/// 2026-12-08 上传内容审计回归锁 — BridgeTrust「包内无 AutoCAD bundle」守卫。
///
/// 缺陷场景：本包是浩辰版，server 与 acad 单源同构（见 SHARED-PROVENANCE），
/// Program.cs 的家族路由在「本机无浩辰」时落到 acad 分支；若没有这道守卫，
/// 在「装了 AutoCAD、没装浩辰」的机器上，本包会往 Autodesk 的 TRUSTEDPATHS 追加条目——
/// 尽管它从未为 AutoCAD 装过任何东西（EnsureBridgeInstalled / EnsureAutoLoadRegistered 本就都有守卫）。
///
/// 两条断言均不触注册表：无 bundle 时守卫在 IsAcadRunning/Registry 之前就返回。
/// </summary>
public class BridgeTrustBundleGuardTests
{
    private static string NewTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "gcad-bundleguard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    [Fact]
    public void HasPackagedAcadBundle_OnlyTrueWhenBundleDirExists()
    {
        var root = NewTempRoot();
        try
        {
            Assert.False(BridgeTrust.HasPackagedAcadBundle(root));            // 浩辰发布包：无 bundle/ 子目录

            Directory.CreateDirectory(Path.Combine(root, "bundle"));
            Assert.True(BridgeTrust.HasPackagedAcadBundle(root));             // acad 包：带 bundle/
            Assert.False(BridgeTrust.HasPackagedAcadBundle(Path.Combine(root, "bundle")));  // 只认同级子目录
        }
        finally
        {
            TryDelete(root);
        }
    }

    [Fact]
    public void EnsureTrusted_NoPackagedBundle_SkipsBeforeTouchingRegistry()
    {
        var root = NewTempRoot();
        try
        {
            var result = BridgeTrust.EnsureTrusted(root);

            Assert.Equal("NoBundle", result.Action);
            Assert.True(result.IsOk);                                          // 不算「信任未就绪」，recovery 不该走三步全序
            Assert.Contains("未改动本机 AutoCAD 受信任位置", result.Summary);

            // 关键回归点：不得退化成任何写注册表的动作（Deferred/Trusted/NoProfile/Failed）
            Assert.DoesNotContain(result.Action, new[] { "Deferred", "Trusted", "NoProfile", "Failed" });
        }
        finally
        {
            TryDelete(root);
        }
    }

    private static void TryDelete(string dir)
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* 临时目录，删不掉不影响结论 */ }
    }
}
