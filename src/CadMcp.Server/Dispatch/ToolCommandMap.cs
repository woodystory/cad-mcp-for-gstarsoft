namespace CadMcp.Server.Dispatch;

/// <summary>SDP §4.5-C / M1.1-6 — 工具名↔命令名映射表（42 条·Server 侧硬编码·一致性测试②断言源）</summary>
public static class ToolCommandMap
{
    /// <summary>acad_ 前缀工具名 → 薄桥命令名（方法表 §4.6-C 逐条对应）</summary>
    public static IReadOnlyDictionary<string, string> Map { get; } = new Dictionary<string, string>
    {
        // C 族 20
        ["acad_health"] = "health",
        ["acad_get_doc_info"] = "get_doc_info",
        ["acad_list_layers"] = "list_layers",
        ["acad_list_blocks"] = "list_blocks",
        ["acad_list_layouts"] = "list_layouts",
        ["acad_list_text_styles"] = "list_text_styles",
        ["acad_query_entities"] = "query_entities",
        ["acad_get_entity"] = "get_entity",
        ["acad_read_xdata"] = "read_xdata",
        ["acad_read_xrecord"] = "read_xrecord",
        ["acad_search_text"] = "search_text",
        ["acad_extract_device_list"] = "extract_device_list",
        ["acad_read_dwg_offline"] = "read_dwg_offline",
        ["acad_measure_distance"] = "measure_distance",
        ["acad_intersect_with"] = "intersect_with",
        ["acad_point_in_poly"] = "point_in_poly",
        ["acad_highlight_entities"] = "highlight_entities",
        ["acad_zoom_extents"] = "zoom_extents",
        ["acad_zoom_window"] = "zoom_window",
        ["acad_zoom_to_entity"] = "zoom_to_entity",
        // B 族 22
        ["acad_select_by_filter"] = "select_by_filter",
        ["acad_create_line"] = "create_line",
        ["acad_create_circle"] = "create_circle",
        ["acad_create_arc"] = "create_arc",
        ["acad_create_polyline"] = "create_polyline",
        ["acad_create_spline"] = "create_spline",
        ["acad_create_ellipse"] = "create_ellipse",
        ["acad_create_hatch"] = "create_hatch",
        ["acad_create_text"] = "create_text",
        ["acad_create_dimension"] = "create_dimension",
        ["acad_create_block"] = "create_block",
        ["acad_insert_block"] = "insert_block",
        ["acad_block_intersect"] = "block_intersect",
        ["acad_set_layer_props"] = "set_layer_props",
        ["acad_modify_entity"] = "modify_entity",
        ["acad_write_xdata"] = "write_xdata",
        ["acad_add_group"] = "add_group",
        ["acad_delete_group"] = "delete_group",
        ["acad_create_dwg"] = "create_dwg",
        ["acad_create_dwg2"] = "create_dwg2",
        ["acad_set_entity_visibility"] = "set_entity_visibility",
        ["acad_resume_batch"] = "resume_batch",
    };

    /// <summary>映射查询（未知工具→null，LoggedCall 折返 McpException）</summary>
    public static string? CommandFor(string toolName)
        => Map.TryGetValue(toolName, out var cmd) ? cmd : null;
}
