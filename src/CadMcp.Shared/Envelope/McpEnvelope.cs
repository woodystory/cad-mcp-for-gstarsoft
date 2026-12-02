using System.Text.Json.Serialization;

namespace CadMcp.Shared.Envelope;

/// <summary>SDP §4.6-A — NDJSON 请求信封（schema v3 兼容）</summary>
public sealed class McpRequest
{
    /// <summary>请求 id（响应原样回带）</summary>
    [JsonPropertyName("id")] public string Id { get; set; } = "";

    /// <summary>薄桥命令名（方法表映射后）——详见 SDP §4.6-C</summary>
    [JsonPropertyName("cmd")] public string Cmd { get; set; } = "";

    /// <summary>命令参数（按命令 schema 校验——SchemaValidator）</summary>
    [JsonPropertyName("params")] public Dictionary<string, object>? Params { get; set; }

    /// <summary>鉴权 token（薄桥⑥ 比对——快速失败不进九步）</summary>
    [JsonPropertyName("auth_token")] public string AuthToken { get; set; } = "";

    /// <summary>目标图协议戳（TargetBinding.Context 载荷）——SDP §4.6-A target</summary>
    [JsonPropertyName("target")] public TargetContext? Target { get; set; }
}

/// <summary>target 协议戳载荷（{protocol:1, pid, process_start_utc, ...}）</summary>
public sealed class TargetContext
{
    [JsonPropertyName("protocol")] public int Protocol { get; set; } = 1;
    [JsonPropertyName("pid")] public int Pid { get; set; }
    [JsonPropertyName("process_start_utc")] public DateTime ProcessStartUtc { get; set; }
    [JsonPropertyName("selection_confirmed")] public bool SelectionConfirmed { get; set; }
    [JsonPropertyName("document_id")] public string DocumentId { get; set; } = "";
}

/// <summary>SDP §4.6-A — NDJSON 响应信封（含 _target 自证回执）</summary>
public sealed class McpResponse
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("result")] public Dictionary<string, object>? Result { get; set; }
    [JsonPropertyName("error")] public McpError? Error { get; set; }

    /// <summary>_target 自证回执——实际目标图指纹（防写错图，SDP §3 收编 #2）</summary>
    [JsonPropertyName("_target")] public TargetStamp? TargetStamp { get; set; }
}

/// <summary>_target 图指纹（文档名+时间戳+实体计数）</summary>
public sealed class TargetStamp
{
    [JsonPropertyName("document_name")] public string DocumentName { get; set; } = "";
    [JsonPropertyName("timestamp")] public DateTime Timestamp { get; set; }
    [JsonPropertyName("entity_count")] public int EntityCount { get; set; }
}

/// <summary>SDP §4.6-B — 错误三段式（机器码/人话/LLM 处置建议）</summary>
public sealed class McpError
{
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("recovery")] public string Recovery { get; set; } = "";

    /// <summary>⑬ diag 诊断字段（A13 内建——迁移清单 GetZ 案例教训）：错误路径携带原始值+类型，
    /// 供 LLM/开发者定位参数转换类错误。可选字段（schema v3 增量承诺：不删不改名）。</summary>
    [JsonPropertyName("diag")] public Dictionary<string, object>? Diag { get; set; }
}
