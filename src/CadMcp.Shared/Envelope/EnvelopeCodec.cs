
namespace CadMcp.Shared.Envelope;

/// <summary>SDP §4.6-A / M1.1-2 — NDJSON 序列化器（信封往返 T1）</summary>
public static class EnvelopeCodec
{
    private static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>请求 → NDJSON 一行（UTF-8 无 BOM，\n 结尾由调用方附加）</summary>
    public static string SerializeRequest(McpRequest req)
        => System.Text.Json.JsonSerializer.Serialize(req, Options);

    /// <summary>NDJSON 一行 → 请求</summary>
    public static McpRequest? DeserializeRequest(string line)
        => System.Text.Json.JsonSerializer.Deserialize<McpRequest>(line, Options);

    /// <summary>响应 → NDJSON 一行</summary>
    public static string SerializeResponse(McpResponse resp)
        => System.Text.Json.JsonSerializer.Serialize(resp, Options);

    /// <summary>NDJSON 一行 → 响应</summary>
    public static McpResponse? DeserializeResponse(string line)
        => System.Text.Json.JsonSerializer.Deserialize<McpResponse>(line, Options);
}
