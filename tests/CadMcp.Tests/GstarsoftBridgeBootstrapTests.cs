using System;
using System.Collections.Generic;
using System.IO;
using CadMcp.Server.Bootstrap;
using Xunit;

namespace CadMcp.Tests;

/// <summary>
/// B-13：net48 壳依赖随壳部署（2026-12-05 P-05b 真机抓出——doubaowork×浩辰 2023 装通失败）。
/// 旧实现只拷 {shell}.dll 一个文件，net48 壳缺 System.Text.Json 等 9 个 NuGet 依赖
/// → CAD 侧 Assembly.LoadFrom 抛 FileNotFoundException → 浩辰 autoload 静默吞掉
/// → 桥不进进程、discovery 无文件、MCP 报 TARGET_NOT_FOUND。
/// </summary>
public sealed class GstarsoftBridgeBootstrapTests : IDisposable
{
    private readonly string _src;
    private readonly string _deploy;

    public GstarsoftBridgeBootstrapTests()
    {
        var root = Path.Combine(Path.GetTempPath(), "gcad-b13-" + Guid.NewGuid().ToString("N"));
        _src = Path.Combine(root, "src");
        _deploy = Path.Combine(root, "deploy");
        Directory.CreateDirectory(_src);
    }

    public void Dispose()
    {
        try { Directory.Delete(Path.GetDirectoryName(_src)!, recursive: true); } catch { }
    }

    private void Touch(string dir, params string[] names)
    {
        foreach (var n in names)
            File.WriteAllBytes(Path.Combine(dir, n), new byte[] { 0x4D, 0x5A });   // MZ 头占位
    }

    [Fact]
    public void Deploy_CopiesShellAndAllNet48Dependencies()
    {
        // net48 壳真实输出形态：壳 + 9 个 NuGet 依赖
        var deps = new[]
        {
            "System.Text.Json.dll", "System.Text.Encodings.Web.dll", "System.Memory.dll",
            "System.Buffers.dll", "System.Numerics.Vectors.dll",
            "System.Runtime.CompilerServices.Unsafe.dll", "System.Threading.Tasks.Extensions.dll",
            "System.ValueTuple.dll", "Microsoft.Bcl.AsyncInterfaces.dll",
        };
        Touch(_src, "gcad23.dll");
        Touch(_src, deps);

        var failed = GstarsoftBridgeBootstrap.DeployShellAndDeps("gcad23", _src, _deploy);

        Assert.Empty(failed);
        Assert.True(File.Exists(Path.Combine(_deploy, "gcad23.dll")));
        foreach (var d in deps)
            Assert.True(File.Exists(Path.Combine(_deploy, d)), $"依赖未部署: {d}");
    }

    [Fact]
    public void Deploy_SkipsOtherShellAssemblies()
    {
        // 同目录并存三壳时必须只拷目标壳——否则 gcad26.dll 被拷进 gcad23 部署批
        Touch(_src, "gcad23.dll", "gcad2425.dll", "gcad26.dll", "System.Text.Json.dll");

        var failed = GstarsoftBridgeBootstrap.DeployShellAndDeps("gcad23", _src, _deploy);

        Assert.Empty(failed);
        Assert.True(File.Exists(Path.Combine(_deploy, "gcad23.dll")));
        Assert.False(File.Exists(Path.Combine(_deploy, "gcad2425.dll")));
        Assert.False(File.Exists(Path.Combine(_deploy, "gcad26.dll")));
        Assert.True(File.Exists(Path.Combine(_deploy, "System.Text.Json.dll")));
    }

    [Fact]
    public void Deploy_CreatesTargetDirectory_AndSkipsNonDll()
    {
        Touch(_src, "gcad23.dll", "gcad23.pdb", "System.Text.Json.dll");

        Assert.False(Directory.Exists(_deploy));
        var failed = GstarsoftBridgeBootstrap.DeployShellAndDeps("gcad23", _src, _deploy);

        Assert.Empty(failed);
        Assert.True(Directory.Exists(_deploy));
        Assert.False(File.Exists(Path.Combine(_deploy, "gcad23.pdb")), "pdb 不随部署（只拷 *.dll）");
    }

    [Fact]
    public void Deploy_Net8Shell_HasNoExtraDeps_StillCopiesShell()
    {
        // gcad26（net8）输出目录只有壳 + deps.json + pdb——部署应只拷壳，不报失败
        Touch(_src, "gcad26.dll", "gcad26.deps.json", "gcad26.pdb");

        var failed = GstarsoftBridgeBootstrap.DeployShellAndDeps("gcad26", _src, _deploy);

        Assert.Empty(failed);
        Assert.True(File.Exists(Path.Combine(_deploy, "gcad26.dll")));
        Assert.Single(Directory.GetFiles(_deploy, "*.dll"));
    }

    [Fact]
    public void FindSourceDir_PrefersRootWithCompleteNet48Deps()
    {
        // zip v1 遗留：server/shells 只有壳 DLL → 必须让位给含依赖的 shells/（否则旧形态复现）
        var bare = Path.Combine(Path.GetDirectoryName(_src)!, "server-shells");
        Directory.CreateDirectory(bare);
        Touch(bare, "gcad23.dll");
        Touch(_src, "gcad23.dll", "System.Text.Json.dll");

        var picked = GstarsoftBridgeBootstrap.FindShellSourceDir([bare, _src], "gcad23");

        Assert.Equal(_src, picked);
    }

    [Fact]
    public void FindSourceDir_FallsBackToBareRoot_WhenNoCompleteCandidate()
    {
        var bare = Path.Combine(Path.GetDirectoryName(_src)!, "bare2");
        Directory.CreateDirectory(bare);
        Touch(bare, "gcad23.dll");   // 无依赖

        var picked = GstarsoftBridgeBootstrap.FindShellSourceDir([bare], "gcad23");

        Assert.Equal(bare, picked);   // 回退：至少给出壳，不返回 null
    }

    [Fact]
    public void FindSourceDir_Net8Shell_NeedsNoExtraDeps()
    {
        Touch(_src, "gcad26.dll");

        var picked = GstarsoftBridgeBootstrap.FindShellSourceDir([_src], "gcad26");

        Assert.Equal(_src, picked);
    }

    // ── B-14（2026-12-06 真机抓出）：三壳依赖同名不同版本，必须按壳隔离 ──
    // 现象：net8 版 System.Text.Json.dll（676,648）覆盖 net48 版（644,888）→ 浩辰 24/25 启动即崩、
    // 23 报 JsonSerializer TypeInitializationException、26 正常（net8 对 net8）。

    [Fact]
    public void ShellDeployDir_IsolatesPerShell()
    {
        var d23 = GstarsoftBridgeBootstrap.ShellDeployDir("gcad23");
        var d26 = GstarsoftBridgeBootstrap.ShellDeployDir("gcad26");

        Assert.NotEqual(d23, d26);
        Assert.EndsWith("gcad23", d23);
        Assert.EndsWith("gcad26", d26);
    }

    [Fact]
    public void Deploy_CrossShellSameNamedDep_DoesNotOverwrite()
    {
        // 两壳同名依赖、不同字节 → 各进各自目录，互不覆盖（旧平铺布局下 gcad26 的会盖掉 gcad23 的）
        var src26 = Path.Combine(Path.GetDirectoryName(_src)!, "src26");
        Directory.CreateDirectory(src26);
        Touch(_src, "gcad23.dll");
        Touch(src26, "gcad26.dll");
        File.WriteAllBytes(Path.Combine(_src, "System.Text.Json.dll"), new byte[644_888]);
        File.WriteAllBytes(Path.Combine(src26, "System.Text.Json.dll"), new byte[676_648]);

        var d23 = GstarsoftBridgeBootstrap.ShellDeployDir("gcad23");
        var d26 = GstarsoftBridgeBootstrap.ShellDeployDir("gcad26");
        GstarsoftBridgeBootstrap.DeployShellAndDeps("gcad23", _src, d23);
        GstarsoftBridgeBootstrap.DeployShellAndDeps("gcad26", src26, d26);

        Assert.Equal(644_888, new FileInfo(Path.Combine(d23, "System.Text.Json.dll")).Length);
        Assert.Equal(676_648, new FileInfo(Path.Combine(d26, "System.Text.Json.dll")).Length);
        Assert.False(File.Exists(Path.Combine(d23, "gcad26.dll")));
        Assert.False(File.Exists(Path.Combine(d26, "gcad23.dll")));
    }

    [Fact]
    public void Prune_RemovesLegacyFlatShellAndDeps_KeepsServerDir()
    {
        // 旧布局：deploy\ 根下散落三壳 + 依赖，server\ 子目录
        Directory.CreateDirectory(_deploy);
        Directory.CreateDirectory(Path.Combine(_deploy, "server"));
        File.WriteAllText(Path.Combine(_deploy, "server", "CadMcp.Server.exe"), "x");
        Touch(_deploy, "gcad23.dll", "System.Text.Json.dll", "System.Memory.dll");

        var removed = GstarsoftBridgeBootstrap.PruneLegacyFlatLayout(
            _deploy, ["gcad23"], allMigrated: true);

        Assert.Contains("gcad23.dll", removed);
        Assert.Contains("System.Text.Json.dll", removed);
        Assert.False(File.Exists(Path.Combine(_deploy, "gcad23.dll")));
        Assert.False(File.Exists(Path.Combine(_deploy, "System.Text.Json.dll")));
        Assert.True(File.Exists(Path.Combine(_deploy, "server", "CadMcp.Server.exe")), "不得递归清 server\\");
    }

    [Fact]
    public void Prune_KeepsDeps_WhenPartialMigration()
    {
        // 有壳部署失败（Deferred）→ 老键可能仍指平铺文件，依赖 DLL 一律不动
        Directory.CreateDirectory(_deploy);
        Touch(_deploy, "gcad23.dll", "gcad2425.dll", "System.Text.Json.dll");

        var removed = GstarsoftBridgeBootstrap.PruneLegacyFlatLayout(
            _deploy, ["gcad23"], allMigrated: false);

        Assert.Contains("gcad23.dll", removed);                        // 已迁移壳的 dll 可删
        Assert.True(File.Exists(Path.Combine(_deploy, "gcad2425.dll")), "未迁移壳的 dll 必须保留");
        Assert.True(File.Exists(Path.Combine(_deploy, "System.Text.Json.dll")), "依赖 DLL 保留");
    }

    [Fact]
    public void FindSourceDir_PrefersVersionedSubdirOverFlat()
    {
        // v1 平铺残留 + v2 子目录并存 → 必须选 v2（平铺里的依赖是错版本）
        var flat = Path.Combine(Path.GetDirectoryName(_src)!, "flat");
        Directory.CreateDirectory(flat);
        Directory.CreateDirectory(Path.Combine(flat, "gcad23"));
        Touch(flat, "gcad23.dll", "System.Text.Json.dll");
        Touch(Path.Combine(flat, "gcad23"), "gcad23.dll", "System.Text.Json.dll");

        var picked = GstarsoftBridgeBootstrap.FindShellSourceDir([flat], "gcad23");

        Assert.Equal(Path.Combine(flat, "gcad23"), picked);
    }
}
