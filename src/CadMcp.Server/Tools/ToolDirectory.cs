using CadMcp.Shared.Contract;
using CadMcp.Shared.Envelope;

namespace CadMcp.Server.Tools;

/// <summary>SDP §7.1.4③ — 工具目录条目（v1.1 增量 create_3dface / get_block_usage_stats / delete_block_definition / purge_drawing）（M2.0-D4：注册表驱动——D2 接 SDK 时映射为 McpServerTool）</summary>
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
        "delete_block_definition",   // v1.1 Track1.2 增量：删块定义（写门禁）
        "purge_drawing",             // v1.1 Track1.3 增量：白盒清理（写门禁，dry_run 双态）
        "batch_execute",
    };

    private static readonly Dictionary<string, string> Descriptions = new()
    {
        // C 族 20 —— 描述必须含产品名（浩辰/GStarCAD）：宿主会话里模型唯一能接上的锚点。
        // 2026-12-06 实测缺陷：56 条描述里「浩辰/GStarCAD/gstar」出现 0 次，用户说
        // 「检查浩辰CAD连接状态」时模型匹配不到 gcad_health，改去查进程/COM 通道。
        // 修法：health 首句直接写用户原话式短语，其余条目统一带「浩辰」前缀。
        ["health"] = "检查浩辰 CAD 连接状态——回执含 pid/process_start_utc/active_document/acad_version/host，写命令前先调用，用这些字段构造 target={protocol:1,pid,process_start_utc,selection_confirmed:true,document_id}。注意：同版本 CAD 双实例不支持（第二实例静默跳过不提供服务）——多图操作请在同一实例内切换标签页后重新 gcad_health 刷新绑定",
        ["get_doc_info"] = "浩辰 活动文档元信息（文件名/路径/实体数）——写前确认当前图",
        ["list_layers"] = "浩辰 图层表枚举（名称/颜色/冻结状态）",
        ["list_blocks"] = "浩辰 块定义表枚举",
        ["list_layouts"] = "浩辰 布局（图纸空间标签）列表",
        ["list_text_styles"] = "浩辰 文字样式列表",
        ["query_entities"] = "浩辰 按条件查实体（图层/类型/范围/文字）→ 返回 handle 与属性；块引用自动带 block_name，with_attributes=true 再带全部块属性与坐标；entity_type 支持 DXF 名（INSERT/LWPOLYLINE/MTEXT 等）或 .NET 类名（BlockReference/Polyline/MText 等），两者等价",
        ["get_entity"] = "浩辰 按 handle 查单个实体详情",
        ["read_xdata"] = "浩辰 读扩展数据 XData（按应用名）",
        ["read_xrecord"] = "浩辰 读 XRecord 字典条目",
        ["search_text"] = "浩辰 按内容子串搜索文字/多行文字实体",
        ["extract_device_list"] = "浩辰 从布局提取设备清单（EPLAN 风格设备标号）——A1 主场景；设备清点/清单类任务首选本工具；可选 block_name=只统计指定块名，frame_filter=\"x1,y1,x2,y2\"=只统计矩形范围内（可先 get_entity 图框拿 bounds 再传入），highlight=true=提取同时选中全部设备（蓝点夹点）——清点后要高亮/缩放复核时必传，免逐个回传 handle",
        ["read_dwg_offline"] = "浩辰 离线读 DWG 文件（无需活动会话）——图层/实体摘要",
        ["measure_distance"] = "浩辰 两点距离——p1/p2 均为点对象 {\"x\":数字,\"y\":数字}",
        ["intersect_with"] = "浩辰 块范围命中判定——block_name 的所有插入引用中 target 点落在哪个范围内；block_name=块名字符串，target=点坐标对象 {\"x\":数字,\"y\":数字}（非句柄、非文档绑定），回执 refs_found=引用总数",
        ["point_in_poly"] = "浩辰 点在多边形内判定——point={\"x\":…,\"y\":…}，polygon=[{\"x\":…,\"y\":…}, …] 至少 3 点",
        ["highlight_entities"] = "浩辰 高亮实体（隐含选择集）",
        ["zoom_extents"] = "浩辰 缩放到全图范围",
        ["zoom_window"] = "浩辰 窗口缩放（两个角点）",
        ["zoom_to_entity"] = "浩辰 缩放到单个实体",
        ["get_block_usage_stats"] = "浩辰 全块定义引用计数表——每块返回 direct_refs（模型空间+布局顶层插入）与 nested_refs（被其他块定义内部引用）双计数，排除 * 匿名块与布局块；图纸清理判定：双计数为零的块才可安全删除，一次调用全表零逐块轮询；与 delete_block_definition 配套（先查后删）",
        // B 族 37 —— 写入/选择集
        ["batch_execute"] = "浩辰 批量执行（真事务+三选项+删除式回退）——ops 为对象数组 [{cmd:'create_line', params:{...}}, ...]，每项含 cmd 与 params 两个键；ops 也可含只读命令（query_entities/get_entity/list_* 等）做批量读取，只读项不产生实体变更、不参与回滚",
        ["resume_batch"] = "浩辰 暂停批量的用户决策恢复：decision = rollback | stop | skip",
        ["select_by_filter"] = "浩辰 按条件选择实体（建立选择集）",
        ["create_line"] = "浩辰 画线（p1/p2 点对象，可选 layer 指定图层）上屏+handle 返回",
        ["create_line3d"] = "浩辰 画三维线段（两个三维点）",
        ["create_circle"] = "浩辰 画圆（圆心+半径）",
        ["create_3dface"] = "浩辰 创建三维面（3 或 4 个角点）",
        ["create_arc"] = "浩辰 画弧（圆心+半径+起止角）",
        ["create_polyline"] = "浩辰 多段线（顶点数组）",
        ["create_spline"] = "浩辰 样条曲线（拟合点，三次）",
        ["create_ellipse"] = "浩辰 椭圆（圆心+长轴+比例）",
        ["create_hatch"] = "浩辰 填充（预定义图案，单个闭合边界）",
        ["create_text"] = "浩辰 单行文字 DBText",
        ["create_dimension"] = "浩辰 对齐标注（p1→p2）",
        ["create_block"] = "浩辰 创建块定义（空容器）",
        ["insert_block"] = "浩辰 在指定位置插入块参照",
        ["block_intersect"] = "浩辰 块范围命中判定（intersect_with 同义；本命令归写族需绑定）",
        ["set_block_attr"] = "浩辰 按标签设置块属性值",
        ["create_layer"] = "浩辰 新建图层（已存在则报错）",
        ["delete_layer"] = "浩辰 删除空图层——引用检查=模型空间+全部布局（与 list_layers entity_count 同口径），有实体引用必拒并回执具体计数",
        ["set_layer_props"] = "浩辰 修改图层属性（颜色/可见冻结）——visible=false 冻结该层（true 解冻），冻结层不出图不参与重生成",
        ["modify_entity"] = "浩辰 修改实体属性（图层/颜色）",
        ["modify_text"] = "浩辰 修改 DBText/MText 文字内容",
        ["copy_entity"] = "浩辰 复制实体（基点→目标点）",
        ["move_entity"] = "浩辰 移动实体（基点→目标点）",
        ["erase_entity"] = "浩辰 按 handle 删除实体",
        ["set_entity_visibility"] = "浩辰 设置实体可见性开/关",
        ["write_xdata"] = "浩辰 写扩展数据 XData",
        ["add_group"] = "浩辰 按 handle 建组",
        ["delete_group"] = "浩辰 删除命名组",
        ["create_dwg"] = "浩辰 在指定路径新建空 DWG",
        ["create_dwg2"] = "浩辰 按模板新建 DWG",
        ["new_doc"] = "浩辰 会话内新建空白文档（立即激活）",
        ["open_doc"] = "浩辰 打开文档并激活（成功后自动刷新会话绑定）",
        ["save_doc"] = "浩辰 保存当前文档",
        ["saveas_doc"] = "浩辰 另存为",
        ["delete_block_definition"] = "浩辰 按块名删除块定义（写门禁）——删除前自动复核引用计数，仍有引用（direct 或 nested 非零）必拒并回执具体计数；先调 get_block_usage_stats 确认双零再调用；删除后 CAD UNDO 可回退",
        ["purge_drawing"] = "浩辰 图纸白盒清理——一次扫描未引用块定义+空图层双符号表并删除；dry_run 默认 true 只返回快照清单零副作用，确认清单后 dry_run=false 真执行（执行时逐项复核，窗口期新增引用自动跳过）；与 get_block_usage_stats 同口径（排除匿名块/布局块/层 0）；删除后 CAD UNDO 可回退",
    };

    public static IReadOnlyList<ToolDirectoryEntry> Build()
    {
        return ToolCommandRegistry.All
            .Select(kv => new ToolDirectoryEntry
            {
                Name = kv.Key,
                BridgeCommand = kv.Value,
                Family = BFamily.Contains(kv.Value) ? "B" : "C",
                Description = Descriptions.TryGetValue(kv.Value, out var d) ? d : $"浩辰 CAD 命令 {kv.Value}",
                IsReadOnly = !BFamily.Contains(kv.Value),
            })
            .OrderBy(e => e.Family).ThenBy(e => e.Name)
            .ToList();
    }

    /// <summary>tools/list 完整性（V2）：59 条可见</summary>
    public static bool VerifyCount(out int actual) { actual = Build().Count; return actual == 59; }
}
