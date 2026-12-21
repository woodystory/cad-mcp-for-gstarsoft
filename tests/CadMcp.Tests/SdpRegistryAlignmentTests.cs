using CadMcp.Shared.Contract;
using Xunit;

namespace CadMcp.Tests;

/// <summary>一致性测试②扩展（2026-11-20 用户确认）：三方对照——SDP 命令表（设计）↔ ToolCommandRegistry（单一事实源）↔ Bridge Handler（实现）
/// 设计文档变更忘改代码 → 此测试红。基准更新规则：改 SDP 命令表时同步更新此处名单并在 commit 注明。
/// 节号勘误（2026-12-20）：原注释"§7.3.2"为 acad SDP 早期结构编号（12-08 G 类断链发现项）——gcad 现行落点 =
/// SDP §4.4-F 命令表 + §4.6-C 方法表 + §8.1.0 计数登记表（权威值=池 59，v1.1 Track1.3 +purge_drawing）。</summary>
public class SdpRegistryAlignmentTests
{
    /// <summary>基准：SDP 命令表工具名（2026-12-21 取——共 59 条；11-20 初版 44 条 → Track 1.2 池 58 对齐 → Track 1.3 池 59；
    /// 增量史：v1.1 create_3dface+create_line3d（46）→ 56 池定稿 → Track 1.2 get_block_usage_stats+delete_block_definition（58）→
    /// Track 1.3 purge_drawing（59）；
    /// 机制工具 skill_list/skill_read 为 M 族独立载体不进本基准（tools/list 可见 61））</summary>
    private static readonly string[] SdpCommandTable =
    [
        "gcad_health",
        "gcad_get_doc_info",
        "gcad_list_layers",
        "gcad_list_blocks",
        "gcad_list_layouts",
        "gcad_list_text_styles",
        "gcad_query_entities",
        "gcad_get_entity",
        "gcad_read_xdata",
        "gcad_read_xrecord",
        "gcad_search_text",
        "gcad_extract_device_list",
        "gcad_read_dwg_offline",
        "gcad_measure_distance",
        "gcad_intersect_with",
        "gcad_point_in_poly",
        "gcad_select_by_filter",
        "gcad_create_line",
        "gcad_create_circle",
        "gcad_create_3dface",   // v1.1 增量
        "gcad_create_line3d",   // v1.1 增量
        "gcad_create_arc",
        "gcad_create_polyline",
        "gcad_create_spline",
        "gcad_create_ellipse",
        "gcad_create_hatch",
        "gcad_create_text",
        "gcad_create_dimension",
        "gcad_create_block",
        "gcad_insert_block",
        "gcad_block_intersect",
        "gcad_set_layer_props",
        "gcad_modify_entity",
        "gcad_write_xdata",
        "gcad_add_group",
        "gcad_delete_group",
        "gcad_create_dwg",
        "gcad_create_dwg2",
        "gcad_highlight_entities",
        "gcad_set_entity_visibility",
        "gcad_zoom_extents",
        "gcad_zoom_window",
        "gcad_zoom_to_entity",
        "gcad_resume_batch",
        "gcad_batch_execute",
        "gcad_erase_entity",
        "gcad_new_doc",
        "gcad_create_layer",
        "gcad_delete_layer",
        "gcad_save_doc",
        "gcad_saveas_doc",
        "gcad_open_doc",
        "gcad_set_block_attr",
        "gcad_modify_text",
        "gcad_copy_entity",
        "gcad_move_entity",
        "gcad_get_block_usage_stats",       // v1.1 Track1.2 增量（SDP 本体已回填 2026-12-20——1.2.5 登记步）
        "gcad_delete_block_definition",     // v1.1 Track1.2 增量（同上）
        "gcad_purge_drawing",               // v1.1 Track1.3 增量（SDP 本体回填待 1.3 登记步）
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
