using CadMcp.Server.Config;
using CadMcp.Server.Policies;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.0-D5 调用期双闸（V8）——写工具只读拒/读工具放行/send_code 恒拒</summary>
public class CallGatesTests
{
    private static readonly DwgMcpConfig ReadOnlyCfg = new() { ReadOnlyPolicy = true };
    private static readonly DwgMcpConfig WriteCfg = new() { ReadOnlyPolicy = false };

    [Fact]
    public void Write_Tool_In_ReadOnly_Mode_Rejected()
    {
        Assert.Equal(GateVerdict.PolicyReadOnly, CallGates.Check("gcad_create_line", ReadOnlyCfg));
    }

    [Fact]
    public void Read_Tool_In_ReadOnly_Mode_Passes()
    {
        Assert.Equal(GateVerdict.Pass, CallGates.Check("gcad_health", ReadOnlyCfg));
        Assert.Equal(GateVerdict.Pass, CallGates.Check("gcad_query_entities", ReadOnlyCfg));
    }

    // ── U3（v1.1 Track1.2 L2 补测）：新命令族判定——只读闸穿透回归锁 ──
    [Fact]
    public void U3_New_Commands_Family_Gate_Verdicts()
    {
        // delete_block_definition=B 族写门禁——只读模式必拒（若误归 C 族则安全闸穿透）
        Assert.Equal(GateVerdict.PolicyReadOnly, CallGates.Check("gcad_delete_block_definition", ReadOnlyCfg));
        Assert.Equal(GateVerdict.Pass, CallGates.Check("gcad_delete_block_definition", WriteCfg));
        // get_block_usage_stats=C 族只读——只读模式放行
        Assert.Equal(GateVerdict.Pass, CallGates.Check("gcad_get_block_usage_stats", ReadOnlyCfg));
    }

    [Fact]
    public void Write_Tool_In_Write_Mode_Passes()
    {
        Assert.Equal(GateVerdict.Pass, CallGates.Check("gcad_create_line", WriteCfg));
    }

    [Fact]
    public void Send_Code_Always_Rejected_Even_Write_Mode()
    {
        Assert.Equal(GateVerdict.PolicySendCodeDisabled, CallGates.Check("gcad_send_code", WriteCfg));
        Assert.Equal(GateVerdict.PolicySendCodeDisabled, CallGates.Check("gcad_send_code", ReadOnlyCfg));
    }

    [Fact]
    public void Error_Codes_Map()
    {
        Assert.Equal("POLICY_READONLY", CallGates.ErrorCode(GateVerdict.PolicyReadOnly));
        Assert.Equal("POLICY_SENDCODE_DISABLED", CallGates.ErrorCode(GateVerdict.PolicySendCodeDisabled));
        Assert.Equal("PASS", CallGates.ErrorCode(GateVerdict.Pass));
    }

    [Fact]
    public async Task Gate_Precedes_SenderFactory_ReadOnly_Offline_Still_Gate()
    {
        // E-05 排障修（2026-12-05）：闸序缺陷——原实现 senderFactory 先跑，CAD 离线抛 TARGET_NOT_FOUND
        // 提前折返，只读闸被遮蔽。修复后闸判定前置：只读模式+CAD 离线 → 写工具必须 POLICY_READONLY。
        using var cts = new CancellationTokenSource();
        var entry = CadMcp.Server.Tools.ToolDirectory.Build()
            .First(e => e.Name == "gcad_create_line");
        var cfg = new DwgMcpConfig { ReadOnlyPolicy = true };
        Func<CadMcp.Server.Orchestration.LoggedCall.ISendBoundAsync> throwingFactory = () =>
            throw new InvalidOperationException("TARGET_NOT_FOUND: 未发现 CAD 薄桥（无运行实例且无加载记录）");
        var fn = new CadMcp.Server.Tools.BridgeAIFunction(entry, cfg, throwingFactory);
        var result = await fn.InvokeAsync(new Microsoft.Extensions.AI.AIFunctionArguments(), cts.Token);
        var dict = Assert.IsType<Dictionary<string, object>>(result);
        var err = Assert.IsType<Dictionary<string, object>>(dict["error"]);
        Assert.Equal("POLICY_READONLY", err["code"]);   // 闸赢过 TARGET_NOT_FOUND——语义收口
    }
}
