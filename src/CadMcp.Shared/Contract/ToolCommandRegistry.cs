namespace CadMcp.Shared.Contract;

/// <summary>SDP §7.1.4⑦ / 契约⑤ — 58 条工具↔命令硬编码映射表（单一事实源——Bridge/Server 双侧消费）</summary>
public static class ToolCommandRegistry
{
    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        // C 族 20
        ["gcad_health"] = "health",
        ["gcad_get_doc_info"] = "get_doc_info",
        ["gcad_list_layers"] = "list_layers",
        ["gcad_list_blocks"] = "list_blocks",
        ["gcad_list_layouts"] = "list_layouts",
        ["gcad_list_text_styles"] = "list_text_styles",
        ["gcad_query_entities"] = "query_entities",
        ["gcad_get_entity"] = "get_entity",
        ["gcad_read_xdata"] = "read_xdata",
        ["gcad_read_xrecord"] = "read_xrecord",
        ["gcad_search_text"] = "search_text",
        ["gcad_extract_device_list"] = "extract_device_list",
        ["gcad_read_dwg_offline"] = "read_dwg_offline",
        ["gcad_measure_distance"] = "measure_distance",
        ["gcad_intersect_with"] = "intersect_with",
        ["gcad_point_in_poly"] = "point_in_poly",
        ["gcad_highlight_entities"] = "highlight_entities",
        ["gcad_zoom_extents"] = "zoom_extents",
        ["gcad_zoom_window"] = "zoom_window",
        ["gcad_zoom_to_entity"] = "zoom_to_entity",
        ["gcad_get_block_usage_stats"] = "get_block_usage_stats",   // v1.1 Track1.2 增量：块引用计数表（支腿1 审核轴）
        // B 族 37
        ["gcad_select_by_filter"] = "select_by_filter",
        ["gcad_create_line"] = "create_line",
        ["gcad_create_circle"] = "create_circle",
        ["gcad_create_3dface"] = "create_3dface",   // v1.1 增量
        ["gcad_create_line3d"] = "create_line3d",   // v1.1 增量
        ["gcad_create_arc"] = "create_arc",
        ["gcad_create_polyline"] = "create_polyline",
        ["gcad_create_spline"] = "create_spline",
        ["gcad_create_ellipse"] = "create_ellipse",
        ["gcad_create_hatch"] = "create_hatch",
        ["gcad_create_text"] = "create_text",
        ["gcad_create_dimension"] = "create_dimension",
        ["gcad_create_block"] = "create_block",
        ["gcad_insert_block"] = "insert_block",
        ["gcad_block_intersect"] = "block_intersect",
        ["gcad_set_layer_props"] = "set_layer_props",
        ["gcad_modify_entity"] = "modify_entity",
        ["gcad_write_xdata"] = "write_xdata",
        ["gcad_add_group"] = "add_group",
        ["gcad_delete_group"] = "delete_group",
        ["gcad_create_dwg"] = "create_dwg",
        ["gcad_create_dwg2"] = "create_dwg2",
        ["gcad_set_entity_visibility"] = "set_entity_visibility",
        ["gcad_resume_batch"] = "resume_batch",
        ["gcad_batch_execute"] = "batch_execute",
        ["gcad_erase_entity"] = "erase_entity",
        ["gcad_new_doc"] = "new_doc",
        ["gcad_create_layer"] = "create_layer",
        ["gcad_delete_layer"] = "delete_layer",
        ["gcad_save_doc"] = "save_doc",
        ["gcad_saveas_doc"] = "saveas_doc",
        ["gcad_open_doc"] = "open_doc",
        ["gcad_set_block_attr"] = "set_block_attr",
        ["gcad_modify_text"] = "modify_text",
        ["gcad_copy_entity"] = "copy_entity",
        ["gcad_move_entity"] = "move_entity",
        ["gcad_delete_block_definition"] = "delete_block_definition",   // v1.1 Track1.2 增量：删块定义（写门禁三重安全）
        ["gcad_purge_drawing"] = "purge_drawing",   // v1.1 Track1.3 增量：白盒清理（未引用块+空层，dry_run 双态）
    };
}
