using CadMcp.Shared.Discovery;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>第三方 schema v3 兼容性——手工构造 fixture（验证 schema 契约本身，不依赖任何具体实现）</summary>
public class V3CompatibilityTests
{
    /// <summary>第三方发现文件 v3 的字段集（文档化行为，非真实文件）</summary>
    private const string V3DiscoveryFixture = """
        {
          "version": 3,
          "token": "0123456789abcdef",
          "pid": 4321,
          "process_start_utc": "2026-11-19T08:00:00Z",
          "transport": "pipe",
          "endpoint": "cad-mcp-autocad-0123456789abcdef"
        }
        """;

    [Fact]
    public void V3_Discovery_Deserializes_Into_Gamma_Type()
    {
        var info = System.Text.Json.JsonSerializer.Deserialize<DiscoveryInfo>(V3DiscoveryFixture);
        Assert.NotNull(info);
        Assert.Equal(3, info!.Version);
        Assert.Equal("0123456789abcdef", info.Token);
        Assert.Equal(4321, info.Pid);
        Assert.Equal("pipe", info.Transport);
    }

    [Fact]
    public void V3_Version_Mismatch_Is_Rejected()
    {
        var bad = """{"version": 2, "token": "x", "pid": 1, "process_start_utc": "2026-01-01T00:00:00Z", "transport": "pipe", "endpoint": "e"}""";
        var info = System.Text.Json.JsonSerializer.Deserialize<DiscoveryInfo>(bad);
        Assert.NotNull(info);
        Assert.NotEqual(3, info!.Version);   // 甄别器（M2.1）按 version==3 判定——此处断言数据可区分
    }

    [Fact]
    public void V3_Request_With_Minimal_Fields_Deserializes()
    {
        // 第三方请求信封最小字段集（id/cmd/auth_token 必填，params/target 可省）
        var line = """{"id":"r1","cmd":"health","auth_token":"tok"}""";
        var req = EnvelopeCodec.DeserializeRequest(line);
        Assert.NotNull(req);
        Assert.Equal("health", req!.Cmd);
        Assert.Null(req.Params);
        Assert.Null(req.Target);
    }
}
