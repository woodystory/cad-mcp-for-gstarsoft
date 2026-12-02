namespace CadMcp.Shared.Contract;

/// <summary>SDP §7.1.4⑦ / 契约⑤ — 42 条工具↔命令硬编码映射表（单一事实源——Bridge/Server 双侧消费）</summary>
public static class ToolCommandRegistry
{
    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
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
        ["acad_create_3dface"] = "create_3dface",   // v1.1 增量
        ["acad_create_line3d"] = "create_line3d",   // v1.1 增量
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
        ["acad_batch_execute"] = "batch_execute",
        ["acad_erase_entity"] = "erase_entity",
        ["acad_new_doc"] = "new_doc",
        ["acad_create_layer"] = "create_layer",
        ["acad_delete_layer"] = "delete_layer",
        ["acad_save_doc"] = "save_doc",
        ["acad_saveas_doc"] = "saveas_doc",
        ["acad_open_doc"] = "open_doc",
        ["acad_set_block_attr"] = "set_block_attr",
        ["acad_modify_text"] = "modify_text",
        ["acad_copy_entity"] = "copy_entity",
        ["acad_move_entity"] = "move_entity",
    };
}
