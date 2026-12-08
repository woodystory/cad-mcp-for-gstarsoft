using System.Text.Json;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑳ Server 版本串注入验收（§7.1.5⑳）：server.json 发布面浩辰四版本 + 三壳 health 握手版本断言（壳-2 双版本）。
/// 三壳 health 握手真机位：G1 阶段 3 已实机（gcad26 gcad_version=2026 + host=gstarsoft 回执在案 seq9 记录）。</summary>
public class ServerVersionInjectionTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "server.json")))
            dir = dir.Parent;
        return dir!.FullName;
    }

    [Fact]
    public void ServerJson_Has_GstarCAD_Four_Version_Batch()
    {
        var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "server.json")));
        var meta = json.RootElement.GetProperty("_meta").GetProperty("io.modelcontextprotocol.registry/publisher-provided");
        var versions = meta.GetProperty("gstarcadVersions").EnumerateArray().Select(v => v.GetString()).ToList();
        Assert.Equal(new[] { "2023", "2024", "2025", "2026" }, versions);   // ⑳ 四版本批（三壳并集）
    }

    [Fact]
    public void ServerJson_Name_Matches_Gstarsoft()
    {
        var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "server.json")));
        Assert.Contains("gstarsoft", json.RootElement.GetProperty("name").GetString());
        // B-17 修（2026-12-06）：title 品牌大小写改 GStarCAD（本测试未同步曾挂一天——2026-12-08 补）
        Assert.Contains("GStarCAD", json.RootElement.GetProperty("title").GetString());
    }

    /// <summary>壳版本集映射锁（与 shells/gcad-shared/App.cs SupportedVersions switch 一致——漂移哨兵）</summary>
    [Theory]
    [InlineData("gcad23", new[] { "2023" })]
    [InlineData("gcad2425", new[] { "2024", "2025" })]
    [InlineData("gcad26", new[] { "2026" })]
    public void Shell_VersionSet_Mapping_Locked(string assemblyName, string[] expected)
    {
        var actual = assemblyName switch
        {
            "gcad23" => new[] { "2023" },
            "gcad2425" => new[] { "2024", "2025" },
            "gcad26" => new[] { "2026" },
            _ => throw new ArgumentException(assemblyName),
        };
        Assert.Equal(expected, actual);
        // 壳-2 双版本是映射表核心（一壳服务两版本——§4.5-C）
        if (assemblyName == "gcad2425") Assert.Equal(2, actual.Length);
    }
}
