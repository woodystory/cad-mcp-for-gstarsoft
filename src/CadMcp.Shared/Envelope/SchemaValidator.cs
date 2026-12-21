using System.Text.Json;

namespace CadMcp.Shared.Envelope;

/// <summary>参数 schema 描述（每命令一份——方法表 42 条）</summary>
public sealed class ParamSchema
{
    /// <summary>必填参数名 → 类型（"number"/"string"/"boolean"/"object"/"array"）</summary>
    public required Dictionary<string, string> Required { get; init; }
    /// <summary>可选参数名 → 类型</summary>
    public Dictionary<string, string> Optional { get; init; } = new();
}

/// <summary>校验结果（McpError 承载——三段式输出）</summary>
public sealed class ValidationError
{
    public List<string> Reasons { get; init; } = new();
    public bool IsValid => Reasons.Count == 0;
}

/// <summary>SDP §4.6-D③ / M1.1-5 — SchemaValidator（四闸之一·薄桥⑦ schema 校验闸数据源）</summary>
public static class SchemaValidator
{
    /// <summary>按 schema 校验 params（缺必填/类型错→逐项原因）</summary>
    public static ValidationError Validate(Dictionary<string, object>? payload, ParamSchema schema)
    {
        var reasons = new List<string>();

        if (payload is null || payload.Count == 0)
        {
            if (schema.Required.Count > 0)
            {
                reasons.Add("params 缺失");
                return new ValidationError { Reasons = reasons };
            }
            return new ValidationError { Reasons = reasons };
        }

        foreach (var (name, type) in schema.Required)
        {
            if (!payload.TryGetValue(name, out var value))
            {
                reasons.Add($"缺少必填参数 {name}");
                continue;
            }
            if (!MatchesType(value, type))
                reasons.Add($"参数 {name} 类型应为 {type}");
        }

        foreach (var (name, type) in schema.Optional)
        {
            if (payload.TryGetValue(name, out var value) && !MatchesType(value, type))
                reasons.Add($"可选参数 {name} 类型应为 {type}");
        }

        return new ValidationError { Reasons = reasons };
    }

    /// <summary>JsonElement/object 双态类型匹配</summary>
    private static bool MatchesType(object value, string type)
    {
        if (value is JsonElement je)
            return je.ValueKind switch
            {
                JsonValueKind.Number => type == "number",
                JsonValueKind.String => type == "string",
                JsonValueKind.True or JsonValueKind.False => type == "boolean",
                JsonValueKind.Object => type == "object",
                JsonValueKind.Array => type == "array",
                _ => false,
            };
        return type switch
        {
            "number" => value is double or int or float or decimal or long,
            "string" => value is string,
            "boolean" => value is bool,
            "object" => value is Dictionary<string, object>,
            "array" => value is System.Collections.IEnumerable,
            _ => false,
        };
    }
    /// <summary>M5-#25 — 参数 schema 导出为 MCP 兼容 JSON Schema（单一事实源喂宿主——参数面零漂移）</summary>
    public static string ExportJsonSchema(ParamSchema schema)
    {
        var props = new Dictionary<string, object>();
        var required = new List<string>();
        foreach (var kv in schema.Required)
        {
            props[kv.Key] = TypeToSchema(kv.Value);
            required.Add(kv.Key);
        }
        foreach (var kv in schema.Optional)
            props[kv.Key] = TypeToSchema(kv.Value);
        var doc = new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = props,
            ["required"] = required,
            ["additionalProperties"] = false,
        };
        return System.Text.Json.JsonSerializer.Serialize(doc);
    }

    /// <summary>薄桥类型词 → JSON Schema 子 schema</summary>
    private static Dictionary<string, object> TypeToSchema(string t) => t switch
    {
        "number" => new Dictionary<string, object> { ["type"] = "number" },
        "string" => new Dictionary<string, object> { ["type"] = "string" },
        "boolean" => new Dictionary<string, object> { ["type"] = "boolean" },
        "array" => new Dictionary<string, object> { ["type"] = "array" },
        "object" => new Dictionary<string, object> { ["type"] = "object" },
        _ => new Dictionary<string, object> { ["type"] = "string" },
    };

}

/// <summary>方法表 42 条的参数 schema 注册表（M1.1-5 生成最小面——收窄版 Hatch/Dimension 收窄在 M3.1 schema 时体现）</summary>
public static class ParamSchemas
{
    /// <summary>42 命令 → schema（逐条注册——缺注册的命令视为无参数校验）</summary>
    public static IReadOnlyDictionary<string, ParamSchema> All { get; } = new Dictionary<string, ParamSchema>
    {
        // C 族（20）——只读，多为无参或轻参
        ["health"] = new() { Required = new() },
        ["get_doc_info"] = new() { Required = new() },
        ["list_layers"] = new() { Required = new() },
        ["list_blocks"] = new() { Required = new() },
        ["list_layouts"] = new() { Required = new() },
        ["list_text_styles"] = new() { Required = new() },
        ["query_entities"] = new() { Required = new(), Optional = { ["entity_type"] = "string", ["layer"] = "string", ["color_index"] = "number", ["limit"] = "number", ["with_attributes"] = "boolean" } },
        ["get_entity"] = new() { Required = new() { ["handle"] = "string" } },
        ["read_xdata"] = new() { Required = new() { ["handle"] = "string" }, Optional = { ["app"] = "string" } },
        ["read_xrecord"] = new() { Required = new() { ["handle"] = "string" } },
        ["search_text"] = new() { Required = new() { ["text"] = "string" } },
        ["extract_device_list"] = new() { Required = new(), Optional = { ["block_name"] = "string", ["frame_filter"] = "string", ["highlight"] = "boolean" } },
        ["read_dwg_offline"] = new() { Required = new() { ["path"] = "string" } },
        ["measure_distance"] = new() { Required = new() { ["p1"] = "object", ["p2"] = "object" } },
        ["intersect_with"] = new() { Required = new() { ["block_name"] = "string", ["target"] = "object" } },
        ["point_in_poly"] = new() { Required = new() { ["point"] = "object", ["polygon"] = "array" } },
        ["highlight_entities"] = new() { Required = new() { ["handles"] = "array" } },
        ["zoom_extents"] = new() { Required = new() },
        ["zoom_window"] = new() { Required = new() { ["p1"] = "object", ["p2"] = "object" } },
        ["zoom_to_entity"] = new() { Required = new() { ["handle"] = "string" } },
        ["get_block_usage_stats"] = new() { Required = new() },   // v1.1 Track1.2 增量：块引用计数表（无参全表）

        // B 族（22）——写入，参数面按方法表
        ["select_by_filter"] = new() { Required = new() { ["filter"] = "object" } },
        ["create_line"] = new() { Required = new() { ["p1"] = "object", ["p2"] = "object" }, Optional = { ["layer"] = "string" } },
        ["create_circle"] = new() { Required = new() { ["center"] = "object", ["radius"] = "number" } },
        ["create_3dface"] = new() { Required = new() { ["p1"] = "object", ["p2"] = "object", ["p3"] = "object" }, Optional = { ["p4"] = "object", ["layer"] = "string" } },   // v1.1 增量：三维面
        ["create_line3d"] = new() { Required = new() { ["p1"] = "object", ["p2"] = "object" }, Optional = { ["layer"] = "string" } },   // v1.1 增量：真三维线段
        ["create_arc"] = new() { Required = new() { ["center"] = "object", ["radius"] = "number", ["start_angle"] = "number", ["end_angle"] = "number" } },
        ["create_polyline"] = new() { Required = new() { ["points"] = "array" } },
        ["create_spline"] = new() { Required = new() { ["points"] = "array" } },
        ["create_ellipse"] = new() { Required = new() { ["center"] = "object", ["major"] = "number", ["minor"] = "number" } },
        ["create_hatch"] = new() { Required = new() { ["pattern"] = "string", ["boundary_handle"] = "string" }, Optional = { ["scale"] = "number", ["angle"] = "number" } },   // v1.0 收窄版
        ["create_text"] = new() { Required = new() { ["text"] = "string", ["position"] = "object" }, Optional = { ["height"] = "number" } },
        ["create_dimension"] = new() { Required = new() { ["p1"] = "object", ["p2"] = "object", ["dim_line_pos"] = "object" } },   // v1.0 收窄版：线性+对齐
        ["create_block"] = new() { Required = new() { ["name"] = "string", ["entities"] = "array" } },
        ["insert_block"] = new() { Required = new() { ["name"] = "string", ["position"] = "object" } },
        ["block_intersect"] = new() { Required = new() { ["block_name"] = "string", ["target"] = "object" } },
        ["set_layer_props"] = new() { Required = new() { ["name"] = "string" }, Optional = { ["color"] = "number", ["visible"] = "boolean" } },
        ["modify_entity"] = new() { Required = new() { ["handle"] = "string" }, Optional = { ["layer"] = "string", ["color_index"] = "number", ["text"] = "string", ["att_values"] = "object" } },   // 含块属性值 AttRef（B 用例主场景）
        ["write_xdata"] = new() { Required = new() { ["handle"] = "string", ["app"] = "string", ["data"] = "array" } },
        ["add_group"] = new() { Required = new() { ["name"] = "string", ["handles"] = "array" } },
        ["delete_group"] = new() { Required = new() { ["name"] = "string" } },
        ["create_dwg"] = new() { Required = new() { ["path"] = "string" } },
        ["create_dwg2"] = new() { Required = new() { ["path"] = "string", ["template"] = "string" } },
        ["erase_entity"] = new() { Required = new() { ["handle"] = "string" } },
        ["new_doc"] = new() { Required = new() { }, Optional = { ["template"] = "string" } },
        ["create_layer"] = new() { Required = new() { ["name"] = "string" }, Optional = { ["color"] = "number" } },
        ["delete_layer"] = new() { Required = new() { ["name"] = "string" } },
        ["save_doc"] = new() { Required = new() { } },
        ["saveas_doc"] = new() { Required = new() { ["path"] = "string" } },
        ["open_doc"] = new() { Required = new() { ["path"] = "string" } },
        ["set_block_attr"] = new() { Required = new() { ["handle"] = "string", ["tag"] = "string", ["value"] = "string" } },
        ["modify_text"] = new() { Required = new() { ["handle"] = "string", ["text"] = "string" } },
        ["copy_entity"] = new() { Required = new() { ["handle"] = "string", ["base"] = "object", ["target"] = "object" } },
        ["move_entity"] = new() { Required = new() { ["handle"] = "string", ["base"] = "object", ["target"] = "object" } },
        ["delete_block_definition"] = new() { Required = new() { ["block_name"] = "string" } },   // v1.1 Track1.2 增量：删块定义（写门禁）
        ["purge_drawing"] = new() { Required = new(), Optional = { ["dry_run"] = "boolean" } },   // v1.1 Track1.3 增量：白盒清理（dry_run 默认 true——快照先行）
        ["set_entity_visibility"] = new() { Required = new() { ["handles"] = "array", ["visible"] = "boolean" } },
        ["batch_execute"] = new() { Required = new() { ["ops"] = "array" } },
        ["resume_batch"] = new() { Required = new() { ["batch_id"] = "string", ["decision"] = "string" } },
    };
}
