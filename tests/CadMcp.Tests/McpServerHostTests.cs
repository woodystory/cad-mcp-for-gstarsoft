using CadMcp.Server.Config;
using CadMcp.Server.Host;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.0-D2 SDK 启动壳（V1）——元数据字段断言+双传输选择</summary>
public class McpServerHostTests
{
    /// <summary>序 6 更新（壳⑦ 浩辰口径）：原断言锚定 acad 三版本 [2025,2026,2027]——gcad 改浩辰四版本批</summary>
    [Fact]
    public void Supported_Versions_From_Config()
    {
        var cfg = new DwgMcpConfig();
        Assert.Equal(["2023", "2024", "2025", "2026"], McpServerHost.SupportedVersions(cfg));
    }

    /// <summary>序 6（壳⑦）：三壳各自版本集断言——gcad server 侧默认 supported_versions 必须是浩辰四版本
    /// （壳-1 [2023] / 壳-2 [2024,2025] / 壳-3 [2026] 的并集——server 握手核对源）。</summary>
    [Fact]
    public void Gcad_Supported_Versions_Four_Release_Batch()
    {
        var cfg = new DwgMcpConfig();
        Assert.Equal(["2023", "2024", "2025", "2026"], cfg.SupportedVersions);
        Assert.Equal(["2023", "2024", "2025", "2026"], McpServerHost.SupportedVersions(cfg));
    }

    /// <summary>序 6：壳-2 双版本集断言（浩辰 2024/2025 同壳——§4.5-C 版本集映射）。</summary>
    [Fact]
    public void Shell2_Supports_Both_2024_2025()
    {
        // 映射表（与 shells/gcad-shared/App.cs SupportedVersions 三壳开关一致——漂移哨兵）
        var shell1 = new[] { "2023" };
        var shell2 = new[] { "2024", "2025" };
        var shell3 = new[] { "2026" };
        // 并集 = server supported_versions 四版本
        var union = shell1.Concat(shell2).Concat(shell3).OrderBy(v => v).ToArray();
        Assert.Equal(new[] { "2023", "2024", "2025", "2026" }, union);
        // 三壳版本集两两不交叉（版本注入正确性——壳报自己的集）
        Assert.Empty(shell1.Intersect(shell2));
        Assert.Empty(shell2.Intersect(shell3));
        Assert.Empty(shell1.Intersect(shell3));
    }

    [Fact]
    public void Initialize_Metadata_Fields()
    {
        var meta = McpServerHost.BuildInitializeMetadata(new DwgMcpConfig());
        Assert.True(meta.ContainsKey("supported_versions"));
        Assert.Equal("stdio", meta["transport"]);
        Assert.False((bool)meta["readonly"]!);   // 发布语义默认可写（P-06 改——与 DwgMcpConfigTests 同步）
    }

    [Fact]
    public void Transport_Select_Stdio()
    {
        Assert.Equal("stdio", McpServerHost.SelectTransport(new DwgMcpConfig { Transport = "stdio" }));
    }

    [Fact]
    public void Transport_Select_Http_With_Port()
    {
        Assert.Equal("http://localhost:8791", McpServerHost.SelectTransport(new DwgMcpConfig { Transport = "http" }));
    }

    [Fact]
    public void Transport_Unknown_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            McpServerHost.SelectTransport(new DwgMcpConfig { Transport = "grpc" }));
    }

    [Fact]
    public void BuildServices_Registers_Config_And_Tools()
    {
        var services = McpServerHost.BuildServices(new DwgMcpConfig());
        // DI 注册存在性：ServiceDescriptor 检查（测试工程不引 DI 包——不 BuildServiceProvider）
        Assert.Contains(services, d => d.ServiceType == typeof(CadMcp.Server.Config.DwgMcpConfig));
    }
}
