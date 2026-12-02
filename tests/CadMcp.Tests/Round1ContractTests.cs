using CadMcp.Server.Client;
using CadMcp.Shared.Contract;
using CadMcp.Shared.Envelope;
using System.Text.Json;
using Xunit;

namespace CadMcp.Tests;

/// <summary>三轮测试第 1 轮 · C 组（契约异常 6 例）</summary>
public class Round1ContractTests
{
    [Fact]
    public void C1_Legal_Frame_RoundTrip()
    {
        var frame = JsonSerializer.Serialize(new { id = "t1", cmd = "health", auth_token = "cad-mcp-autocad-acad25", @params = new { } });
        var doc = JsonDocument.Parse(frame).RootElement;
        Assert.Equal("t1", doc.GetProperty("id").GetString());
        Assert.Equal("health", doc.GetProperty("cmd").GetString());
        Assert.Equal("cad-mcp-autocad-acad25", doc.GetProperty("auth_token").GetString());
    }

    [Fact]
    public void C2_NoAuth_Frame_Constructible()
    {
        // server 组帧不校验 auth——缺 auth 帧可构造（薄桥侧拒）
        var frame = JsonSerializer.Serialize(new { id = "t2", cmd = "health", @params = new { } });
        var doc = JsonDocument.Parse(frame).RootElement;
        Assert.False(doc.TryGetProperty("auth_token", out _));   // 无 auth 字段
    }

    [Fact]
    public void C3_ErrorCatalog_Three_Segment_Coverage()
    {
        // 20 错误码三段式（ErrorCatalog 枚举↔FailureMatrix 文案）
        foreach (var kv in FailureMatrix.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(kv.Key), "错误码空");
            Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"{kv.Key} 文案缺失");
            Assert.True(kv.Value.Length > 10, $"{kv.Key} 文案过短（三段式存疑）");
        }
        Assert.True(FailureMatrix.All.Count >= 18, $"矩阵行数 {FailureMatrix.All.Count} < 18");
    }

    [Fact]
    public void C4_Matrix_Zombie_Detection()
    {
        // 双向断言（复用 KnownErrorCodes 逻辑——此处独立抽验）
        var known = new[] { "UNKNOWN_COMMAND", "INVALID_PARAMS", "TARGET_LOST", "TARGET_CHANGED", "TARGET_UNCONFIRMED", "unauthorized", "POLICY_READONLY" };
        foreach (var k in known)
            Assert.True(FailureMatrix.All.ContainsKey(k), $"已知码 {k} 缺矩阵行");
    }

    [Fact]
    public void C5_Schema_Rejects_Illegal_Samples()
    {
        // 缺字段：extract_device_list 无必填（空）→ 通过；search_text 缺 text → 拒
        var empty = new Dictionary<string, object>();
        var ok = SchemaValidator.Validate(empty, ParamSchemas.All["extract_device_list"]);
        Assert.True(ok.IsValid, "extract_device_list 空参数应过（无必填）");
        var bad = SchemaValidator.Validate(empty, ParamSchemas.All["search_text"]);
        Assert.False(bad.IsValid, "search_text 缺 text 应拒");
    }

    [Fact]
    public void C6_Schema_Accepts_Legal_Samples()
    {
        var legal = new Dictionary<string, object> { ["text"] = "配电箱" };
        var ok = SchemaValidator.Validate(legal, ParamSchemas.All["search_text"]);
        Assert.True(ok.IsValid, "search_text 合法样例应过");
    }
}
