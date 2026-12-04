using CadMcp.Shared.Contract;
using CadMcp.Shared.Envelope;

namespace CadMcp.Server.Tools;

/// <summary>SDP §7.1.4③ — 56 工具目录条目（v1.1 增量 create_3dface）（M2.0-D4：注册表驱动——D2 接 SDK 时映射为 McpServerTool）</summary>
public sealed class ToolDirectoryEntry
{
    public required string Name { get; init; }           // gcad_xxx（宿主可见名）
    public required string BridgeCommand { get; init; }  // xxx（薄桥命令）
    public required string Family { get; init; }         // C | B
    public required string Description { get; init; }
    public required bool IsReadOnly { get; init; }
}

/// <summary>56 工具反射挂载：注册表驱动 + 族/只读属性推导（§4.6-C 方法表）</summary>
public static class ToolDirectory
{
    private static readonly HashSet<string> BFamily = new()
    {
        "select_by_filter", "create_line", "create_line3d", "create_circle", "create_3dface", "create_arc", "create_polyline",
        "create_spline", "create_ellipse", "create_hatch", "create_text", "create_dimension",
        "create_block", "insert_block", "block_intersect", "set_layer_props", "modify_entity",
        "write_xdata", "add_group", "delete_group", "create_dwg", "create_dwg2",
        "set_entity_visibility", "resume_batch", "erase_entity", "new_doc", "create_layer", "delete_layer",
        "save_doc", "saveas_doc", "open_doc", "set_block_attr", "modify_text",
        "copy_entity", "move_entity",
        "batch_execute",
    };

    private static readonly Dictionary<string, string> Descriptions = new()
    {
        ["health"] = "连通+身份戳返回——回执含 pid/process_start_utc/active_document/fingerprint，写命令前先调用，用这些字段构造 target={protocol:1,pid,process_start_utc,selection_confirmed:true,document_id}",
        ["get_doc_info"] = "文档元信息字段齐全",
        ["list_layers"] = "层表枚举与实际层数一致",
        ["extract_device_list"] = "A1 测试图设备清单提取（v0.1 主场景）",
        ["batch_execute"] = "批量执行（真事务+三选项+删除式回退）——ops 为对象数组 [{cmd:'create_line', params:{...}}, ...]，每项含 cmd 与 params 两个键",
        ["create_line"] = "画线上屏+handle 返回",
        ["resume_batch"] = "暂停批量的用户决策恢复",
        // §9.2 A14 缺陷修（2026-12-04）：target 实为点坐标语义（M4-G3 收窄），描述必须带结构示例防 LLM 猜
        ["intersect_with"] = "块范围命中判定——block_name 的所有插入引用中 target 点落在哪个范围内；block_name=块名字符串，target=点坐标对象 {\"x\":数字,\"y\":数字}（非句柄、非文档绑定），回执 refs_found=引用总数",
        ["block_intersect"] = "块范围命中判定（intersect_with 同义）——block_name=块名，target=点坐标 {\"x\":数字,\"y\":数字}",
        ["measure_distance"] = "两点距离——p1/p2 均为 {\"x\":数字,\"y\":数字}",
        ["point_in_poly"] = "点在多边形内判定——point={\"x\":数字,\"y\":数字}，polygon=[{\"x\":…,\"y\":…}, …] 至少 3 点",
    };

    public static IReadOnlyList<ToolDirectoryEntry> Build()
    {
        return ToolCommandRegistry.All
            .Select(kv => new ToolDirectoryEntry
            {
                Name = kv.Key,
                BridgeCommand = kv.Value,
                Family = BFamily.Contains(kv.Value) ? "B" : "C",
                Description = Descriptions.TryGetValue(kv.Value, out var d) ? d : $"薄桥命令 {kv.Value}",
                IsReadOnly = !BFamily.Contains(kv.Value),
            })
            .OrderBy(e => e.Family).ThenBy(e => e.Name)
            .ToList();
    }

    /// <summary>tools/list 完整性（V2）：56 条可见</summary>
    public static bool VerifyCount(out int actual) { actual = Build().Count; return actual == 56; }
}
