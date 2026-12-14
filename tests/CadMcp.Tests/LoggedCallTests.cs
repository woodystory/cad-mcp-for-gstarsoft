using CadMcp.Server.Config;
using CadMcp.Server.Orchestration;
using CadMcp.Shared.Envelope;
using CadMcp.Shared.Errors;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.0-D6 六步集成（V3）+折返（V9）——闸短路/派单/折返语义</summary>
public class LoggedCallTests
{
    private static readonly DwgMcpConfig Cfg = new() { ReadOnlyPolicy = true, SendCodeEnabled = false };

    private sealed class FakeSender : LoggedCall.ISendBoundAsync
    {
        public List<(string cmd, Dictionary<string, object> payload)> Sent { get; } = new();
        public string? ThrowOnCommand { get; set; }
        public object? Send(string bridgeCommand, Dictionary<string, object> payload)
        {
            if (ThrowOnCommand is not null && bridgeCommand == ThrowOnCommand)
                throw new InvalidOperationException($"TARGET_CHANGED: {bridgeCommand} 目标已切换");
            Sent.Add((bridgeCommand, payload));
            return new Dictionary<string, object> { ["handle"] = "2D0" };
        }
    }

    [Fact]
    public void Six_Steps_Log_Complete()
    {
        var sender = new FakeSender();
        var r = LoggedCall.Run("gcad_health", new Dictionary<string, object>(), Cfg, sender, owner: null);
        Assert.True(r.PassedGates);
        Assert.Equal(7, r.StepLog.Count);                       // 六步日志全 + provenance id 行（⑥id）
        Assert.Contains("①只读闸", r.StepLog[0]);
        Assert.Contains("⑥SendBoundAsync", r.StepLog[5]);
        Assert.Contains("⑥id: ", r.StepLog[6]);                // build provenance id 在位
        Assert.Single(sender.Sent);                             // health 派单
        Assert.Equal("health", sender.Sent[0].cmd);             // gcad_ 前缀已剥
    }

    [Fact]
    public void ReadOnly_Gate_Short_Circuits_Before_Sender()
    {
        var sender = new FakeSender();
        var r = LoggedCall.Run("gcad_create_line", new Dictionary<string, object>(), Cfg, sender, owner: null);
        Assert.False(r.PassedGates);
        Assert.Equal("POLICY_READONLY", r.GateErrorCode);
        Assert.Empty(sender.Sent);                              // 闸短路——未派单
    }

    [Fact]
    public void SendCode_Gate_Short_Circuits()
    {
        var sender = new FakeSender();
        var r = LoggedCall.Run("gcad_send_code", new Dictionary<string, object>(), Cfg, sender, owner: null);
        Assert.Equal("POLICY_SENDCODE_DISABLED", r.GateErrorCode);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public void Target_Changed_Folds_To_McpError()
    {
        var sender = new FakeSender { ThrowOnCommand = "create_line" };
        var r = LoggedCall.Run("gcad_create_line", new Dictionary<string, object>(), WriteCfg(), sender, owner: null,
            msg => new McpError { Code = "TARGET_CHANGED", Message = msg, Recovery = "重新绑定后重试" });
        Assert.NotNull(r.FoldedError);
        Assert.Equal("TARGET_CHANGED", r.FoldedError!.Code);
        Assert.Null(r.DispatchPayload);                         // 折返后无派单负载
    }

    private static DwgMcpConfig WriteCfg() => new() { ReadOnlyPolicy = false };
}
