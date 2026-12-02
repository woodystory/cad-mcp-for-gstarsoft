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
        Assert.Equal(GateVerdict.PolicyReadOnly, CallGates.Check("acad_create_line", ReadOnlyCfg));
    }

    [Fact]
    public void Read_Tool_In_ReadOnly_Mode_Passes()
    {
        Assert.Equal(GateVerdict.Pass, CallGates.Check("acad_health", ReadOnlyCfg));
        Assert.Equal(GateVerdict.Pass, CallGates.Check("acad_query_entities", ReadOnlyCfg));
    }

    [Fact]
    public void Write_Tool_In_Write_Mode_Passes()
    {
        Assert.Equal(GateVerdict.Pass, CallGates.Check("acad_create_line", WriteCfg));
    }

    [Fact]
    public void Send_Code_Always_Rejected_Even_Write_Mode()
    {
        Assert.Equal(GateVerdict.PolicySendCodeDisabled, CallGates.Check("acad_send_code", WriteCfg));
        Assert.Equal(GateVerdict.PolicySendCodeDisabled, CallGates.Check("acad_send_code", ReadOnlyCfg));
    }

    [Fact]
    public void Error_Codes_Map()
    {
        Assert.Equal("POLICY_READONLY", CallGates.ErrorCode(GateVerdict.PolicyReadOnly));
        Assert.Equal("POLICY_SENDCODE_DISABLED", CallGates.ErrorCode(GateVerdict.PolicySendCodeDisabled));
        Assert.Equal("PASS", CallGates.ErrorCode(GateVerdict.Pass));
    }
}
