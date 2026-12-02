using CadMcp.Shared.Envelope;

namespace CadMcp.Bridge.Commands;

/// <summary>SDP §4.6-C 方法表 42 条 Handler 骨架（M1.0 生成——M2.3 C 族 / M3.1 B 族填实现）</summary>
public interface IAcadCommand
{
    string Name { get; }
    McpResponse Execute(McpRequest req);
}


/// <summary>SDP 方法表 #1 — health（C 族）：真值读取走壳 CadOps（CAD API 在壳层）——直通分支分发</summary>
public sealed class HealthCommand : IAcadCommand
{
    public string Name => "health";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("health — 直通分支分发（CadOps.HealthRead）");
}

/// <summary>SDP 方法表 #2 — get_doc_info（C 族）</summary>
public sealed class GetDocInfoCommand : IAcadCommand
{
    public string Name => "get_doc_info";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #3 — list_layers（C 族）</summary>
public sealed class ListLayersCommand : IAcadCommand
{
    public string Name => "list_layers";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #4 — list_blocks（C 族）</summary>
public sealed class ListBlocksCommand : IAcadCommand
{
    public string Name => "list_blocks";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #5 — list_layouts（C 族）</summary>
public sealed class ListLayoutsCommand : IAcadCommand
{
    public string Name => "list_layouts";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #6 — list_text_styles（C 族）</summary>
public sealed class ListTextStylesCommand : IAcadCommand
{
    public string Name => "list_text_styles";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #7 — query_entities（C 族）</summary>
public sealed class QueryEntitiesCommand : IAcadCommand
{
    public string Name => "query_entities";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #8 — get_entity（C 族）</summary>
public sealed class GetEntityCommand : IAcadCommand
{
    public string Name => "get_entity";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #9 — read_xdata（C 族）</summary>
public sealed class ReadXdataCommand : IAcadCommand
{
    public string Name => "read_xdata";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #10 — read_xrecord（C 族）</summary>
public sealed class ReadXrecordCommand : IAcadCommand
{
    public string Name => "read_xrecord";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #11 — search_text（C 族）</summary>
public sealed class SearchTextCommand : IAcadCommand
{
    public string Name => "search_text";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #12 — extract_device_list（C 族）</summary>
public sealed class ExtractDeviceListCommand : IAcadCommand
{
    public string Name => "extract_device_list";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #13 — read_dwg_offline（C 族）</summary>
public sealed class ReadDwgOfflineCommand : IAcadCommand
{
    public string Name => "read_dwg_offline";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #14 — measure_distance（C 族）</summary>
public sealed class MeasureDistanceCommand : IAcadCommand
{
    public string Name => "measure_distance";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #15 — intersect_with（C 族）</summary>
public sealed class IntersectWithCommand : IAcadCommand
{
    public string Name => "intersect_with";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #16 — point_in_poly（C 族）</summary>
public sealed class PointInPolyCommand : IAcadCommand
{
    public string Name => "point_in_poly";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #17 — highlight_entities（C 族）</summary>
public sealed class HighlightEntitiesCommand : IAcadCommand
{
    public string Name => "highlight_entities";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #18 — zoom_extents（C 族）</summary>
public sealed class ZoomExtentsCommand : IAcadCommand
{
    public string Name => "zoom_extents";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #19 — zoom_window（C 族）</summary>
public sealed class ZoomWindowCommand : IAcadCommand
{
    public string Name => "zoom_window";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #20 — zoom_to_entity（C 族）</summary>
public sealed class ZoomToEntityCommand : IAcadCommand
{
    public string Name => "zoom_to_entity";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M2.3 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #21 — select_by_filter（B 族）</summary>
public sealed class SelectByFilterCommand : IAcadCommand
{
    public string Name => "select_by_filter";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #22 — create_line（B 族）</summary>
public sealed class CreateLineCommand : IAcadCommand
{
    public string Name => "create_line";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #23 — create_circle（B 族）</summary>
public sealed class CreateCircleCommand : IAcadCommand
{
    public string Name => "create_circle";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>v1.1 增量 — create_3dface（B 族）：三维面（地形 TIN/面片）</summary>
public sealed class Create3DFaceCommand : IAcadCommand
{
    public string Name => "create_3dface";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("v1.1 — 增量：分流到壳层 CadOps 真实现");
}

/// <summary>v1.1 增量 — create_line3d（B 族）：真三维线段（x/y/z 全解析）</summary>
public sealed class CreateLine3DCommand : IAcadCommand
{
    public string Name => "create_line3d";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("v1.1 — 增量：分流到壳层 CadOps 真实现");
}

/// <summary>SDP 方法表 #24 — create_arc（B 族）</summary>
public sealed class CreateArcCommand : IAcadCommand
{
    public string Name => "create_arc";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #25 — create_polyline（B 族）</summary>
public sealed class CreatePolylineCommand : IAcadCommand
{
    public string Name => "create_polyline";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #26 — create_spline（B 族）</summary>
public sealed class CreateSplineCommand : IAcadCommand
{
    public string Name => "create_spline";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #27 — create_ellipse（B 族）</summary>
public sealed class CreateEllipseCommand : IAcadCommand
{
    public string Name => "create_ellipse";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #28 — create_hatch（B 族）</summary>
public sealed class CreateHatchCommand : IAcadCommand
{
    public string Name => "create_hatch";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #29 — create_text（B 族）</summary>
public sealed class CreateTextCommand : IAcadCommand
{
    public string Name => "create_text";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #30 — create_dimension（B 族）</summary>
public sealed class CreateDimensionCommand : IAcadCommand
{
    public string Name => "create_dimension";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #31 — create_block（B 族）</summary>
public sealed class CreateBlockCommand : IAcadCommand
{
    public string Name => "create_block";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #32 — insert_block（B 族）</summary>
public sealed class InsertBlockCommand : IAcadCommand
{
    public string Name => "insert_block";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #33 — block_intersect（B 族）</summary>
public sealed class BlockIntersectCommand : IAcadCommand
{
    public string Name => "block_intersect";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #34 — set_layer_props（B 族）</summary>
public sealed class SetLayerPropsCommand : IAcadCommand
{
    public string Name => "set_layer_props";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #35 — modify_entity（B 族）</summary>
public sealed class ModifyEntityCommand : IAcadCommand
{
    public string Name => "modify_entity";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #36 — write_xdata（B 族）</summary>
public sealed class WriteXdataCommand : IAcadCommand
{
    public string Name => "write_xdata";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #37 — add_group（B 族）</summary>
public sealed class AddGroupCommand : IAcadCommand
{
    public string Name => "add_group";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #38 — delete_group（B 族）</summary>
public sealed class DeleteGroupCommand : IAcadCommand
{
    public string Name => "delete_group";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #39 — create_dwg（B 族）</summary>
public sealed class CreateDwgCommand : IAcadCommand
{
    public string Name => "create_dwg";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #40 — create_dwg2（B 族）</summary>
public sealed class CreateDwg2Command : IAcadCommand
{
    public string Name => "create_dwg2";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #41 — set_entity_visibility（B 族）</summary>
public sealed class SetEntityVisibilityCommand : IAcadCommand
{
    public string Name => "set_entity_visibility";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #42 — resume_batch（B 族）</summary>
public sealed class ResumeBatchCommand : IAcadCommand
{
    public string Name => "resume_batch";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M3.1 — SDP §7.1.3⑱⑳");
}

/// <summary>SDP 方法表 #43-52 — 批A/B 十条（M5-#33——薄桥占位对齐 Registry；真执行在壳 CadOps）</summary>
/// <summary>M5-#24 — new_doc（薄桥占位——真执行在壳 CadOps）</summary>
public sealed class NewDocCommand : IAcadCommand
{
    public string Name => "new_doc";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}

public sealed class EraseEntityCommand : IAcadCommand
{
    public string Name => "erase_entity";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}
public sealed class CreateLayerCommand : IAcadCommand
{
    public string Name => "create_layer";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}
public sealed class DeleteLayerCommand : IAcadCommand
{
    public string Name => "delete_layer";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}
public sealed class SaveDocCommand : IAcadCommand
{
    public string Name => "save_doc";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}
public sealed class SaveAsDocCommand : IAcadCommand
{
    public string Name => "saveas_doc";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}
public sealed class OpenDocCommand : IAcadCommand
{
    public string Name => "open_doc";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}
public sealed class SetBlockAttrCommand : IAcadCommand
{
    public string Name => "set_block_attr";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}
public sealed class ModifyTextCommand : IAcadCommand
{
    public string Name => "modify_text";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}
public sealed class CopyEntityCommand : IAcadCommand
{
    public string Name => "copy_entity";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}
public sealed class MoveEntityCommand : IAcadCommand
{
    public string Name => "move_entity";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("M5 — 壳 CadOps.Execute 直通");
}