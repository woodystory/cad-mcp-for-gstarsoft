using GcadShell;

namespace CadMcp.Tests;

/// <summary>B-18（2026-12-06 真机）：浩辰 2025 的 health 报 "2024"——
/// 根因是 gcad2425 双版本壳按壳名硬编码返回值，不是 ACADVER/DXF 版本码映射。
/// 本组测的是修法：运行期真值优先（FileVersion 主版本 → exe 目录名 → 壳名兜底），且来源可观测。</summary>
public class ProductYearProbeTests
{
    // ── ① 主版本号映射 ────────────────────────────────────────────
    [Theory]
    [InlineData(25, "2025")]     // 浩辰/autocad 25.0.x → 2025（真机 FileVersion 25.0.0.0628）
    [InlineData(24, "2024")]
    [InlineData(23, "2023")]
    [InlineData(26, "2026")]
    [InlineData(2025, "2025")]   // 有些产品把年份直接写进主版本
    [InlineData(2020, "2020")]
    public void FromMajor_VersionLikeValues_MapToYear(int major, string expected)
        => Assert.Equal(expected, ProductYearProbe.FromMajor(major));

    [Theory]
    [InlineData(0)]      // 无 FileVersion
    [InlineData(1)]      // 1.0.0.0 占位
    [InlineData(19)]     // 2001——越界
    [InlineData(99)]     // 2099——越界（防垃圾值）
    [InlineData(255)]    // 255.255.255.255 占位
    [InlineData(2019)]   // 年份式但越界
    public void FromMajor_Garbage_ReturnsNull(int major)
        => Assert.Null(ProductYearProbe.FromMajor(major));

    // ── ② exe 目录名 ─────────────────────────────────────────────
    [Theory]
    [InlineData(@"E:\Program Files\浩辰软件\浩辰CAD2025\gcad.exe", "2025")]
    [InlineData(@"D:\GstarCAD 2026\gcad.exe", "2026")]
    [InlineData(@"C:\Gstarsoft\GstarCAD 2023\gcad.exe", "2023")]
    public void FromExePath_InstallDirWithYear_ReturnsYear(string exe, string expected)
        => Assert.Equal(expected, ProductYearProbe.FromExePath(exe));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"E:\Program Files\浩辰软件\gcad.exe")]        // 目录名无年份
    [InlineData(@"C:\Users\user20252\gcad.exe")]                // 五位数：不是年份（边界防误命中）
    public void FromExePath_NoUsableYear_ReturnsNull(string? exe)
        => Assert.Null(ProductYearProbe.FromExePath(exe));

    // ── ③ 组合：来源优先级 + 回归断言 ────────────────────────────
    [Fact]
    public void Resolve_FileVersionWins_EvenOnDualVersionShell()
    {
        // 真机原案：gcad2425 壳 + 浩辰 2025（FileVersion 25.0.0.0628）原先报 "2024"，修后必须报 2025
        var (year, source) = ProductYearProbe.Resolve(
            "gcad2425", @"E:\Program Files\浩辰软件\浩辰CAD2025\gcad.exe", 25);

        Assert.Equal("2025", year);
        Assert.Equal("file", source);
    }

    [Fact]
    public void Resolve_FallsBackToExePath_WhenFileVersionUnavailable()
    {
        var (year, source) = ProductYearProbe.Resolve(
            "gcad2425", @"E:\Program Files\浩辰软件\浩辰CAD2025\gcad.exe", 0);

        Assert.Equal("2025", year);
        Assert.Equal("path", source);
    }

    [Fact]
    public void Resolve_ShellNameIsLastResort_AndIsMarked()
    {
        // 双版本壳兜底只能给一个值——必须老实标 shell，别让调用方误以为可信
        var (year, source) = ProductYearProbe.Resolve("gcad2425", null, 0);

        Assert.Equal("2024", year);
        Assert.Equal("shell", source);
    }

    [Theory]
    [InlineData("gcad23", "2023")]
    [InlineData("gcad2425", "2024")]
    [InlineData("gcad26", "2026")]
    [InlineData("unknown-shell", "2026")]
    public void FromAssemblyName_StableMapping(string assembly, string expected)
        => Assert.Equal(expected, ProductYearProbe.FromAssemblyName(assembly));

    [Fact]
    public void ProbeCurrentProcess_DoesNotThrow_AndYieldsConsistentData()
    {
        // 探针自身绝不抛：拿不到就 (null, 0)，交给 Resolve 降级。
        // 注意测试宿主是 testhost.exe（主版本 10 之类，不是 CAD 年份）——探测到"不像年份"必须安全返回 null，
        // 这正是现场（宿主进程/异常环境）该有的行为，不是失败。
        var (exe, major) = ProductYearProbe.ProbeCurrentProcess();

        if (exe is not null) Assert.True(File.Exists(exe));
        var year = ProductYearProbe.FromMajor(major);
        if (year is not null) Assert.InRange(int.Parse(year), 2020, 2035);
    }
}
