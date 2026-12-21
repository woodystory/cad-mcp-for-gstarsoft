namespace CadMcp.Server.Client;

/// <summary>SDP §7.1.4⑰ / §4.5-D.1 — 动态超时分类（M2.2-D1）：读 5s / 编辑 30s / 批量线性</summary>
public enum CmdClass { Read, Edit, Batch }

/// <summary>超时查表（42 命令逐条归类——M2.2-D1 产出，呈用户过目后为准）</summary>
public static class TimeoutTable
{
    public const int ReadTimeoutMs = 5_000;
    public const int EditTimeoutMs = 30_000;

    /// <summary>命令族（M2.0 ToolDirectory 的 C/B 划分复用——B 族=写=编辑类）</summary>
    public static CmdClass ClassOf(string bridgeCommand) => bridgeCommand switch
    {
        "resume_batch" => CmdClass.Batch,                     // 批量恢复（线性：op 数 × 200ms + 30s 基线）
        "purge_drawing" => CmdClass.Batch,                    // v1.1 Track1.3：全表双符号表扫描+逐项复核删除（大图线性放大）
        "health" or "get_doc_info" or "list_layers" or "list_blocks" or "list_layouts"
        or "list_text_styles" or "query_entities" or "get_entity" or "read_xdata"
        or "read_xrecord" or "search_text" or "extract_device_list" or "read_dwg_offline"
        or "measure_distance" or "intersect_with" or "point_in_poly" or "zoom_extents"
        or "zoom_window" or "zoom_to_entity" or "highlight_entities"
        or "get_block_usage_stats"                       // v1.1 Track1.2：全表一次扫描（大图秒级，5s 足够）
            => CmdClass.Read,                                  // C 族=读（5s）
        _ => CmdClass.Edit,                                    // B 族其余=编辑（30s）
    };

    /// <summary>⑰ 查表：等待时长（批量线性 = 30s 基线 + op 数 × 200ms）</summary>
    public static int TimeoutMs(string bridgeCommand, int opCount = 1) => ClassOf(bridgeCommand) switch
    {
        CmdClass.Read => ReadTimeoutMs,
        CmdClass.Edit => EditTimeoutMs,
        CmdClass.Batch => EditTimeoutMs + opCount * 200,       // 线性放大
        _ => EditTimeoutMs,
    };
}
