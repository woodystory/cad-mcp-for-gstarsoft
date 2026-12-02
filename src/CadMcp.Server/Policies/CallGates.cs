using CadMcp.Server.Config;
using CadMcp.Server.Tools;

namespace CadMcp.Server.Policies;

/// <summary>双闸判定结果（④输出三态）</summary>
public enum GateVerdict { Pass, PolicyReadOnly, PolicySendCodeDisabled }

/// <summary>SDP §7.1.4④ — 调用期双闸（M2.0-D5）：ReadOnlyPolicy → SendCodePolicy</summary>
public static class CallGates
{
    /// <summary>双闸判定（顺序：只读闸 → 代码闸）</summary>
    public static GateVerdict Check(string toolName, DwgMcpConfig cfg)
    {
        // 闸 1：ReadOnlyPolicy——写工具（B 族）在只读模式拒
        if (cfg.ReadOnlyPolicy)
        {
            var entry = ToolDirectory.Build().FirstOrDefault(t => t.Name == toolName);
            if (entry is not null && !entry.IsReadOnly)
                return GateVerdict.PolicyReadOnly;
        }

        // 闸 2：SendCodePolicy——send_code 恒拒（v1.0 占位）
        if (toolName == "acad_send_code" || toolName.EndsWith("send_code", StringComparison.Ordinal))
            return GateVerdict.PolicySendCodeDisabled;

        return GateVerdict.Pass;
    }

    /// <summary>闸判定 → 错误码（§4.5-D.1 矩阵）</summary>
    public static string ErrorCode(GateVerdict v) => v switch
    {
        GateVerdict.PolicyReadOnly => "POLICY_READONLY",
        GateVerdict.PolicySendCodeDisabled => "POLICY_SENDCODE_DISABLED",
        _ => "PASS",
    };
}
