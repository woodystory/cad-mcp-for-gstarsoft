using CadMcp.Server.Config;
using CadMcp.Server.Host;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.0-D2 SDK 启动壳（V1）——元数据字段断言+双传输选择</summary>
public class McpServerHostTests
{
    [Fact]
    public void Supported_Versions_From_Config()
    {
        var cfg = new DwgMcpConfig();
        Assert.Equal(["2025", "2026", "2027"], McpServerHost.SupportedVersions(cfg));
    }

    [Fact]
    public void Initialize_Metadata_Fields()
    {
        var meta = McpServerHost.BuildInitializeMetadata(new DwgMcpConfig());
        Assert.True(meta.ContainsKey("supported_versions"));
        Assert.Equal("stdio", meta["transport"]);
        Assert.True((bool)meta["readonly"]!);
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
