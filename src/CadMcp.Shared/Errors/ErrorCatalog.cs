using CadMcp.Shared.Errors;

namespace CadMcp.Shared.Errors;

/// <summary>SDP §4.6-B / M1.1-3 — 错误码 20 项三段式文案表（错误即文档·V9 失败处置矩阵数据源）</summary>
public static class ErrorCatalog
{
    /// <summary>三段式记录：Message（人话）+ Recovery（LLM 处置建议）</summary>
    public sealed record Entry(string Message, string Recovery);

    /// <summary>机器码 → 三段式文案（20 项——§7.3.0 登记表权威值）</summary>
    public static IReadOnlyDictionary<ErrorCode, Entry> Catalog { get; } = new Dictionary<ErrorCode, Entry>
    {
        // ── 鉴权/命令域 ──
        [ErrorCode.Unauthorized] = new("鉴权 token 不符", "读发现文件取正确 token 重试"),
        [ErrorCode.UnknownCommand] = new("命令未注册", "tools/list 核对命令名"),
        [ErrorCode.InvalidParams] = new("参数非法", "按 recovery 字段修正参数重试"),

        // ── 目标绑定域 ──
        [ErrorCode.TargetLost] = new("目标 CAD 进程已退出或 PID 被复用", "重新甄别目标（list→switch→verify）"),
        [ErrorCode.TargetChanged] = new("目标实例 generation 变化", "重新绑定后重发"),
        [ErrorCode.AmbiguousTarget] = new("多个 CAD 实例匹配", "按 id: 精确寻址"),
        [ErrorCode.TargetUnconfirmed] = new("目标未确认", "先发 health 确认"),
        [ErrorCode.DocumentChanged] = new("活动图与预期不符", "按恢复指引切换图纸后重发"),
        [ErrorCode.DocumentUnconfirmed] = new("写前活动图未验证", "先验证再写"),
        [ErrorCode.PairingRequired] = new("协议戳不匹配", "网关与插件成对升级"),
        [ErrorCode.TargetVerificationFailed] = new("探测回执核验失败", "重连或重新甄别"),

        // ── 超时/连接域 ──
        [ErrorCode.ConnectTimeout] = new("无法连接目标", "CAD 未启动？先启动 CAD"),
        [ErrorCode.ReadTimeout] = new("命令已启动执行不可取消", "查询状态后再决定重试"),
        [ErrorCode.WriteTimeout] = new("投递结果未知", "查主机状态再决定重试"),

        // ── 策略闸域 ──
        [ErrorCode.PolicyReadonly] = new("只读模式拒绝写操作", "提示用户放开只读模式"),
        [ErrorCode.PolicyLispDenied] = new("run_lisp 被安全策略硬拒", "不重试（安全红线）"),
        [ErrorCode.PolicySendcodeDisabled] = new("send_code 未使能", "不重试（安全红线）"),

        // ── 批量域 ──
        [ErrorCode.PreflightFailed] = new("批量预检拦截", "拆批或修正后重试"),
        [ErrorCode.BatchPartial] = new("用户授权后的部分完成", "按逐项 result 处理失败项"),
        [ErrorCode.ServerBusy] = new("并发已满", "稍后重试（重试安全）"),
    };

    /// <summary>组装 McpError（三段式完整输出）</summary>
    public static Shared.Envelope.McpError Build(ErrorCode code)
        => Catalog.TryGetValue(code, out var e)
            ? new Shared.Envelope.McpError { Code = code.ToString().ToUpperInvariant(), Message = e.Message, Recovery = e.Recovery }
            : new Shared.Envelope.McpError { Code = code.ToString().ToUpperInvariant(), Message = "未知错误", Recovery = "检查错误码表" };

    /// <summary>机器码（枚举→协议字符串）——unauthorized 保持 v3 小写兼容，其余 SNAKE_UPPER</summary>
    public static string WireCode(ErrorCode code)
    {
        if (code == ErrorCode.Unauthorized) return "unauthorized";   // v3 兼容小写
        var snake = System.Text.RegularExpressions.Regex.Replace(code.ToString(), "(?<!^)(?=[A-Z])", "_");
        return snake.ToUpperInvariant();
    }
}
