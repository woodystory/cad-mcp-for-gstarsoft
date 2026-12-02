using CadMcp.Shared.Contract;
using Xunit;

namespace CadMcp.Tests;

/// <summary>一致性测试②扩展（2026-11-20 用户确认）：三方对照——SDP §7.3.2 命令表（设计）↔ ToolCommandRegistry（单一事实源）↔ Bridge Handler（实现）
/// 设计文档变更忘改代码 → 此测试红。基准更新规则：改 SDP 命令表时同步更新此处名单并在 commit 注明。</summary>
public class SdpRegistryAlignmentTests
{
    /// <summary>基准：SDP §7.3.2 命令表工具名（2026-11-20 取——共 44 条（v1.1 增量 create_3dface + create_line3d））</summary>
    private static readonly string[] SdpCommandTable =
    [
        "acad_health",
        "acad_get_doc_info",
        "acad_list_layers",
        "acad_list_blocks",
        "acad_list_layouts",
        "acad_list_text_styles",
        "acad_query_entities",
        "acad_get_entity",
        "acad_read_xdata",
        "acad_read_xrecord",
        "acad_search_text",
        "acad_extract_device_list",
        "acad_read_dwg_offline",
        "acad_measure_distance",
        "acad_intersect_with",
        "acad_point_in_poly",
        "acad_select_by_filter",
        "acad_create_line",
        "acad_create_circle",
        "acad_create_3dface",   // v1.1 增量
        "acad_create_line3d",   // v1.1 增量
        "acad_create_arc",
        "acad_create_polyline",
        "acad_create_spline",
        "acad_create_ellipse",
        "acad_create_hatch",
        "acad_create_text",
        "acad_create_dimension",
        "acad_create_block",
        "acad_insert_block",
        "acad_block_intersect",
        "acad_set_layer_props",
        "acad_modify_entity",
        "acad_write_xdata",
        "acad_add_group",
        "acad_delete_group",
        "acad_create_dwg",
        "acad_create_dwg2",
        "acad_highlight_entities",
        "acad_set_entity_visibility",
        "acad_zoom_extents",
        "acad_zoom_window",
        "acad_zoom_to_entity",
        "acad_resume_batch",
        "acad_batch_execute",
        "acad_erase_entity",
        "acad_new_doc",
        "acad_create_layer",
        "acad_delete_layer",
        "acad_save_doc",
        "acad_saveas_doc",
        "acad_open_doc",
        "acad_set_block_attr",
        "acad_modify_text",
        "acad_copy_entity",
        "acad_move_entity",
    ];

    [Fact]
    public void Registry_Count_Matches_Sdp_Table()
    {
        Assert.Equal(SdpCommandTable.Length, ToolCommandRegistry.All.Count);
    }

    [Fact]
    public void Registry_Matches_Sdp_Table_Exact()
    {
        var sdp = SdpCommandTable.ToHashSet();
        var reg = ToolCommandRegistry.All.Keys.ToHashSet();
        var missingInRegistry = sdp.Except(reg).ToList();
        var extraInRegistry = reg.Except(sdp).ToList();
        Assert.True(missingInRegistry.Count == 0,
            $"SDP 命令表有而注册表缺（设计变更未同步代码？）: {string.Join(",", missingInRegistry)}");
        Assert.True(extraInRegistry.Count == 0,
            $"注册表有而 SDP 命令表缺（代码先于设计？更新 SDP）: {string.Join(",", extraInRegistry)}");
    }
}
