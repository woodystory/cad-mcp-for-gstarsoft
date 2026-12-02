using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>T1 信封序列化往返——SDP §7.3.1 契约①验收（M1.1-2）</summary>
public class EnvelopeRoundTripTests
{
    [Fact]
    public void Request_RoundTrip_AllFields_Equal()
    {
        var req = new McpRequest
        {
            Id = "req-001",
            Cmd = "create_line",
            Params = new() { ["x1"] = 0.0, ["y1"] = 0.0, ["x2"] = 100.0, ["y2"] = 50.0 },
            AuthToken = "tok-abc",
            Target = new TargetContext { Protocol = 1, Pid = 1234, ProcessStartUtc = DateTime.Parse("2026-11-19T08:00:00Z"), DocumentId = "doc-1" },
        };
        var line = EnvelopeCodec.SerializeRequest(req);
        Assert.Single(line.Split('\n'));                      // NDJSON：单行
        Assert.DoesNotContain("\r", line);                   // 无 CR
        Assert.StartsWith("{", line);                          // JSON 对象

        var back = EnvelopeCodec.DeserializeRequest(line)!;
        Assert.Equal(req.Id, back.Id);
        Assert.Equal(req.Cmd, back.Cmd);
        Assert.Equal(req.AuthToken, back.AuthToken);
        Assert.NotNull(back.Params);
        Assert.Equal(4, back.Params.Count);
        Assert.NotNull(back.Target);
        Assert.Equal(1, back.Target.Protocol);
        Assert.Equal(1234, back.Target.Pid);
        Assert.Equal("doc-1", back.Target.DocumentId);
    }

    [Fact]
    public void Response_RoundTrip_WithTargetStamp()
    {
        var resp = new McpResponse
        {
            Id = "req-001",
            Ok = true,
            Result = new() { ["handle"] = "2A5F" },
            TargetStamp = new TargetStamp { DocumentName = "test.dwg", Timestamp = DateTime.Parse("2026-11-19T08:00:00Z"), EntityCount = 42 },
        };
        var line = EnvelopeCodec.SerializeResponse(resp);
        var back = EnvelopeCodec.DeserializeResponse(line)!;
        Assert.True(back.Ok);
        Assert.Equal("2A5F", ((System.Text.Json.JsonElement)back.Result!["handle"]).GetString());
        Assert.Equal(42, back.TargetStamp!.EntityCount);
    }

    [Fact]
    public void Error_ThreePart_RoundTrip()
    {
        var resp = new McpResponse
        {
            Id = "req-002", Ok = false,
            Error = new McpError { Code = "TARGET_CHANGED", Message = "活动图已切换", Recovery = "list→switch→verify 后重发" },
        };
        var line = EnvelopeCodec.SerializeResponse(resp);
        var back = EnvelopeCodec.DeserializeResponse(line)!;
        Assert.False(back.Ok);
        Assert.Equal("TARGET_CHANGED", back.Error!.Code);
        Assert.Contains("switch", back.Error.Recovery);
    }
}
