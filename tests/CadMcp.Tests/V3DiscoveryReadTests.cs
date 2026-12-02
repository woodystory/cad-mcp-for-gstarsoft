using System.Text.Json;
using CadMcp.Bridge.Discovery;
using CadMcp.Shared.Discovery;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.2-2 v3 兼容验证+甄别读——SDP §7.1.2② 验收（TryRead 逐字段核验/非法拒）</summary>
public class V3DiscoveryReadTests : IDisposable
{
    private readonly TransportDiscovery _d = new();
    private readonly string _dir = TransportDiscovery.DiscoveryDir;

    public void Dispose()
    {
        var p = Path.Combine(_dir, "cad-mcp-autocad-88888.json");
        if (File.Exists(p)) File.Delete(p);
    }

    [Fact]
    public void TryRead_Valid_V3_File_Returns_Fields()
    {
        var path = Path.Combine(_dir, "cad-mcp-autocad-88888.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, """{"version":3,"token":"tok-v3","pid":88888,"process_start_utc":"2026-11-19T08:00:00Z","transport":"pipe","endpoint":"e"}""");
        var text = _d.TryRead(path);
        Assert.NotNull(text);
        var info = JsonSerializer.Deserialize<DiscoveryInfo>(text);
        Assert.Equal("tok-v3", info!.Token);
        Assert.Equal(88888, info.Pid);
    }

    [Fact]
    public void TryRead_Nonexistent_Returns_Null()
    {
        Assert.Null(_d.TryRead(Path.Combine(_dir, "cad-mcp-autocad-nonexist.json")));
    }

    [Fact]
    public void TryRead_Missing_Required_Field_Returns_Parseable_But_Incomplete()
    {
        // 缺 token 字段——TryRead 返回文本，甄别器（M2.1 AuthToken）按字段核验拒——此处验证数据层不炸
        // #26 同族修：写独立临时目录（真实 DiscoveryDir 与其他测试孤儿清理竞态——TryRead 接收任意路径）
        var tmpDir = Path.Combine(Path.GetTempPath(), "cad-mcp-autocad-v3test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            var path = Path.Combine(tmpDir, "cad-mcp-autocad-bad.json");
            File.WriteAllText(path, """{"version":3,"pid":1}""");
            var text = _d.TryRead(path);
            Assert.NotNull(text);
            var info = JsonSerializer.Deserialize<DiscoveryInfo>(text);
            Assert.Equal("", info!.Token);       // 缺字段 → 默认空——M2.1 甄别器按空拒
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { /* 清理尽力 */ }
        }
    }
}
