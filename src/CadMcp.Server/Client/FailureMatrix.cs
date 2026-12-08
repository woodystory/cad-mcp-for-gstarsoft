namespace CadMcp.Server.Client;

/// <summary>SDP §7.1.4⑲ / §4.5-D.1 — 失败处置矩阵（M2.2-D3）：错误码→恢复文案全表（错误即文档）</summary>
public static class FailureMatrix
{
    /// <summary>矩阵全表（§4.5-D.1 六行+AMBIGUOUS/NOT_FOUND 扩展——V9 逐行断言基线）</summary>
    public static IReadOnlyDictionary<string, string> All { get; } = new Dictionary<string, string>
    {
        ["UNKNOWN_COMMAND"] = "命令不存在——检查工具名拼写（LLM 自改参数重试）；56 工具清单见 tools/list",
        ["INVALID_PARAMS"] = "参数非法——按 tools/list 的 schema 修正后重试（LLM 自改参数）",
        ["TARGET_LOST"] = "目标 CAD 已退出——只读降级：先 gcad_health 确认实例状态，再重绑（gcad_health → 重新发起原命令）",
        ["TARGET_CHANGED"] = "目标已切换（generation 变/PID 复用）——只读降级：gcad_get_doc_info 确认当前图，重绑后重试",
        ["CONNECT_TIMEOUT"] = "管道连接超时（5s）——安全重试（未投递，无副作用）",
        ["READ_TIMEOUT"] = "读超时——若回执含 queued:true 则未启动可安全重发；否则已启动不可取消，先 gcad_health 查状态",
        ["WRITE_TIMEOUT"] = "写超时——投递状态未知，先 gcad_health 查文档状态再决策（勿盲目重发写命令）",
        ["TARGET_UNCONFIRMED"] = "绑定未确认——先验证（gcad_health）再写",
        ["DOCUMENT_UNCONFIRMED"] = "活动图未确认——先 gcad_get_doc_info 确认当前图再写",
        ["DOCUMENT_CHANGED"] = "文档已切换——预期/观察值见 error 细节，重绑后重试",
        ["AMBIGUOUS_TARGET"] = "多实例并存（同版本双实例已被单实例守卫排除——此错误只出现在跨版本双开，如 gcad26+gcad23）——按候选列表指定 pid:<N> 或 year:<YYYY>",
        ["TARGET_NOT_FOUND"] = "无运行实例——连接器组件未加载，请重启 {CAD} 初始化建立连接",
        ["SERVER_BUSY"] = "8 并发已满——稍后重试安全（无排队无抢占，第 9 并发即时拒）",
        ["EXECUTION_ERROR"] = "执行失败——文档状态已回滚（UNDO 零痕迹），检查参数后重试",
        ["POLICY_READONLY"] = "只读模式拒绝写命令——C 用例期正常行为；需要写请切换配置（readonly=false）或用只读替代",
        ["POLICY_LISP_DENIED"] = "run_lisp 被安全策略硬拒——不重试（安全红线，任何参数组合都拒）",
        ["POLICY_SENDCODE_DISABLED"] = "send_code v1.0 恒关——不重试，用结构化工具（create_* 等）替代",
        ["unauthorized"] = "鉴权 token 不符——检查配置（token 非猜测值，重试无意义）",
    };

    /// <summary>⑲ 全链：错误码 → 恢复文案（未知错误码回退通用文案）</summary>
    public static string Recovery(string errorCode)
    {
        if (!All.TryGetValue(errorCode, out var text))
            return "未知错误——先 gcad_health 查实例状态，再决策重试或重绑";

        // 文案缺陷修（2026-12-06 用户抓出）：本仓服务浩辰，原文案照抄 acad "请重启 AutoCAD"——误导排查方向。
        // 产品名按家族运行期决定，两套文案显式写（{CAD} 占位在静态字典里固化会锁死为 AutoCAD）。
        var ret = text.Contains("{CAD}")
            ? (IsGstarsoft
                ? text.Replace("{CAD} ", "浩辰 CAD ")        // "请重启 AutoCAD 初始化" → "请重启浩辰 CAD 初始化"
                : text.Replace("{CAD}", "AutoCAD"))
            : text;

        // TARGET_NOT_FOUND 追加薄桥自检状态：原实现把 BridgeStatusSuffix() 写在静态字典初始化里，
        // 那一刻 LastResult 恒为 null → 状态后缀永不出现，桥失败的真正原因（如依赖自检 DEPS BROKEN）对用户不可见。
        return errorCode == "TARGET_NOT_FOUND" ? ret + BridgeStatusSuffix() : ret;
    }

    /// <summary>家族提示（B-16 修）：由工具工厂在构造 resolver 时按 expectedHost 写入——
    /// 原实现只看 env，env 缺失时文案退回 AutoCAD、薄桥自检信息也整段丢失（与 TARGET_NOT_FOUND 同源）。</summary>
    public static string? FamilyHint { get; set; }

    private static bool IsGstarsoft =>
        string.Equals(FamilyHint, "gstarsoft", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Environment.GetEnvironmentVariable("CADMCP_FAMILY"), "gstarsoft", StringComparison.OrdinalIgnoreCase);

    /// <summary>M5-#21——薄桥自检状态附加（LastResult.Degraded 时 LLM 可见失败原因+补救）</summary>
    private static string BridgeStatusSuffix()
    {
        // 浩辰链状态在 GstarsoftBridgeBootstrap.LastStatus（原实现只读 acad 的 BridgeBootstrap.LastResult
        // → gcad 家族下恒为 null，薄桥自检信息全程丢失）
        if (IsGstarsoft)
        {
            var st = Bootstrap.GstarsoftBridgeBootstrap.LastStatus;
            return string.IsNullOrWhiteSpace(st) || st == "not-run" ? string.Empty : $"。薄桥自检：{st}";
        }

        var lr = Bootstrap.BridgeBootstrap.LastResult;
        if (lr is null || lr.Action is "Skip" or "Installed" or "Upgraded")
            return string.Empty;
        return $"。薄桥自检：{lr.Summary}";
    }
}