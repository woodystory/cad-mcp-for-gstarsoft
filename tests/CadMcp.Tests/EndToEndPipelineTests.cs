using CadMcp.Bridge.Commands;
using CadMcp.Shared.Envelope;
using System.Text.Json;
using CadMcp.Bridge.Lifecycle;
using CadMcp.Bridge.Execution;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.6-1 端到端模拟管道断言——帧进→六步→九步→占位响应→帧出（M1.3 收发+M1.4 决策+M1.5 执行三层真接线）</summary>
public class EndToEndPipelineTests
{
    private static int _seq = 0;
    private static int _pidSeq = 50000;
    private static int _pidSeq2 = 60000;
    private static AcadApp NewApp()
    {
        var app = new AcadApp();
        app.Initialize($"tok-e2e-{System.Threading.Interlocked.Increment(ref _seq)}", fakePid: System.Threading.Interlocked.Increment(ref _seq) + 10000);   // 唯一 token=唯一管道名（防并行冲突）
        return app;
    }

    [Theory]
    [InlineData("d1", """{"id":"d1","cmd":"create_line","auth_token":"__TOK__","params":{"p1":{"x":0,"y":0},"p2":{"x":1,"y":1}},"target":{"protocol":1,"pid":__PID__,"process_start_utc":"2026-01-01T00:00:00Z","document_id":"d"}}""", "UNKNOWN_COMMAND", "未实现")]
    [InlineData("d2", """{"id":"d2","cmd":"health","auth_token":"bad"}""", "unauthorized", "")]
    [InlineData("d3", """{"id":"d3","cmd":"run_lisp","auth_token":"__TOK__"}""", "POLICY_LISP_DENIED", "")]
    [InlineData("d4", """{"id":"d4","cmd":"send_code","auth_token":"__TOK__"}""", "POLICY_SENDCODE_DISABLED", "")]
    [InlineData("d5", """{"id":"d5","cmd":"not_a_command","auth_token":"__TOK__"}""", "UNKNOWN_COMMAND", "未注册")]
    [InlineData("d8", "not-json-at-all", "INVALID_PARAMS", "")]
    [InlineData("d9", """{"id":"d9","cmd":"health","auth_token":"__TOK__"}""", "UNKNOWN_COMMAND", "未实现")]
    public void Pipeline_Nine_Scenarios_RoundTrip(string id, string frame, string expectedCode, string expectedMsgPart)
    {
        var app = NewApp();
        var tok = app.Transport.PipeName!.Replace("cad-mcp-autocad-", "");
        frame = frame.Replace("__TOK__", tok).Replace("__PID__", Environment.ProcessId.ToString());   // 注入动态 token+pid（三轮测试修复②）
        var respFrame = app.Transport.ProcessFrame(frame);      // 帧进→处理器→响应帧出
        Assert.NotNull(respFrame);
        var resp = EnvelopeCodec.DeserializeResponse(respFrame)!;   // 反序列化后断言（避开 \uXXXX 转义）
        if (id != "d8") Assert.Equal(id, resp.Id);              // d8 坏 JSON：解析失败无 id 可回带（设计行为）
        Assert.NotNull(resp.Error);
        Assert.Equal(expectedCode, resp.Error.Code);                // 错误码
        if (expectedMsgPart != "") Assert.Contains(expectedMsgPart, resp.Error.Message);
    }

    [Fact]
    public void Pipeline_Write_Without_Target()
    {
        var app = NewApp();
        var tok = app.Transport.PipeName!.Replace("cad-mcp-autocad-", "");
        var frame = """{"id":"d7","cmd":"create_line","auth_token":"__TOK__","params":{"p1":{"x":0,"y":0},"p2":{"x":1,"y":1}}}""".Replace("__TOK__", tok);
        var respFrame = app.Transport.ProcessFrame(frame);
        Assert.Contains("TARGET_UNCONFIRMED", respFrame);
    }

    [Fact]
    public void Pipeline_Invalid_Schema_Reason_Included()
    {
        var app = NewApp();
        var tok = app.Transport.PipeName!.Replace("cad-mcp-autocad-", "");
        var frame = """{"id":"d6","cmd":"create_line","auth_token":"__TOK__","params":{"p1":{"x":0,"y":0}}}""".Replace("__TOK__", tok);
        var respFrame = app.Transport.ProcessFrame(frame);
        Assert.Contains("INVALID_PARAMS", respFrame);
        Assert.Contains("p2", respFrame);                        // 逐项原因透传
    }
}
