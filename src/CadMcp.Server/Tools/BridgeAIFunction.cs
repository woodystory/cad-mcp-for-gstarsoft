using CadMcp.Server.Client;
using CadMcp.Server.Orchestration;
using Microsoft.Extensions.AI;
using CadMcp.Server.Config;
using CadMcp.Server.Policies;
using CadMcp.Shared.Envelope;
using System.ComponentModel;
using System.Text.Json;

namespace CadMcp.Server.Tools;

/// <summary>
/// M5-#25 — BridgeAIFunction：54 工具的动态 AIFunction 载体（1 类 × 54 实例）。
/// JsonSchema 从 SchemaValidator 导出（单一事实源——参数面与薄桥零漂移）；
/// InvokeAsync 走 LoggedCall 六步全链（只读闸/代码闸/目录单推/TARGET 折返/并发闸——M2.2 成果全复用）。
/// </summary>
public sealed class BridgeAIFunction : AIFunction
{
    /// <summary>M5-#25 会话绑定状态：health 成功后记录（document_id+pid）——写命令 target 自动注入源</summary>
    internal static (string DocumentId, int Pid)? SessionBinding;
    private readonly ToolDirectoryEntry _entry;
    private readonly DwgMcpConfig _cfg;
    private readonly Func<LoggedCall.ISendBoundAsync> _senderFactory;
    private readonly LoggedCall.TargetBindingOwner? _owner;
    private readonly string _jsonSchema;

    public BridgeAIFunction(
        ToolDirectoryEntry entry,
        DwgMcpConfig cfg,
        Func<LoggedCall.ISendBoundAsync> senderFactory,
        LoggedCall.TargetBindingOwner? owner = null)
    {
        _entry = entry;
        _cfg = cfg;
        _senderFactory = senderFactory;
        _owner = owner;
        // 参数 schema 从 SchemaValidator 导出（单一事实源）
        var schema = ParamSchemas.All.TryGetValue(entry.BridgeCommand, out var ps)
            ? ps
            : new ParamSchema { Required = new() };
        _jsonSchema = SchemaValidator.ExportJsonSchema(schema);
    }

    public override string Name => _entry.Name;
    public override string Description => _entry.Description;
    public override JsonElement JsonSchema
        => JsonSerializer.Deserialize<JsonElement>(_jsonSchema);
    public override IReadOnlyDictionary<string, object?> AdditionalProperties
        => new Dictionary<string, object?>
        {
            ["family"] = _entry.Family,
            ["readOnly"] = _entry.IsReadOnly,
            ["bridgeCommand"] = _entry.BridgeCommand,
        };

    protected override ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        // 参数字典化（AIFunctionArguments → Dictionary<string, object>——JsonElement 解包）
        var args = new Dictionary<string, object>();
        foreach (var kv in arguments)
            args[kv.Key] = kv.Value ?? new object();

        try
        {
            // 闸前置（E-05 排障修 2026-12-05）：只读/代码闸必须先于 senderFactory——
            // 原序闸在 LoggedCall.Run ①步，CAD 离线时 senderFactory 先抛 TARGET_NOT_FOUND 折返，
            // 闸被遮蔽（只读模式+无 CAD → 误报"请启动 CAD"而非"只读拒绝"）。
            // 闸语义=无条件策略判定，不依赖 CAD 在线状态。
            var gateVerdict = CallGates.Check(_entry.Name, _cfg);
            if (gateVerdict != GateVerdict.Pass)
            {
                var gateCode = CallGates.ErrorCode(gateVerdict);
                return ValueTask.FromResult<object?>(new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["error"] = new Dictionary<string, object>
                    {
                        ["code"] = gateCode,
                        ["message"] = gateCode,
                        ["recovery"] = FailureMatrix.Recovery(gateCode),
                    },
                });
            }

            LoggedCall.ISendBoundAsync sender;
            try
            {
                sender = _senderFactory();
            }
            catch (Exception ex) when (ex.Message.Contains("TARGET_NOT_FOUND"))
            {
                // #50 提示语送达——薄桥安装/信任状态直达 LLM（此前 Summary 被过滤/注入 args 双断链）。
                // 四态判定收口在 BridgeBootstrap.BuildTargetNotFoundRecovery（纯函数，可单测）；
                // Skip 稳态 + trust 异常（用户实测场景：组件早装好、CAD 后开）→ 三步全序防 SECURELOAD 拦截。
                var lr = Bootstrap.BridgeBootstrap.LastResult;
                var tr = Bootstrap.BridgeTrust.LastResult;
                var recovery = Bootstrap.BridgeBootstrap.BuildTargetNotFoundRecovery(lr, tr);
                var err = new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["error"] = new Dictionary<string, object>
                    {
                        ["code"] = "TARGET_NOT_FOUND",
                        ["message"] = ex.Message,
                        ["recovery"] = recovery,
                    },
                };
                if (tr is not null && !tr.IsOk) err["bridge_trust"] = tr.Summary;
                return ValueTask.FromResult<object?>(err);
            }

            var r = LoggedCall.Run(_entry.Name, args, _cfg, sender, owner: _owner);

            // #50 兑现 SKILL.md「health 回执中的 bridge_trust/bridge_bootstrap」——注入回执而非请求参数
            //（原实现注入 args：薄桥 HealthRead 不回显、请求先失败时整体丢弃——双重无效）
            if (_entry.BridgeCommand == "health" && r.DispatchPayload is Dictionary<string, object> receipt)
            {
                var lr = Bootstrap.BridgeBootstrap.LastResult;
                if (lr is not null && lr.Action == "Degraded")
                    receipt["bridge_bootstrap"] = lr.Summary;
                var tr = Bootstrap.BridgeTrust.LastResult;
                if (tr is not null && !tr.IsOk)
                    receipt["bridge_trust"] = tr.Summary;
            }

            // health 成功捕获会话绑定（宽容提取——payload 可能是格式化 JSON 字符串或对象）
            if (_entry.BridgeCommand == "health" && r.DispatchPayload is not null)
                try
                {
                    // DispatchPayload=Send() 返回 Dictionary——raw 键=薄桥帧原文（零转义字符串扫描）
                    if (r.DispatchPayload is Dictionary<string, object> dict &&
                        dict.TryGetValue("raw", out var rv) && rv is not null)
                    {
                        var rawStr = rv.ToString() ?? "";
                        // §9.1.2 resume 卡死修（2026-12-04）：HealthRead 返回键=active_document（g1.0 教学版改名），
                        // 本解析器只认 document_id——键名漂移导致 SessionBinding 永不建立、写命令自动注入断链。
                        // 兼容双键名（document_id 优先，active_document 兜底）
                        var keyDoc = "document_id";
                        if (rawStr.IndexOf(keyDoc, StringComparison.OrdinalIgnoreCase) < 0)
                            keyDoc = "active_document";
                        var keyPid = "pid";
                        var iDoc = rawStr.IndexOf(keyDoc, StringComparison.OrdinalIgnoreCase);
                        var iPid = rawStr.IndexOf(keyPid, StringComparison.OrdinalIgnoreCase);
                        string? documentId = null;
                        int pid = 0;
                        if (iDoc >= 0)
                        {
                            var colon = rawStr.IndexOf(':', iDoc + keyDoc.Length);
                            var q1 = rawStr.IndexOf('"', colon);
                            var q2 = rawStr.IndexOf('"', q1 + 1);
                            if (q1 >= 0 && q2 > q1) documentId = rawStr[(q1 + 1)..q2];
                            // E-02 复测修（2026-12-04 22:44）：帧原文是 JSON 文本——路径值为转义形态
                            // （反斜杠翻倍 `\\` + 中文 `\uXXXX`）。朴素扫描提取的是转义串，直接入库会与
                            // 真实 doc.Name 不等 → 守卫误拒 open_doc（TARGET_CHANGED）。补 JSON 字符串反转义。
                            if (!string.IsNullOrEmpty(documentId))
                                try { documentId = System.Text.Json.JsonDocument.Parse("\"" + documentId + "\"").RootElement.GetString(); }
                                catch { documentId = documentId.Replace("\\\\", "\\"); }
                        }
                        if (iPid >= 0)
                        {
                            var colon = rawStr.IndexOf(':', iPid + keyPid.Length);
                            var digits = "";
                            for (var k = colon + 1; k < rawStr.Length && (char.IsDigit(rawStr[k]) || rawStr[k] == ' ' || rawStr[k] == '\\'); k++)
                                if (char.IsDigit(rawStr[k])) digits += rawStr[k];
                                else if (digits.Length > 0) break;
                            _ = int.TryParse(digits, out pid);
                        }
                        if (!string.IsNullOrEmpty(documentId) && pid > 0)
                            SessionBinding = (documentId, pid);
                    }
                }
                catch { /* 捕获失败不阻塞 health 返回 */ }

            // E-02 修（2026-12-04）：open_doc/saveas_doc 成功后刷新会话绑定——AI 主动切图=合法跟随新活动图。
            // 此前 SessionBinding 只在 health 刷新：open_doc 后绑定停留旧图，写命令带旧 document_id
            // → 壳层锁内复验（App.SetRevalidate 真值守卫）拒 TARGET_CHANGED——但 AI 主动 open_doc 是合法操作，
            // 不应被自己上一条命令造成的"过期绑定"误伤。跟随刷新后：open_doc→写命令=直通新图；
            // 用户 GUI 手动切图（server 无感知）→ 绑定过期 → 守卫拒 → recovery 指引 health 重绑。语义闭环。
            else if ((_entry.BridgeCommand == "open_doc" || _entry.BridgeCommand == "saveas_doc")
                     && r.DispatchPayload is Dictionary<string, object> od
                     && BridgeAIFunction.SessionBinding is { } sb)
                try
                {
                    // open_doc 回执 data.document_id=新图全路径（壳 OpenDoc 返回）；raw 帧 JSON 双保险解析
                    string? newDoc = null;
                    if (od.TryGetValue("raw", out var orv) && orv?.ToString() is { } oraw)
                    {
                        var doc = System.Text.Json.JsonDocument.Parse(oraw).RootElement;
                        if (doc.TryGetProperty("result", out var res2) && res2.TryGetProperty("data", out var dat2)
                            && dat2.TryGetProperty("document_id", out var did2))
                            newDoc = did2.GetString();
                    }
                    if (string.IsNullOrEmpty(newDoc) && od.TryGetValue("data", out var odData)
                        && odData is Dictionary<string, object> odD
                        && odD.TryGetValue("document_id", out var didObj))
                        newDoc = didObj?.ToString();
                    if (!string.IsNullOrEmpty(newDoc))
                        SessionBinding = (newDoc, sb.Pid);
                }
                catch { /* 刷新失败不阻塞 open_doc 返回——下次 health 修正 */ }

            // 折返/闸错误 → 错误作为结果（MCP 模式：isError=false+错误 JSON——三段式文案直达 LLM）
            if (r.FoldedError is not null)
                return ValueTask.FromResult<object?>(new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["error"] = new Dictionary<string, object>
                    {
                        ["code"] = r.FoldedError.Code ?? "UNKNOWN",
                        ["message"] = r.FoldedError.Message,
                        ["recovery"] = r.FoldedError.Recovery ?? "",
                    },
                });
            if (!r.PassedGates)
                return ValueTask.FromResult<object?>(new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["error"] = new Dictionary<string, object> { ["code"] = r.GateErrorCode ?? "GATE_REJECTED", ["message"] = "请求被策略闸拒绝", ["recovery"] = "检查只读模式/命令白名单配置" },
                });

            return ValueTask.FromResult<object?>(r.DispatchPayload);
        }
        catch (Exception ex)
        {
            // 派发层意外异常 → 错误作为结果（三段式）
            return ValueTask.FromResult<object?>(new Dictionary<string, object>
            {
                ["ok"] = false,
                ["error"] = new Dictionary<string, object> { ["code"] = "EXECUTION_ERROR", ["message"] = ex.Message, ["recovery"] = "检查 CAD 运行状态与参数后重试" },
            });
        }
    }
}
