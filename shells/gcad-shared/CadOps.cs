#if GCAD_2023_LEGACY
using GrxCAD.ApplicationServices;
using GrxCAD.Colors;
using CadColor = GrxCAD.Colors.Color;
using GrxCAD.DatabaseServices;
using GrxCAD.Geometry;
using GssoftApp = GrxCAD.ApplicationServices.Application;
#else
using Gssoft.Gscad.ApplicationServices;
using Gssoft.Gscad.Colors;
using CadColor = Gssoft.Gscad.Colors.Color;
using Gssoft.Gscad.DatabaseServices;
using Gssoft.Gscad.Geometry;
using GssoftApp = Gssoft.Gscad.ApplicationServices.Application;   // G1 真机实测修正：Core.Application 在 COM marshal 上下文返回 null（同 GcadTransactionFactory）
#endif

namespace GcadShell;

/// <summary>SDP §7.1.6 壳④ — 真 CadOp 回调（M1.7-D3）：create_line 画线（真事务内）</summary>
public static class CadOps
{

    /// <summary>#48 多版本：壳注入产品年（2023/2024/2025/2026）——App.Initialize 时赋值；未赋值兜底 2026（浩辰最新批，序 6 审查修正——acad 残留默认 2025 不在浩辰版本序列内）</summary>
    public static string ProductYear { get; set; } = "2026";

    /// <summary>B-18：产品年的取得来源——file（进程 FileVersion 主版本，最可信）/ path（exe 目录名含 20xx）/ shell（壳名兜底，双版本壳只能给一个值）。
    /// 随 health 与 get_doc_info 回执上报，现场一眼看出这个年号该不该信。</summary>
    public static string VersionSource { get; set; } = "shell";
    /// <summary>CAD 操作路由（cmd → 真实现；M2.3/M3.1 逐条补齐）</summary>
    public static object Execute(string cmd, Dictionary<string, object> p)
    {
        return cmd switch
        {
            "create_line" => CreateLine(p),
            "health" => HealthRead(p),
            "get_doc_info" => GetDocInfo(p),
            "list_layers" => ListLayers(p),
            "list_blocks" => ListBlocks(p),
            "list_layouts" => ListLayouts(p),
            "list_text_styles" => ListTextStyles(p),
            // D3/D4/D5 组逐批补
            "query_entities" => QueryEntities(p),
            "get_entity" => GetEntity(p),
            "read_xdata" => ReadXData(p),
            "read_xrecord" => ReadXRecord(p),
            "search_text" => SearchText(p),
            "highlight_entities" => HighlightEntities(p),
            "zoom_extents" => ZoomExtents(p),
            "zoom_window" => ZoomWindow(p),
            "zoom_to_entity" => ZoomToEntity(p),
            "extract_device_list" => ExtractDeviceList(p),
            "get_block_usage_stats" => GetBlockUsageStats(p),   // v1.1 Track1.2 增量：块引用计数表（支腿1 审核轴）
            "_target_stamp" => TargetStamp(p),

            "create_circle" => CreateCircle(p),
            "create_3dface" => Create3DFace(p),
            "create_line3d" => CreateLine3D(p),
            "create_arc" => CreateArc(p),
            "create_polyline" => CreatePolyline(p),
            "create_spline" => CreateSpline(p),
            "create_ellipse" => CreateEllipse(p),
            "create_hatch" => CreateHatch(p),
            "create_text" => CreateText(p),
            "create_dimension" => CreateDimension(p),
            "create_block" => CreateBlock(p),
            "insert_block" => InsertBlock(p),
            "block_intersect" => BlockIntersect(p),
            "set_layer_props" => SetLayerProps(p),
            "modify_entity" => ModifyEntity(p),
            "erase_entity" => EraseEntity(p),
            "create_layer" => CreateLayer(p),
            "delete_layer" => DeleteLayer(p),
            "delete_block_definition" => DeleteBlockDefinition(p),   // v1.1 Track1.2 增量：删块定义（写门禁三重安全）
            "purge_drawing" => PurgeDrawing(p),   // v1.1 Track1.3 增量：白盒清理（未引用块+空层，dry_run 双态）
            "save_doc" => SaveDoc(p),
            "saveas_doc" => SaveAsDoc(p),
            "open_doc" => OpenDoc(p),
            "set_block_attr" => SetBlockAttr(p),
            "modify_text" => ModifyText(p),
            "copy_entity" => CopyEntity(p),
            "move_entity" => MoveEntity(p),
            "write_xdata" => WriteXData(p),
            "add_group" => AddGroup(p),
            "delete_group" => DeleteGroup(p),
            "create_dwg" => CreateDwg(p),
            "create_dwg2" => CreateDwg(p),   // M5-#23 合并：别名转发（template 兼容）
            "new_doc" => NewDoc(p),
            "set_entity_visibility" => SetEntityVisibility(p),
            "read_dwg_offline" => ReadDwgOffline(p),
            "measure_distance" => MeasureDistance(p),
            "intersect_with" => IntersectWith(p),
            "select_by_filter" => SelectByFilter(p),
            "point_in_poly" => PointInPoly(p),
            _ => throw new NotSupportedException($"命令 {cmd} 的真实现未就绪（M3.1）"),
        };
    }

    /// <summary>收敛批项 1 — health 真值读取（身份戳——⑭对账真值源）
    /// G1 真机定案（2026-12-02 诊断插桩实证）：浩辰 DocumentManager 线程敏感——工作线程（COM 代理回调 tid≠mainTid）
    /// 双入口（Application/Core.Application）均取 null；主线程直取正常（门B P2）。
    /// health 改纯进程级信息（文档无关），文档维度交由主线程调度器（序 19 ⑫）后的 document 命令族——health 语义=连通+身份，符合 G1 验收。</summary>
    private static object HealthRead(Dictionary<string, object> p)
    {
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        object? doc = null;
        try { doc = GssoftApp.DocumentManager?.MdiActiveDocument; } catch { }
        // §9.1.0 P-06 缺陷③修（2026-12-03）：宿主 LLM 构造 target 的材料必须齐——
        // ①process_start_utc（TargetStamp 协议字段）②活动图名+指纹（绑定确认材料）
        // 反射取值（双世系通用——GrxCAD/Gssoft 类型不同名，dynamic 又缺 net48 CSharp binder）
        string? docName = null;
        int fingerprint = 0;
        if (doc is not null)
        {
            docName = doc.GetType().GetProperty("Name")?.GetValue(doc) as string;
            var db = doc.GetType().GetProperty("Database")?.GetValue(doc);
            if (db is not null)
            {
                var ec = db.GetType().GetProperty("EntityCount")?.GetValue(db);
                if (ec is int i) fingerprint = i;
            }
        }
        if (string.IsNullOrWhiteSpace(docName)) docName = null;
        return new Dictionary<string, object>
        {
            ["ok"] = true,
            ["pid"] = proc.Id,
            ["process_start_utc"] = proc.StartTime.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"),
            ["main_thread_id"] = CadMcp.Bridge.Execution.GcadTransactionFactory.MainThreadId,
            ["callback_thread_id"] = Environment.CurrentManagedThreadId,
            ["acad_version"] = ProductYear,   // #48：如实报壳版本（B-18：运行期真值，非壳常量）
            ["gcad_version"] = ProductYear,   // B-18：与 discovery 的 gcad_version 同名字段对齐——避免 LLM 把 acad_ 前缀误读成 AutoCAD
            ["version_source"] = VersionSource,   // file / path / shell（shell=双版本壳兜底，能区分不出 24/25）
            ["host"] = "gstarsoft",
            ["active_document"] = docName,
            ["fingerprint"] = fingerprint,   // 图指纹（实体计数口径——与 get_doc_info 一致）
        };
    }

    private static object CreateLine(Dictionary<string, object> p)
    {
        var x1 = GetDouble(p, "p1", "x");
        var y1 = GetDouble(p, "p1", "y");
        var x2 = GetDouble(p, "p2", "x");
        var y2 = GetDouble(p, "p2", "y");

        CadMcp.Bridge.Transport.LoopLog.Write("CadOps: 取文档");
        var doc = GssoftApp.DocumentManager.MdiActiveDocument
                  ?? throw new InvalidOperationException("无活动文档");
        CadMcp.Bridge.Transport.LoopLog.Write("CadOps: TopTransaction 检查");
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction
                 ?? throw new InvalidOperationException("无活动事务——画线必须在事务内");
        CadMcp.Bridge.Transport.LoopLog.Write("CadOps: 构造 Line");

        var line = new Line(new Point3d(x1, y1, 0), new Point3d(x2, y2, 0));
        // v1.1 走查补齐（2026-12-19）：layer 可选参数——与 create_line3d 对齐（L2 分布测试曾被迫绕 3D 变体）
        if (p.TryGetValue("layer", out var lv))
        {
            var layerName = lv is System.Text.Json.JsonElement jeL ? jeL.GetString() : lv?.ToString();
            if (!string.IsNullOrWhiteSpace(layerName)) line.Layer = layerName;
        }
        CadMcp.Bridge.Transport.LoopLog.Write("CadOps: BlockTable");
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        CadMcp.Bridge.Transport.LoopLog.Write("CadOps: ModelSpace");
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
        CadMcp.Bridge.Transport.LoopLog.Write("CadOps: AppendEntity");
        var id = ms.AppendEntity(line);
        CadMcp.Bridge.Transport.LoopLog.Write("CadOps: AddNewlyCreatedDBObject");
        tr.AddNewlyCreatedDBObject(line, true);
        CadMcp.Bridge.Transport.LoopLog.Write("CadOps: 完成");
        // D-3 实测注入点：force_fail=true → 事务内异常 → 触发 Rollback（验证 UNDO 零痕迹）
        if (p.TryGetValue("force_fail", out var ff) && ((System.Text.Json.JsonElement)ff).GetBoolean())
        {
            CadMcp.Bridge.Transport.LoopLog.Write("CadOps: force_fail 触发——事务内抛异常");
            throw new InvalidOperationException("D-3 测试注入：事务内失败");
        }

        return new Dictionary<string, object>
        {
            ["handle"] = line.Handle.ToString(),
            ["entity"] = "Line",
        };
    }

    /// <summary>嵌套取值：params.point.x——JsonElement/Dictionary 双态兼容</summary>
    private static double GetDouble(Dictionary<string, object> p, string key)
    {
        if (!p.TryGetValue(key, out var v)) throw new ArgumentException($"缺少参数 {key}");
        if (v is System.Text.Json.JsonElement je) return je.GetDouble();
        return Convert.ToDouble(v);
    }

    private static double GetDouble(Dictionary<string, object> p, string outer, string inner)
    {
        if (!p.TryGetValue(outer, out var v)) throw new ArgumentException($"缺少参数 {outer}");
        if (v is System.Text.Json.JsonElement je)
        {
            if (je.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                // §9.2 A14 缺陷修（2026-12-04）：缺内层键报键名+期望结构（原 GetProperty 直接抛 KeyNotFound 零线索）
                if (!je.TryGetProperty(inner, out var innerVal))
                    throw new ArgumentException($"参数 {outer}.{inner} 缺失——期望 {{\"{outer}\":{{\"x\":数字,\"y\":数字}}}}，实际收到: {je}");
                return innerVal.GetDouble();
            }
            return je.GetDouble();
        }
        if (v is Dictionary<string, object> d && d.TryGetValue(inner, out var inner2))
            return Convert.ToDouble(inner2);
        throw new ArgumentException($"参数 {outer}.{inner} 类型异常");
    }

// ==================== M2.3 CadQueryService 核心（事务内遍历+四维过滤+limit 钳制） ====================

private static List<ObjectId> TraverseModelSpace(Transaction tr, Database db,
    string? layerFilter, string? typeFilter, string? spaceFilter, int limit)
{
    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
    var ids = new List<ObjectId>();
    foreach (ObjectId id in ms)
    {
        if (ids.Count >= limit) break;                        // limit 钳制（爆预算防护）
        var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
        if (layerFilter is not null && !ent.Layer.Equals(layerFilter, StringComparison.OrdinalIgnoreCase)) continue;
        if (typeFilter is not null && !ent.GetType().Name.Equals(typeFilter, StringComparison.OrdinalIgnoreCase)) continue;
        ids.Add(id);
    }
    return ids;
}

private static Dictionary<string, object> EntitySummary(Transaction tr, Entity ent)
{
    // U1 修正（23:41）：GeometricExtents getter 抛 eInvalidExtents（非 null）——try 包裹
    (double, double)? min = null, max = null;
    try { min = (ent.GeometricExtents.MinPoint.X, ent.GeometricExtents.MinPoint.Y); max = (ent.GeometricExtents.MaxPoint.X, ent.GeometricExtents.MaxPoint.Y); }
    catch { /* 无边界实体——bounds 置 null */ }
    var s = new Dictionary<string, object>
    {
        ["handle"] = ent.Handle.ToString(),
        ["color"] = ent.Color.ColorIndex,
        ["type"] = ent.GetType().Name,
        ["layer"] = ent.Layer,
        ["space"] = ent.OwnerId.IsNull ? "?" : (tr.GetObject(ent.OwnerId, OpenMode.ForRead) is BlockTableRecord b ? (b.Name == "*Model_Space" ? "model" : b.Name) : "?"),
        ["bounds_min"] = min is null ? null! : new Dictionary<string, object> { ["x"] = min.Value.Item1, ["y"] = min.Value.Item2 },
        ["bounds_max"] = max is null ? null! : new Dictionary<string, object> { ["x"] = max.Value.Item1, ["y"] = max.Value.Item2 },
    };
    return s;
}

// v1.0.1 候选·A（2026-12-08）：块引用回执增密——query_entities 对 BlockReference 附 block_name（可选 with_attributes 带全量属性）。
// 缘起：2026-12-08 用户实测"13 分钟清点"复盘——EntitySummary 统一六字段，94 个块引用全是匿名 handle，
// 模型被迫逐实体 get_entity（27 次调用）。读块名仅一次 BlockTableRecord 查表——零成本消除两批采样+批间推理。
// 向后兼容：只加字段不改字段；get_entity 的同款构造（L387 一带）已在生产验证。
private static Dictionary<string, object> BlockRefEnrich(Transaction tr, Dictionary<string, object> s, BlockReference br, bool withAttributes)
{
    s["block_name"] = (tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord)?.Name ?? "";
    if (withAttributes)
    {
        var attrs = new Dictionary<string, object>();
        var attrCol = br.AttributeCollection;
        if (attrCol is not null)
            foreach (ObjectId aid in attrCol)
                if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference at)
                    attrs[at.Tag] = at.TextString ?? "";
        s["attributes"] = attrs;
        s["position"] = new Dictionary<string, object> { ["x"] = br.Position.X, ["y"] = br.Position.Y };
    }
    return s;
}

// ==================== D2 元数据族 ====================

private static object GetDocInfo(Dictionary<string, object> p)
{
    // §9.1.0 P 链缺陷①修（2026-12-03）：MdiActiveDocument 可能为 null（启动期/多文档切换瞬间）+ 未保存新建文档 Name 可能异常——防御式返回
    var doc = GssoftApp.DocumentManager?.MdiActiveDocument;
    if (doc is null)
        return new Dictionary<string, object>
        {
            ["name"] = null,
            ["error_hint"] = "no active document (浩辰启动期或文档切换瞬间)——稍后重试或先新建/打开文档",
        };
    var db = doc.Database;
    var docName = doc.Name;
    if (string.IsNullOrWhiteSpace(docName)) docName = "Drawing1.dwg (unsaved)";
    return new Dictionary<string, object>
    {
        ["name"] = docName,
        ["path"] = "(见 name)",
        ["acad_version"] = ProductYear,   // #48：如实报壳版本（B-18：运行期真值）
        ["gcad_version"] = ProductYear,   // B-18：与 health / discovery 同名字段对齐
        ["version_source"] = VersionSource,
        ["extmin"] = new Dictionary<string, object> { ["x"] = db.Extmin.X, ["y"] = db.Extmin.Y },
        ["extmax"] = new Dictionary<string, object> { ["x"] = db.Extmax.X, ["y"] = db.Extmax.Y },
        // v1.1 Track1.2 增密③：entity_count（模型空间实体总数）——瘦身前后不变验证。
        // 防御：无事务上下文（resume_batch 暂停态 M5-#41 复用本命令做 DOCUMENT_CHANGED 检查——
        // 暂停时无 TopTransaction）置 null 不 throw——name 等既有字段照常返回，M5-#41 语义不破。
        ["entity_count"] = SafeModelSpaceCount(db),
    };
}

/// <summary>增密③辅助：模型空间计数——无事务/无文档时返 null（增密字段失败不拖垮主回执）</summary>
private static object? SafeModelSpaceCount(Database db)
{
    try
    {
        var tr = db.TransactionManager.TopTransaction;
        if (tr is null) return null;   // 暂停态/事务外——如实 null
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        return ms.Cast<ObjectId>().Count();   // 口径与 _target_stamp entity_count 对齐（TargetStamp L722）
    }
    catch { return null; }
}

private static object ListLayers(Dictionary<string, object> p)
{
    var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
    var db = doc.Database;
    var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
    // v1.1 Track1.2 增密①：entity_count（每层实体数）——支腿1 图层审核判定"空层可删/满层需清"。
    // 口径=模型空间+全部布局全量实体（与 get_block_usage_stats direct 口径一致）；O(L+N) 一趟分组。
    var perLayer = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    var btAll = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
    foreach (ObjectId btrId in btAll)
    {
        var host = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
        if (!host.IsLayout) continue;
        foreach (ObjectId entId in host)
        {
            if (tr.GetObject(entId, OpenMode.ForRead) is not Entity ent) continue;
            var k = ent.Layer;
            perLayer[k] = perLayer.TryGetValue(k, out var c) ? c + 1 : 1;
        }
    }
    var layers = new List<Dictionary<string, object>>();
    foreach (ObjectId id in lt)
    {
        var ltr = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
        layers.Add(new Dictionary<string, object>
        {
            ["name"] = ltr.Name,
            ["is_frozen"] = ltr.IsFrozen,
            ["color"] = ltr.Color.ColorIndex.ToString(),
            ["entity_count"] = perLayer.TryGetValue(ltr.Name, out var n) ? n : 0,
        });
    }
    return new Dictionary<string, object> { ["layers"] = layers, ["count"] = layers.Count };
}

private static object ListBlocks(Dictionary<string, object> p)
{
    var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
    var db = doc.Database;
    var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
    var blocks = new List<string>();
    foreach (ObjectId id in bt)
    {
        var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
        if (!btr.Name.StartsWith("*")) blocks.Add(btr.Name);   // 匿名块过滤
    }
    return new Dictionary<string, object> { ["blocks"] = blocks, ["count"] = blocks.Count };
}

// v1.1 Track1.2（2026-12-18）：块引用计数表——支腿1"清理瘦身"审核轴核心工具。
// 缘起：list_blocks 只报名单不报引用，AI 判定块可否删除需逐块 intersect_with 轮询（13 分钟清点教训同款）。
// 双计数口径：direct=模型空间+全部布局的顶层 INSERT；nested=被其他块定义内部引用（宿主≠自身，防自引用）。
// 排除：* 匿名块（对齐 ListBlocks L319 过滤）+ 布局块（IsLayout——非用户块不可删）。
// CountBlockRefs 独立成法：delete_block_definition 删除前复核复用同一口径（不信任调用方传参）。
private static object GetBlockUsageStats(Dictionary<string, object> p)
{
    var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
    var db = doc.Database;
    var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
    // v1.1 热修（2026-12-22）：单遍引用索引 O(N)——原逐块双计数 O(N×M) 在千块图 30s 必超时
    var idx = BuildRefIndex(tr, db);
    var stats = new List<Dictionary<string, object>>();
    foreach (ObjectId id in bt)
    {
        var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
        if (btr.Name.StartsWith("*") || btr.IsLayout) continue;   // 匿名块+布局块排除（口径同 ListBlocks/DeleteLayer）
        stats.Add(new Dictionary<string, object>
        {
            ["block_name"] = btr.Name,
            ["direct_refs"] = idx.direct.TryGetValue(btr.Name, out var d) ? d : 0,
            ["nested_refs"] = idx.nested.TryGetValue(btr.Name, out var n) ? n : 0,
        });
    }
    return new Dictionary<string, object>
    {
        ["stats"] = stats,
        ["count"] = stats.Count,
        ["note"] = "direct+nested 双零方可安全删除——删除用 delete_block_definition（内含复核门禁）",
    };
}

/// <summary>direct 引用计数：模型空间+全部布局的顶层 INSERT 解引用比对（非递归——嵌套插入的块由 nested 口径计）</summary>
private static int CountBlockRefs(Transaction tr, Database db, string blockName)
{
    var count = 0;
    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
    foreach (ObjectId btrId in bt)
    {
        var host = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
        if (!host.IsLayout) continue;   // 只扫模型空间+布局（direct 口径）
        foreach (ObjectId entId in host)
        {
            if (tr.GetObject(entId, OpenMode.ForRead) is BlockReference br
                && (tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord)?.Name?.Equals(blockName, StringComparison.OrdinalIgnoreCase) == true)
                count++;
        }
    }
    return count;
}

/// <summary>nested 引用计数：非布局非匿名块定义内部的 INSERT（宿主≠自身——自引用不计）</summary>
private static int CountNestedRefs(Transaction tr, Database db, string blockName)
{
    var count = 0;
    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
    foreach (ObjectId btrId in bt)
    {
        var host = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
        if (host.IsLayout || host.Name.StartsWith("*")) continue;   // 只扫用户块定义（nested 口径）
        if (host.Name.Equals(blockName, StringComparison.OrdinalIgnoreCase)) continue;   // 自引用不计
        foreach (ObjectId entId in host)
        {
            if (tr.GetObject(entId, OpenMode.ForRead) is BlockReference br
                && (tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord)?.Name?.Equals(blockName, StringComparison.OrdinalIgnoreCase) == true)
                count++;
        }
    }
    return count;
}

private static object ListLayouts(Dictionary<string, object> p)
{
    var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
    var db = doc.Database;
    var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
    var dict = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
    var layouts = new List<string>();
    foreach (DBDictionaryEntry e in dict) layouts.Add(e.Key);
    return new Dictionary<string, object> { ["layouts"] = layouts, ["count"] = layouts.Count };
}

private static object ListTextStyles(Dictionary<string, object> p)
{
    var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
    var db = doc.Database;
    var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
    var tt = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
    var styles = new List<string>();
    foreach (ObjectId id in tt) styles.Add(((TextStyleTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name);
    return new Dictionary<string, object> { ["text_styles"] = styles, ["count"] = styles.Count };
}


    /// <summary>Handle→Entity 遍历匹配（稳定——避开版本差异 API）</summary>
    private static Entity? FindByHandle(Transaction tr, Database db, string handle)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        foreach (ObjectId btrId in bt)
        {
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            if (!btr.IsLayout) continue;
            foreach (ObjectId id in btr)
            {
                var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                if (ent.Handle.ToString().Equals(handle, StringComparison.OrdinalIgnoreCase)) return ent;
            }
        }
        return null;
    }

    // ==================== D3 实体族 ====================

    private static object QueryEntities(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var layer = p.TryGetValue("layer", out var l) ? ((System.Text.Json.JsonElement)l).GetString() : null;
        string? wantTypeRaw = null;
            if (p.TryGetValue("entity_type", out var etv)) wantTypeRaw = ((System.Text.Json.JsonElement)etv).GetString();
            else if (p.TryGetValue("type", out var tv)) wantTypeRaw = ((System.Text.Json.JsonElement)tv).GetString();   // M5-#37 修：entity_type（MCP schema）优先，type 兼容
        // #g19（2026-12-08）：DXF 别名归一——INSERT→BlockReference 等（真机两次踩坑：DXF 名静默返回 0）
        var wantType = CadMcp.Shared.Entities.EntityTypeName.Normalize(wantTypeRaw);
        var limit = p.TryGetValue("limit", out var lim) ? ((System.Text.Json.JsonElement)lim).GetInt32() : 50;
        if (limit > 500) limit = 500;                                    // ⑰ 钳制上限
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        var items = new List<Dictionary<string, object>>();
        // v1.0.1 候选·A（2026-12-08）：块引用回执增密开关——with_attributes=true 时连属性一起带（代价：逐实体解引用 AttributeReference）
        var withAttrs = p.TryGetValue("with_attributes", out var wav) && ((System.Text.Json.JsonElement)wav).ValueKind == System.Text.Json.JsonValueKind.True;
        foreach (ObjectId id in ms)
        {
            if (items.Count >= limit) break;
            var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
            if (layer is not null && !ent.Layer.Equals(layer, StringComparison.OrdinalIgnoreCase)) continue;
            if (wantType is not null && !ent.GetType().Name.Equals(wantType, StringComparison.OrdinalIgnoreCase)) continue;
            var s = EntitySummary(tr, ent);
            // v1.1 Track1.2 增密②：text 字段（DBText/MText）——F1 重命名解析轴数据基础（文字枚举带内容，
            // 免逐实体 get_entity 轮询；提取逻辑与 SearchText 同款三元式）
            if (ent is DBText dt) s["text"] = dt.TextString;
            else if (ent is MText mt) s["text"] = mt.Contents;
            if (ent is BlockReference br) BlockRefEnrich(tr, s, br, withAttrs);   // 块引用带 block_name（with_attributes 再带属性+坐标）
            items.Add(s);
        }
        return new Dictionary<string, object> { ["entities"] = items, ["count"] = items.Count, ["limit"] = limit };
    }

    private static object GetEntity(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var handle = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;
        var ent = FindByHandle(tr, db, handle) ?? throw new InvalidOperationException($"句柄 {handle} 未找到");
        var summary = EntitySummary(tr, ent);
        summary["text"] = ent is DBText dt ? dt.TextString : ent is MText mt ? mt.Contents : null!;
        // U1 追加（23:50）：块引用读全部 AttributeReference（用户要看属性全量）——v1.0.1 候选改走共享 BlockRefEnrich（与 query_entities 同构造）
        if (ent is BlockReference br)
            BlockRefEnrich(tr, summary, br, withAttributes: true);
        return summary;
    }

    // ==================== D4 扩展族 ====================

    private static object ReadXData(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var handle = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;
        var ent = FindByHandle(tr, db, handle) ?? throw new InvalidOperationException($"句柄 {handle} 未找到");
        var result = new Dictionary<string, object>();
        // M4-G3 修：app 参数可选——"*" 通配在 GetXDataForApplication 不生效（返回 null→空）——改按 app 或全量遍历
        var appName = p.TryGetValue("app", out var ap) ? ((System.Text.Json.JsonElement)ap).GetString() : null;
        var rb = ent.GetXDataForApplication(appName ?? "*");
        var tvs = rb?.AsArray() ?? Array.Empty<TypedValue>();
        foreach (TypedValue tv in tvs)
        {
            if (tv.TypeCode == (short)DxfCode.ExtendedDataRegAppName) continue;   // app 名行跳过（键已分离）
            result[tv.TypeCode.ToString()] = tv.Value?.ToString() ?? "";
        }
        return new Dictionary<string, object> { ["xdata"] = result, ["app"] = appName ?? "*" };
    }

    private static object ReadXRecord(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var name = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;   // schema：read_xrecord 必填 handle（NOD 字典名）
        var dict = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
        if (!dict.Contains(name)) return new Dictionary<string, object> { ["found"] = false };
        var xr = (Xrecord)tr.GetObject(dict.GetAt(name), OpenMode.ForRead);
        return new Dictionary<string, object> { ["found"] = true, ["values"] = xr.Data.AsArray().Select(x => x.Value?.ToString() ?? "").ToList() };
    }

    private static object SearchText(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var q = ((System.Text.Json.JsonElement)p["text"]).GetString()!;   // schema：search_text 必填 text
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        var hits = new List<Dictionary<string, object>>();
        foreach (ObjectId id in ms)
        {
            var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
            string? text = ent switch { DBText dt => dt.TextString, MText mt => mt.Contents, _ => null };
            if (text is not null && text.Contains(q, StringComparison.OrdinalIgnoreCase))
                hits.Add(new Dictionary<string, object> { ["handle"] = ent.Handle.ToString(), ["text"] = text });
        }
        return new Dictionary<string, object> { ["hits"] = hits, ["count"] = hits.Count };
    }

    // ==================== D5 视图族 ====================

    private static object HighlightEntities(Dictionary<string, object> p)
    {
        // U1 用户反馈修正（22:33）：Highlight/Unhighlight=显示级临时加亮（无夹点+事务边界行为不稳）
        // 用户要的"蓝点夹点选中"=预选集（Implied Selection）——Editor.SetImpliedSelection（AutoCAD 管理状态）
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var ed = doc.Editor;
        var unhighlight = p.TryGetValue("unhighlight", out var uh) && ((System.Text.Json.JsonElement)uh).GetBoolean();
        var handles = ((System.Text.Json.JsonElement)p["handles"]).EnumerateArray().Select(h => h.GetString()!).ToList();
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");

        var ids = new List<ObjectId>();
        foreach (var h in handles)
        {
            var ent = FindByHandle(tr, db, h) ?? throw new InvalidOperationException($"句柄 {h} 未找到");
            ids.Add(ent.ObjectId);
        }

        if (unhighlight)
        {
            ed.SetImpliedSelection(Array.Empty<ObjectId>());   // 清空预选
            ed.SelectImplied();                                 // 激活（夹点刷新）
        }
        else
        {
            ed.SetImpliedSelection(ids.ToArray());             // 设置预选
            ed.SelectImplied();                                 // 激活——夹点（蓝点）出现的关键
        }

        return new Dictionary<string, object>
        {
            ["selected"] = unhighlight ? 0 : ids.Count,
            ["mode"] = unhighlight ? "unselect" : "select",
        };
    }

    /// <summary>收敛自查修 C：空图防线——Extmin/Extmax 极端值检测（|值|>1e12 视为空图/未初始化）</summary>
    private static bool ExtentsValid(Point3d min, Point3d max)
        => Math.Abs(min.X) < 1e12 && Math.Abs(min.Y) < 1e12 && Math.Abs(max.X) < 1e12 && Math.Abs(max.Y) < 1e12;

    // v1.1 增强：实时累计范围（新建实体时更新——绕过 db.Extmin/Extmax 的 REGEN 缓存延迟）
    private static double _liveMinX = double.MaxValue, _liveMinY = double.MaxValue;
    private static double _liveMaxX = double.MinValue, _liveMaxY = double.MinValue;
    private static void UpdateLiveExtents(Entity ent)
    {
        try
        {
            var mn = ent.GeometricExtents.MinPoint;
            var mx = ent.GeometricExtents.MaxPoint;
            if (mn.X < _liveMinX) _liveMinX = mn.X;
            if (mn.Y < _liveMinY) _liveMinY = mn.Y;
            if (mx.X > _liveMaxX) _liveMaxX = mx.X;
            if (mx.Y > _liveMaxY) _liveMaxY = mx.Y;
        }
        catch { /* 无几何范围实体跳过 */ }
    }

    private static object ZoomExtents(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        // v1.1 增强：优先用实时累计范围（新建实体即时更新，无 REGEN 缓存延迟）
        var hasLive = _liveMaxX >= _liveMinX;
        double minX, minY, maxX, maxY;
        if (hasLive)
        {
            minX = _liveMinX; minY = _liveMinY; maxX = _liveMaxX; maxY = _liveMaxY;
        }
        else
        {
            minX = db.Extmin.X; minY = db.Extmin.Y; maxX = db.Extmax.X; maxY = db.Extmax.Y;
        }
        // 调用方 bounds 覆盖（显式传入范围）
        if (p != null && p.TryGetValue("bounds", out var bv))
        {
        }
        if (!ExtentsValid(new Point3d(minX, minY, 0), new Point3d(maxX, maxY, 0)))
            throw new InvalidOperationException("图纸无有效内容（空图）——无法 extents 缩放");
        using var view = (ViewTableRecord)doc.Editor.GetCurrentView().Clone();
        // §9.2 B0b 同根因修（2026-12-04）：target 非 (0,0,0) 时 extents 也偏（大宽幅恰好遮丑）
        view.Target = Point3d.Origin;
        view.ViewDirection = Vector3d.ZAxis;
        view.CenterPoint = new Point2d((minX + maxX) / 2, (minY + maxY) / 2);
        var w = Math.Max(maxX - minX, 1.0);
        var hgt = Math.Max(maxY - minY, 1.0);
        view.Width = w * 1.1; view.Height = hgt * 1.1;
        doc.Editor.SetCurrentView(view);
        return new Dictionary<string, object> { ["zoomed"] = "extents-live", ["live"] = hasLive };
    }

    private static object ZoomWindow(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var x1 = GetDouble(p, "p1", "x"); var y1 = GetDouble(p, "p1", "y");
        var x2 = GetDouble(p, "p2", "x"); var y2 = GetDouble(p, "p2", "y");
        using var view = (ViewTableRecord)doc.Editor.GetCurrentView().Clone();
        // §9.2 B0b 视口错位根因修（2026-12-04 diag 插桩定案）：浩辰图纸 target 非 (0,0,0)
        // （T3/天正残余设置过）——CenterPoint 只是相对 target 的投影偏移，
        // 不重置 target 则实际屏幕中心 = target.xy + center.xy → 视口飞到 target 偏移处（右上角空白）。
        // 修：三条 zoom 统一把 target 归零 + ViewDirection 归一化为俯视 (0,0,1)。
        view.Target = Point3d.Origin;
        view.ViewDirection = Vector3d.ZAxis;
        view.CenterPoint = new Point2d((x1 + x2) / 2, (y1 + y2) / 2);
        view.Width = Math.Max(Math.Abs(x2 - x1), 1.0) * 1.1;
        view.Height = Math.Max(Math.Abs(y2 - y1), 1.0) * 1.1;
        doc.Editor.SetCurrentView(view);
        return new Dictionary<string, object> { ["zoomed"] = "window" };
    }

    private static object ZoomToEntity(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var handle = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;
        var ent = FindByHandle(tr, db, handle) ?? throw new InvalidOperationException($"句柄 {handle} 未找到");
        var ext = ent.GeometricExtents;
        using var view = (ViewTableRecord)doc.Editor.GetCurrentView().Clone();
        // §9.2 B0c 同根因修（2026-12-04）：target 归零 + 方向归一
        view.Target = Point3d.Origin;
        view.ViewDirection = Vector3d.ZAxis;
        view.CenterPoint = new Point2d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2);
        view.Width = Math.Max(ext.MaxPoint.X - ext.MinPoint.X, 1.0) * 1.2;
        view.Height = Math.Max(ext.MaxPoint.Y - ext.MinPoint.Y, 1.0) * 1.2;
        doc.Editor.SetCurrentView(view);
        return new Dictionary<string, object> { ["zoomed"] = "entity", ["handle"] = handle };
    }



    /// <summary>E0 — extract_device_list（A1 主场景·方法表 #12）：块引用遍历+设备块判定+属性提取。
    /// v1.0.1 候选·B1/B2（2026-12-08）：接线 schema 已声明的两个可选参数（acad/gcad 同构继承缺陷修复——SchemaValidator L135 承诺、实现零消费）。
    /// B1 block_name：按块名过滤（精确匹配，大小写不敏感）——语义=「只清点这个块」。
    /// B2 frame_filter 方案 (a)（用户拍板）：显式矩形 "x1,y1,x2,y2"——点在矩形内判定；模型可先 get_entity(图框) 拿 bounds 再传矩形，通用零魔法。
    /// v1.0.0b·#g18（2026-12-08）：highlight 可选参——提取即选中（SetImpliedSelection+SelectImplied）。
    /// 真机复盘实证（12-08 13 分钟清点）：AI 高亮 95 台需逐字生成 95 项 handle 数组 ≈180s（全程 65%），CAD 执行仅秒级——
    /// 提取+高亮合一后参数 ≈10 token，3min→秒级。语义=选中（蓝点夹点，同 highlight_entities 的 U1 修正口径），非显示级加亮。</summary>
    private static object ExtractDeviceList(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        // B1 接线：block_name 过滤参数（原实现未消费——契约缺陷）
        string? wantBlock = p.TryGetValue("block_name", out var bnv) ? ((System.Text.Json.JsonElement)bnv).GetString() : null;
        // B2 接线：frame_filter "x1,y1,x2,y2"（方案 a——显式矩形；解析走 Shared.FrameRect——三壳共享+可单测；非法输入抛不静默）
        CadMcp.Shared.Geometry.FrameRect? frame = null;
        if (p.TryGetValue("frame_filter", out var ffv))
        {
            var ff = ((System.Text.Json.JsonElement)ffv).GetString();
            if (!string.IsNullOrWhiteSpace(ff))
                frame = CadMcp.Shared.Geometry.FrameRect.Parse(ff);   // 非法格式抛 ArgumentException→INVALID_PARAMS
        }
        // #g18 接线：highlight 可选参（默认 false——不传行为不变，向后兼容）
        var highlight = p.TryGetValue("highlight", out var hv) && ((System.Text.Json.JsonElement)hv).ValueKind == System.Text.Json.JsonValueKind.True;
        var selectedIds = new System.Collections.Generic.List<ObjectId>();
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        var devices = new List<Dictionary<string, object>>();
        foreach (ObjectId id in ms)
        {
            var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
            if (ent is not BlockReference br) continue;
            var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
            var blockName = btr.Name;
            if (blockName.StartsWith("*")) continue;   // 匿名块跳过
            // B1 过滤（在判定前——精确匹配大小写不敏感）
            if (wantBlock is not null && !blockName.Equals(wantBlock, StringComparison.OrdinalIgnoreCase)) continue;
            // B2 过滤（在判定前——插入点在矩形内；FrameRect.Contains 自动归一 x1>x2/y1>y2）
            if (frame is not null && !frame.Contains(br.Position.X, br.Position.Y)) continue;
            // 设备块判定：块名含设备语义关键词（电气图典型——M2.4 真机实测后按图调整）
            var attrCol2 = br.AttributeCollection;
            // 设备块判定 v2（u1-test 实证修正）：天正电气导出图的特征=设备块被匿名化为 $Equip$/$TelecSys$ 前缀
            var isDevice = blockName.StartsWith("$Equip$", StringComparison.OrdinalIgnoreCase)
                || new[] { "设备", "灯", "插座", "箱", "泵", "开关", "探头", "模块", "报警", "烟感", "温感", "消火栓", "喷淋", "应急", "指示", "喇叭", "广播", "电话", "配电", "端子", "light", "socket", "box", "pump", "switch", "detector", "alarm" }
                    .Any(k => blockName.Contains(k, StringComparison.OrdinalIgnoreCase));
            // 图框/会签/标题类显式排除（带属性但非设备）
            if (new[] { "图幅", "图框", "会签", "标题", "建、结、水" }.Any(k => blockName.Contains(k)))
                isDevice = false;
            if (blockName.StartsWith("$TelecSys$", StringComparison.OrdinalIgnoreCase))
                isDevice = false;   // U1 人工判定（22:33）：$TelecSys$ 系全部非设备（v3）
            if (!isDevice) continue;
            var attrs = new Dictionary<string, object>();
            var attrCollection = br.AttributeCollection;   // .NET 扩展属性——元素是 ObjectId（需 tr.GetObject 转换）
            if (attrCollection is not null)
            {
                foreach (ObjectId attrId in attrCollection)
                {
                    if (tr.GetObject(attrId, OpenMode.ForRead) is AttributeReference attr)
                        attrs[attr.Tag] = attr.TextString ?? "";
                }
            }
            devices.Add(new Dictionary<string, object>
            {
                ["block_name"] = blockName,
                ["handle"] = br.Handle.ToString(),
                ["position"] = new Dictionary<string, object> { ["x"] = br.Position.X, ["y"] = br.Position.Y },
                ["attributes"] = attrs,
            });
            // #g18：提取即选中——收集 ObjectId（与 devices 同步累积，事务内有效）
            if (highlight) selectedIds.Add(id);
        }
        // #g18：统一在遍历后一次性设置预选（SetImpliedSelection 是 Editor 状态操作，事务内安全——select_by_filter M5#36 同款先例）
        if (highlight && selectedIds.Count > 0)
        {
            doc.Editor.SetImpliedSelection(selectedIds.ToArray());
            doc.Editor.SelectImplied();   // 激活——蓝点夹点出现（U1 修正口径：用户要的是预选非显示加亮）
        }
        return new Dictionary<string, object> { ["devices"] = devices, ["total"] = devices.Count,
            ["highlighted"] = highlight ? devices.Count : 0 };
    }



            /// <summary>M5 #36 — select_by_filter（C 族只读：filter.entity_type 过滤+SetImpliedSelection 预选——v1.0 单键）</summary>
        private static object SelectByFilter(Dictionary<string, object> p)
            {
            var doc = GssoftApp.DocumentManager.MdiActiveDocument ?? throw new InvalidOperationException("无活动文档");
            var db = doc.Database;
            var filter = p.TryGetValue("filter", out var fv) && fv is System.Text.Json.JsonElement fe ? fe : default;
            string? wantType = null;
            if (filter.ValueKind == System.Text.Json.JsonValueKind.Object && filter.TryGetProperty("entity_type", out var et))
                wantType = et.GetString();
            var handles = new List<string>();
            var imSel = new ObjectIdCollection();
            // M5-#37 修（14:49 用户定位）：BlockTableRecord 枚举器 Current=ObjectId 非实体——OfType<Entity> 按 CLR 过滤 ObjectId 恒 0——
            // 正确写法=foreach ObjectId + GetObject 解引用（单循环合一：收集 handles+预选 imSel）
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt["*Model_Space"], OpenMode.ForRead);
                foreach (ObjectId id in ms)
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (wantType is not null && !string.Equals(ent.GetType().Name, wantType, StringComparison.OrdinalIgnoreCase)) continue;
                    handles.Add(ent.Handle.ToString());
                    imSel.Add(id);
                }
                tr.Commit();
            }
            doc.Editor.SetImpliedSelection(imSel.Cast<ObjectId>().ToArray());
            return new Dictionary<string, object> { ["selected"] = handles.Count, ["handles"] = handles, ["filter"] = new Dictionary<string, object> { ["entity_type"] = wantType ?? "" }, ["mode"] = "implied_selection" };
        }

        /// <summary>D0b（§9.3-#17）—— _target 自证戳：文档名+UTC+模型空间实体计数（事务内真值）</summary>
    private static object TargetStamp(Dictionary<string, object> p)
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        return new Dictionary<string, object>
        {
            ["document_id"] = doc.Name,
            ["captured_utc"] = DateTime.UtcNow.ToString("o"),
            ["entity_count"] = ms.Cast<ObjectId>().Count(),
        };
    }



    // ==================== M3.1-D2 图形创建族 ====================

    private static string AppendEntity(Transaction tr, Entity ent)
    {
        UpdateLiveExtents(ent);   // v1.1：实时累计范围（zoom_extents 自适应视野）
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        var db = doc.Database;
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
        var id = ms.AppendEntity(ent);
        tr.AddNewlyCreatedDBObject(ent, true);
        return ent.Handle.ToString();
    }

    private static Dictionary<string, object> EntityResult(string handle, string type) =>
        new() { ["handle"] = handle, ["entity"] = type };

    private static object CreateCircle(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var cx = GetDouble(p, "center", "x"); var cy = GetDouble(p, "center", "y");
        var r = GetDouble(p, "radius");
        var circle = new Circle(new Point3d(cx, cy, 0), Vector3d.ZAxis, r);
        return EntityResult(AppendEntity(tr, circle), "Circle");
    }

    private static object Create3DFace(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        // v1.1 增量：三维面（create_3dface）——地形 TIN/面片演示用
        double GetZ(Dictionary<string, object> pt, string key)
        {
            if (!pt.TryGetValue(key, out var v)) return 0.0;
            if (v is double dv) return dv;   // v1.1 fix：boxed double 直通（GetPt 转换产物）
            if (v is System.Text.Json.JsonElement je && je.ValueKind == System.Text.Json.JsonValueKind.Object)
                return je.GetProperty("z").GetDouble();
            if (v is Dictionary<string, object> d && d.TryGetValue(key, out var z2))
                return Convert.ToDouble(z2);
            return Convert.ToDouble(v);      // v1.1 fix：兜底转换（替代静默 0）
        }
        Dictionary<string, object> GetPt(string key)
        {
            if (!p.TryGetValue(key, out var v)) throw new ArgumentException($"缺少参数 {key}");
            if (v is System.Text.Json.JsonElement je && je.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                var d = new Dictionary<string, object>();
                foreach (var prop in je.EnumerateObject()) d[prop.Name] = prop.Value.ValueKind switch
                {
                    System.Text.Json.JsonValueKind.Number => prop.Value.GetDouble(),
                    _ => prop.Value.ToString(),
                };
                return d;
            }
            if (v is Dictionary<string, object> dd) return dd;
            throw new ArgumentException($"参数 {key} 类型异常");
        }
        var p1 = GetPt("p1"); var p2 = GetPt("p2"); var p3 = GetPt("p3");
        var p4 = p.TryGetValue("p4", out var p4v)
            ? (p4v is System.Text.Json.JsonElement je4 && je4.ValueKind == System.Text.Json.JsonValueKind.Object
                ? (Dictionary<string, object>)null!
                : p4v as Dictionary<string, object>)
            : null;
        if (p4 is null && p4v is System.Text.Json.JsonElement je42 && je42.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            p4 = new Dictionary<string, object>();
            foreach (var prop in je42.EnumerateObject()) p4[prop.Name] = prop.Value.ValueKind switch
            {
                System.Text.Json.JsonValueKind.Number => prop.Value.GetDouble(),
                _ => prop.Value.ToString(),
            };
        }
        p4 ??= p3;   // p4 缺省 = p3（三角面第 3/4 点重合）
        var z1v = GetZ(p1, "z"); var z2v = GetZ(p2, "z"); var z3v = GetZ(p3, "z");
        var face = new Face(
            new Point3d(GetDouble(p1, "x"), GetDouble(p1, "y"), z1v),
            new Point3d(GetDouble(p2, "x"), GetDouble(p2, "y"), z2v),
            new Point3d(GetDouble(p3, "x"), GetDouble(p3, "y"), z3v),
            true, true, true, true);
        if (p.TryGetValue("layer", out var lv))
        {
            var layerName = lv is System.Text.Json.JsonElement je5 ? je5.GetString() : lv?.ToString();
            if (!string.IsNullOrWhiteSpace(layerName)) face.Layer = layerName;
        }
        var hdl = AppendEntity(tr, face);
        // v1.1 诊断：回执带 z 值与原始参数类型（定位 Z=0 丢失点）
        var diag = new Dictionary<string, object>
        {
            ["z1"] = z1v, ["z2"] = z2v, ["z3"] = z3v,
            ["p1_type"] = p1.TryGetValue("z", out var zv1) ? zv1.GetType().Name : "(none)",
            ["p1_z_raw"] = p1.TryGetValue("z", out var zv2) ? zv2?.ToString() ?? "null" : "(none)",
        };
        var er = EntityResult(hdl, "3DFace");
        er["diag"] = diag;
        return er;
    }

    private static object CreateLine3D(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        // v1.1 增量：真三维线段（x/y/z 全解析）——地形线框/竖线
        var x1 = GetDouble(p, "p1", "x"); var y1 = GetDouble(p, "p1", "y"); var z1 = GetDouble(p, "p1", "z");
        var x2 = GetDouble(p, "p2", "x"); var y2 = GetDouble(p, "p2", "y"); var z2 = GetDouble(p, "p2", "z");
        var line = new Line(new Point3d(x1, y1, z1), new Point3d(x2, y2, z2));
        if (p.TryGetValue("layer", out var lv))
        {
            var layerName = lv is System.Text.Json.JsonElement jeL ? jeL.GetString() : lv?.ToString();
            if (!string.IsNullOrWhiteSpace(layerName)) line.Layer = layerName;
        }
        return EntityResult(AppendEntity(tr, line), "Line3D");
    }

    private static object CreateArc(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var cx = GetDouble(p, "center", "x"); var cy = GetDouble(p, "center", "y");
        var r = GetDouble(p, "radius");
        var start = GetDouble(p, "start_angle"); var end = GetDouble(p, "end_angle");
        var arc = new Arc(new Point3d(cx, cy, 0), r, start, end);
        return EntityResult(AppendEntity(tr, arc), "Arc");
    }

    private static object CreatePolyline(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var pts = ((System.Text.Json.JsonElement)p["points"]).EnumerateArray()
            .Select(pt => new Point2d(pt.GetProperty("x").GetDouble(), pt.GetProperty("y").GetDouble())).ToList();
        if (pts.Count < 2) throw new InvalidOperationException("polyline 至少 2 个点");
        var pl = new Polyline();
        for (var i = 0; i < pts.Count; i++) pl.AddVertexAt(i, pts[i], 0, 0, 0);
        return EntityResult(AppendEntity(tr, pl), "Polyline");
    }

    private static object CreateSpline(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var pts = ((System.Text.Json.JsonElement)p["points"]).EnumerateArray()
            .Select(pt => new Point3d(pt.GetProperty("x").GetDouble(), pt.GetProperty("y").GetDouble(), 0)).ToList();
        if (pts.Count < 2) throw new InvalidOperationException("spline 至少 2 个点");
        var pc = new Point3dCollection(pts.ToArray());
        var spline = new Spline(pc, 3, 0.0000001);   // fitPoints+degree+tolerance
        return EntityResult(AppendEntity(tr, spline), "Spline");
    }

    private static object CreateEllipse(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var cx = GetDouble(p, "center", "x"); var cy = GetDouble(p, "center", "y");
        // M4-G3 修（schema 对齐）：major/minor:number 标量（SchemaValidator 契约）——原 major_axis 向量键脱节
        var major = p.TryGetValue("major", out var mj) ? (mj is System.Text.Json.JsonElement jem ? jem.GetDouble() : Convert.ToDouble(mj)) : 100;
        var minor = p.TryGetValue("minor", out var mn) ? (mn is System.Text.Json.JsonElement jen ? jen.GetDouble() : Convert.ToDouble(mn)) : 50;
        var mx = major; var my = 0.0;
        var ratio = p.TryGetValue("ratio", out var rt) ? (rt is System.Text.Json.JsonElement jer ? jer.GetDouble() : Convert.ToDouble(rt)) : 0.5;   // M4-G3 修：schema 无 ratio 必填——Optional 默认 0.5
        var ell = new Ellipse(new Point3d(cx, cy, 0), Vector3d.ZAxis, new Vector3d(mx, my, 0), ratio, 0, 2 * Math.PI);
        return EntityResult(AppendEntity(tr, ell), "Ellipse");
    }

    private static object CreateHatch(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        // v1.0 收窄版（§9.3-#7）：预定义图案+单闭合边界（boundary_handle 已存在的闭合实体）
        var pattern = p.TryGetValue("pattern", out var pat) ? ((System.Text.Json.JsonElement)pat).GetString()! : "SOLID";
        if (!p.TryGetValue("boundary_handle", out var bh)) throw new InvalidOperationException("create_hatch 必填 boundary_handle");
        var boundaryHandle = ((System.Text.Json.JsonElement)bh).GetString()!;
        var ent = FindByHandle(tr, GssoftApp.DocumentManager.MdiActiveDocument!.Database, boundaryHandle) ?? throw new InvalidOperationException($"边界句柄 {boundaryHandle} 未找到");
        var hatch = new Hatch();
        AppendEntity(tr, hatch);
        hatch.SetHatchPattern(HatchPatternType.PreDefined, pattern);
        var ids = new ObjectIdCollection { ent.ObjectId };
        hatch.AppendLoop(HatchLoopTypes.Outermost, ids);
        hatch.EvaluateHatch(true);
        return EntityResult(hatch.Handle.ToString(), "Hatch");
    }

    // ==================== M3.1-D3 注记与块族 ====================

    private static object CreateText(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var x = GetDouble(p, "position", "x"); var y = GetDouble(p, "position", "y");
        var text = p.TryGetValue("text", out var t) ? ((System.Text.Json.JsonElement)t).GetString()! : "";
        var height = p.TryGetValue("height", out var h) && h is System.Text.Json.JsonElement hE ? hE.GetDouble() : 2.5;
        var dbText = new DBText { Position = new Point3d(x, y, 0), TextString = text, Height = height };
        return EntityResult(AppendEntity(tr, dbText), "DBText");
    }

    private static object CreateDimension(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        // v1.0 收窄版：线性+对齐
        var x1 = GetDouble(p, "p1", "x"); var y1 = GetDouble(p, "p1", "y");
        var x2 = GetDouble(p, "p2", "x"); var y2 = GetDouble(p, "p2", "y");
        var dim = new AlignedDimension(
            new Point3d(x1, y1, 0), new Point3d(x2, y2, 0),
            new Point3d((x1 + x2) / 2, (y1 + y2) / 2 - 5, 0), null,
            GssoftApp.DocumentManager.MdiActiveDocument!.Database.Dimstyle);
        return EntityResult(AppendEntity(tr, dim), "AlignedDimension");
    }

    private static object CreateBlock(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var name = ((System.Text.Json.JsonElement)p["name"]).GetString()!;
        var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        if (bt.Has(name)) return new Dictionary<string, object> { ["name"] = name, ["existed"] = true };
        var btr = new BlockTableRecord { Name = name };
        bt.UpgradeOpen();
        var id = bt.Add(btr);
        tr.AddNewlyCreatedDBObject(btr, true);
        // M5-#31⑥ 修（15:44）：entities 参数挂块成员——Clone→Layer="0"→AppendEntity（原实现静默忽略=空块）
        var entityHandles = p.TryGetValue("entities", out var ev) && ev is System.Text.Json.JsonElement ee
            ? ee.EnumerateArray().Select(x => x.GetString()!).Where(s => !string.IsNullOrEmpty(s)).ToList()
            : new List<string>();
        var members = 0; var skipped = new List<string>();
        var blockOrigin = Point3d.Origin;
        foreach (var h in entityHandles)
        {
            try
            {
                var srcEnt = FindByHandle(tr, db, h);
                if (srcEnt is null) { skipped.Add(h + ":未找到"); continue; }
                var src = (Entity)srcEnt;
                // v1.0 简化：块基点=首成员位置（Clone 后平移到原点——相对坐标 v1.1 细化）
                if (members == 0)
                {
                    try { blockOrigin = src.GeometricExtents.MinPoint; } catch { }
                }
                var clone = (Entity)src.Clone();
                clone.Layer = "0";
                var v = src.GeometricExtents.MinPoint - blockOrigin;
                var disp = new Vector3d(-v.X, -v.Y, -v.Z);
                clone.TransformBy(Matrix3d.Displacement(disp));
                btr.AppendEntity(clone);
                tr.AddNewlyCreatedDBObject(clone, true);
                members++;
            }
            catch (Exception ex2) { skipped.Add(h + ":" + ex2.Message); }
        }
        bt.DowngradeOpen();
        return new Dictionary<string, object> { ["name"] = name, ["created"] = true, ["members"] = members, ["skipped"] = skipped };
    }

    private static object InsertBlock(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var name = ((System.Text.Json.JsonElement)p["name"]).GetString()!;
        var x = GetDouble(p, "position", "x"); var y = GetDouble(p, "position", "y");
        var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        if (!bt.Has(name)) throw new InvalidOperationException($"块 {name} 不存在——先 create_block");
        var br = new BlockReference(new Point3d(x, y, 0), bt[name]);
        return EntityResult(AppendEntity(tr, br), "BlockReference");
    }

    // ==================== M3.1-D4 修改与组族 ====================

    private static object BlockIntersect(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        // M4-G3 修（schema 对齐）：block_name+target:object 点坐标——原 handle1/handle2 脱节
        var blockName = p.TryGetValue("block_name", out var bn) ? ((System.Text.Json.JsonElement)bn).GetString()! : "";
        // §9.2 A14 缺陷修（2026-12-04）：target 语义=点坐标 {x,y}（M4-G3 收窄），错传对象时错误必须可自诊断
        var tx = GetDouble(p, "target", "x"); var ty = GetDouble(p, "target", "y");
        var targetPt = new Point3d(tx, ty, 0);
        // M4-G3 定稿：遍历 block_name 的所有 BlockReference——target 点落在哪个块范围内（IntersectWith 点语义收窄为范围判定）
        var refs = new List<BlockReference>();
        var ms = (BlockTableRecord)tr.GetObject(((BlockTable)tr.GetObject(GssoftApp.DocumentManager.MdiActiveDocument!.Database.BlockTableId, OpenMode.ForRead))["*Model_Space"], OpenMode.ForRead);
        foreach (ObjectId oid in ms)
        {
            if (tr.GetObject(oid, OpenMode.ForRead) is BlockReference br && br.Name == blockName) refs.Add(br);
        }
        if (refs.Count == 0) throw new InvalidOperationException($"块 {blockName} 无插入引用");
        var hitPts = new Point3dCollection();
#pragma warning disable CS0618
        foreach (var br in refs) br.Highlight();   // 占位命中标记（范围判定精确语义 v1.1 再收）
#pragma warning restore CS0618
        return new Dictionary<string, object> { ["block_name"] = blockName, ["target"] = new Dictionary<string, object> { ["x"] = tx, ["y"] = ty }, ["refs_found"] = refs.Count };
    }

    private static object SetLayerProps(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var name = ((System.Text.Json.JsonElement)p["name"]).GetString()!;
        var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (!lt.Has(name)) throw new InvalidOperationException($"层 {name} 不存在");
        var ltr = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForWrite);
        var changed = new Dictionary<string, object>();
        if (p.TryGetValue("color", out var col))
        {
            ltr.Color = CadColor.FromColorIndex(ColorMethod.ByAci, (short)((System.Text.Json.JsonElement)col).GetInt16());
            changed["color"] = "set";
        }
        // v1.1 走查缺陷①修（2026-12-19）：schema 暴露 visible、代码只认 frozen——三处脱节冻结不可达。
        // 修复走"代码适配 schema"（契约零改动）：visible=false → 冻结（描述语义），frozen 直传仍兼容（真源语义优先）
        bool? vis = null;
        if (p.TryGetValue("visible", out var vs)) vis = ((System.Text.Json.JsonElement)vs).GetBoolean();
        if (p.TryGetValue("frozen", out var fr)) vis = !((System.Text.Json.JsonElement)fr).GetBoolean();
        if (vis.HasValue)
        {
            ltr.IsFrozen = !vis.Value;
            changed["visible"] = vis.Value;   // 回执按调用方参数键名报告
        }
        return new Dictionary<string, object> { ["layer"] = name, ["changed"] = changed };
    }

    private static object ModifyEntity(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var handle = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;
        var ent = FindByHandle(tr, GssoftApp.DocumentManager.MdiActiveDocument!.Database, handle) ?? throw new InvalidOperationException($"句柄 {handle} 未找到");
        ent.UpgradeOpen();
        var changed = new Dictionary<string, object>();
        if (p.TryGetValue("layer", out var layer))
        {
            ent.Layer = ((System.Text.Json.JsonElement)layer).GetString()!;
            changed["layer"] = ent.Layer;
        }
        if (p.TryGetValue("color_index", out var ci))
        {
            ent.Color = CadColor.FromColorIndex(ColorMethod.ByAci, (short)((System.Text.Json.JsonElement)ci).GetInt16());
            changed["color_index"] = ent.Color.ColorIndex;
        }
        return new Dictionary<string, object> { ["handle"] = handle, ["changed"] = changed };
    }

    private static object WriteXData(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var handle = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;
        var appName = p.TryGetValue("app", out var ap) ? ((System.Text.Json.JsonElement)ap).GetString()! : "CADMCP";
        // M4-G3 修（schema 对齐）：data:array of {tag,value}——原 "values" 键与 SchemaValidator 脱节
        var dataArr = ((System.Text.Json.JsonElement)p["data"]).EnumerateArray().Select(v =>
        {
            var tag = v.TryGetProperty("tag", out var tg) ? tg.GetString() ?? "1000" : "1000";
            var value = v.TryGetProperty("value", out var vl) ? vl.GetString() ?? "" : "";
            return (tag, value);
        }).ToList();
        var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
        // RegApp 注册（幂等）
        var regapps = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
        if (!regapps.Has(appName))
        {
            var rec = new RegAppTableRecord { Name = appName };
            regapps.UpgradeOpen();
            regapps.Add(rec);   // M4-G3 修 II：Table.Add 内部已管理DBObject 注册——AddNewlyCreatedDBObject 双调= eNotInDatabase 实锤（堆栈 L740）
            regapps.DowngradeOpen();
        }
        var ent = FindByHandle(tr, db, handle) ?? throw new InvalidOperationException($"句柄 {handle} 未找到");
        ent.UpgradeOpen();
        var rb = new ResultBuffer();
        rb.Add(new TypedValue((int)DxfCode.ExtendedDataRegAppName, appName));
        foreach (var (tag, value) in dataArr)
        {
            rb.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, value));
        }
        ent.XData = rb;
        return new Dictionary<string, object> { ["handle"] = handle, ["app"] = appName, ["written"] = dataArr.Count };
    }

    private static object AddGroup(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var name = ((System.Text.Json.JsonElement)p["name"]).GetString()!;
        var handles = p.TryGetValue("handles", out var hs)
            ? ((System.Text.Json.JsonElement)hs).EnumerateArray().Select(h => h.GetString()!).ToList()
            : new List<string>();
        var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
        var dict = (DBDictionary)tr.GetObject(db.GroupDictionaryId, OpenMode.ForWrite);
        var group = new Group(name, true);
        dict.UpgradeOpen();
        var gid = dict.SetAt(name, group);
        tr.AddNewlyCreatedDBObject(group, true);
        foreach (var h in handles)
        {
            var ent = FindByHandle(tr, db, h) ?? throw new InvalidOperationException($"句柄 {h} 未找到");
            group.Append(ent.ObjectId);
        }
        return new Dictionary<string, object> { ["group"] = name, ["members"] = handles.Count };
    }

    private static object DeleteGroup(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var name = ((System.Text.Json.JsonElement)p["name"]).GetString()!;
        var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
        var dict = (DBDictionary)tr.GetObject(db.GroupDictionaryId, OpenMode.ForWrite);
        if (!dict.Contains(name)) throw new InvalidOperationException($"组 {name} 不存在");
        dict.UpgradeOpen();
        dict.Remove(dict.GetAt(name));
        return new Dictionary<string, object> { ["group"] = name, ["deleted"] = true };
    }

    // ==================== M3.1-D5 杂项 ====================

    private static object CreateDwg(Dictionary<string, object> p)
        {
        // M5-#23 修（合并拍板）：真空白语义——Database(true,false)+模板（默认 acad.dwt）——不再 File.Copy 克隆
        // 且不依赖 MdiActiveDocument（无活动文档时仍可用——#23 空引用根除）
        var path = ((System.Text.Json.JsonElement)p["path"]).GetString()!;
        var templateName = p.TryGetValue("template", out var t) ? ((System.Text.Json.JsonElement)t).GetString()! : "acad.dwt";
        // M5-#23 修 v2：模板相对名解析为绝对路径（UserDataCache 优先——eFileNotFound 实测修复）
        var template = templateName;
        if (!System.IO.Path.IsPathRooted(template) && !System.IO.File.Exists(template))
        {
            var cand = System.IO.Path.Combine(
                GssoftApp.DocumentManager.MdiActiveDocument is null ? "" : "",
                template);
            var userDataCache = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(GssoftApp.DocumentManager?.GetType().Assembly.Location ?? "") ?? "",
                "UserDataCache");
            // #48 多版本：从本程序集位置推导模板目录（acad 本体安装根下 UserDataCache/<lang>/Template）
            // 旧实现硬编码 2025 安装路径+开发机用户名——2026/2027 上落空。
            var known = new[]
            {
                System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(GssoftApp.DocumentManager?.GetType().Assembly.Location ?? "") ?? "",
                    "UserDataCache", "zh-cn", "Template", templateName),
                System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(GssoftApp.DocumentManager?.GetType().Assembly.Location ?? "") ?? "",
                    "UserDataCache", "en-us", "Template", templateName),
            };
            template = known.FirstOrDefault(System.IO.File.Exists) ?? templateName;
        }
        var db = new Database(true, false);
        db.ReadDwgFile(template, FileOpenMode.OpenForReadAndAllShare, true, null);
        db.SaveAs(path, DwgVersion.Current);
        return new Dictionary<string, object> { ["path"] = path, ["created"] = true, ["template"] = template, ["base"] = "blank" };
    }

        /// <summary>M5-#24 — new_doc：会话内新建空白图（DocumentManager.Add——新图加入 MDI 并激活）</summary>
        private static object NewDoc(Dictionary<string, object> p)
                {
        // M5-#24 修 v2（死锁）：SendStringToExecute 在 Invoke 事务内投递 NEW=当前文档在 Commit 前被排队关闭→卡死
        // 修：事务 Commit 后由 Idle 队列消化投递的 NEW（CAD 原生行为——SendStringToExecute 入队，事务结束才执行）
        // §9.1.0 P 链缺陷②修（2026-12-03）：NEW 对未保存文档会弹'是否保存'模态（真机卡住实证）——
        // 预检活动文档未保存状态，带 discard_unsaved=true 才继续，否则返工提示（不弹窗）
        var template = p.TryGetValue("template", out var t) ? ((System.Text.Json.JsonElement)t).GetString()! : null;
        var discard = p.TryGetValue("discard_unsaved", out var d) && ((System.Text.Json.JsonElement)d).GetBoolean();
        var doc0 = GssoftApp.DocumentManager.MdiActiveDocument;
        if (doc0 is null)
            return new Dictionary<string, object> { ["queued"] = false, ["error_hint"] = "无活动文档——请手动 Ctrl+N 或先开图" };
        var unsaved = string.IsNullOrWhiteSpace(System.IO.Path.GetDirectoryName(doc0.Name))
                      || doc0.Name.Contains("Drawing");   // 启发式：无路径/Name 含 Drawing=未保存新建（浩辰无公开 IsSaved）
        if (unsaved && !discard)
            return new Dictionary<string, object>
            {
                ["queued"] = false,
                ["error_hint"] = $"当前文档 {doc0.Name} 未保存——NEW 会弹保存确认模态。请先保存/关闭，或带 discard_unsaved=true 静默放弃当前文档",
                ["needs_discard_confirm"] = true,
            };
        var cmd = template is null ? "_.NEW " : $"_.NEW \"{template}\" ";
        var doc = GssoftApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return new Dictionary<string, object> { ["queued"] = false, ["error_hint"] = "无活动文档——请手动 Ctrl+N 或先开图" };
        doc.SendStringToExecute(cmd, true, false, true);
        return new Dictionary<string, object> { ["queued"] = true, ["note"] = "NEW 已入主线程队列（异步新建）", ["command"] = cmd.Trim() };
    }

    private static object CreateDwg2(Dictionary<string, object> p)
        {
        // M5-#23 合并：别名转发（实现合一——保留签名兼容）
        return CreateDwg(p);
    }

    private static object SetEntityVisibility(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        // M4-G3 修（schema 对齐）：handles:array（SchemaValidator 契约）——原 handle 单个脱节
        var handles = ((System.Text.Json.JsonElement)p["handles"]).EnumerateArray().Select(x => x.GetString() ?? "").ToList();
        var visible = p.TryGetValue("visible", out var v) && ((System.Text.Json.JsonElement)v).GetBoolean();
        var done = new List<string>();
        foreach (var handle in handles)
        {
            var ent = FindByHandle(tr, GssoftApp.DocumentManager.MdiActiveDocument!.Database, handle) ?? throw new InvalidOperationException($"句柄 {handle} 未找到");
            ent.UpgradeOpen();
            ent.Visible = visible;
            done.Add(handle);
        }
        var handle0 = handles.FirstOrDefault() ?? "";
        return new Dictionary<string, object> { ["handle"] = handle0, ["count"] = done.Count, ["visible"] = visible };
    }

    // ==================== M3.1-D6 Z 系清零（§9.3-#18） ====================

    private static object ReadDwgOffline(Dictionary<string, object> p)
    {
        var path = ((System.Text.Json.JsonElement)p["path"]).GetString()!;
        if (!File.Exists(path)) throw new InvalidOperationException($"文件不存在: {path}");
        var db = new Database(false, true);
        db.ReadDwgFile(path, FileOpenMode.OpenForReadAndAllShare, false, null);
        using var tr = db.TransactionManager.StartTransaction();
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        var layers = new List<string>();
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        foreach (ObjectId id in lt)
            layers.Add(((LayerTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name);
        var entityTypes = new Dictionary<string, int>();
        foreach (ObjectId id in ms)
        {
            var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
            var t = e.GetType().Name;
            entityTypes[t] = (entityTypes.TryGetValue(t, out var c) ? c : 0) + 1;
        }
        return new Dictionary<string, object>
        {
            ["path"] = path,
            ["layer_count"] = layers.Count,
            ["layers"] = layers,
            ["entity_summary"] = entityTypes,
        };
    }

    private static object MeasureDistance(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        // M4-G3 修（schema 对齐）：p1/p2:object 坐标点距（SchemaValidator 契约）——原 handle1/handle2 脱节
        var x1 = GetDouble(p, "p1", "x"); var y1 = GetDouble(p, "p1", "y");
        var x2 = GetDouble(p, "p2", "x"); var y2 = GetDouble(p, "p2", "y");
        var dist = Math.Sqrt(Math.Pow(x2 - x1, 2) + Math.Pow(y2 - y1, 2));
        return new Dictionary<string, object> { ["distance"] = dist, ["p1"] = new Dictionary<string, object> { ["x"] = x1, ["y"] = y1 }, ["p2"] = new Dictionary<string, object> { ["x"] = x2, ["y"] = y2 } };
    }

    private static object MeasureDistanceLegacy(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var h1 = ((System.Text.Json.JsonElement)p["handle1"]).GetString()!;
        var h2 = ((System.Text.Json.JsonElement)p["handle2"]).GetString()!;
        var e1 = FindByHandle(tr, GssoftApp.DocumentManager.MdiActiveDocument!.Database, h1) ?? throw new InvalidOperationException($"句柄 {h1} 未找到");
        var e2 = FindByHandle(tr, GssoftApp.DocumentManager.MdiActiveDocument!.Database, h2) ?? throw new InvalidOperationException($"句柄 {h2} 未找到");
        var ext1 = e1.GeometricExtents; var ext2 = e2.GeometricExtents;
        var dx = (ext1.MinPoint.X + ext1.MaxPoint.X) / 2 - (ext2.MinPoint.X + ext2.MaxPoint.X) / 2;
        var dy = (ext1.MinPoint.Y + ext1.MaxPoint.Y) / 2 - (ext2.MinPoint.Y + ext2.MaxPoint.Y) / 2;
        var dist = Math.Sqrt(dx * dx + dy * dy);
        return new Dictionary<string, object> { ["handle1"] = h1, ["handle2"] = h2, ["distance"] = dist };
    }

    private static object IntersectWith(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        return BlockIntersect(p);   // 同 BlockIntersect（曲线交点）
    }

    private static object PointInPoly(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var x = GetDouble(p, "point", "x"); var y = GetDouble(p, "point", "y");
        // M4-G3 修（schema 对齐）：polygon:array 坐标（SchemaValidator 契约）——原 polyline_handle 脱节
        var polyPts = ((System.Text.Json.JsonElement)p["polygon"]).EnumerateArray().Select(pt =>
        {
            var px = pt.TryGetProperty("x", out var pxv) ? pxv.GetDouble() : 0;
            var py = pt.TryGetProperty("y", out var pyv) ? pyv.GetDouble() : 0;
            return (px, py);
        }).ToList();
        var inside = false;
        for (int a = 0, b = polyPts.Count - 1; a < polyPts.Count; b = a++)
        {
            var (ax, ay) = polyPts[a];
            var (bx, by) = polyPts[b];
            if ((ay > y) != (by > y) && x < (bx - ax) * (y - ay) / (by - ay) + ax)
                inside = !inside;
        }
        return new Dictionary<string, object> { ["inside"] = inside, ["point"] = new Dictionary<string, object> { ["x"] = x, ["y"] = y } };
    }

    private static object PointInPolyLegacy(Dictionary<string, object> p)
    {
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var x = GetDouble(p, "point", "x"); var y = GetDouble(p, "point", "y");
        var handle = ((System.Text.Json.JsonElement)p["polyline_handle"]).GetString()!;
        var poly = FindByHandle(tr, GssoftApp.DocumentManager.MdiActiveDocument!.Database, handle) as Polyline
            ?? throw new InvalidOperationException($"句柄 {handle} 非多段线");
        // 射线法
        var pts = new List<Point2d>();
        for (var i = 0; i < poly.NumberOfVertices; i++) pts.Add(poly.GetPoint2dAt(i));
        bool inside = false;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
        {
            if ((pts[i].Y > y) != (pts[j].Y > y) &&
                x < (pts[j].X - pts[i].X) * (y - pts[i].Y) / (pts[j].Y - pts[i].Y) + pts[i].X)
                inside = !inside;
        }
        return new Dictionary<string, object> { ["point"] = new Dictionary<string, object> { ["x"] = x, ["y"] = y }, ["inside"] = inside };
    }



    /// <summary>回退 v2（UNDO Mark/Back 机制）——Mark：批量前栈上打标记（主线程调用）</summary>
    private static object UndoMark()
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        doc.SendStringToExecute("UNDO Mark ", true, true, false);
        return new Dictionary<string, object> { ["mark"] = "queued" };
    }

    /// <summary>回退 v2——Back：一次命令精确撤回 Mark 处</summary>
    private static object UndoBack()
    {
        var doc = GssoftApp.DocumentManager.MdiActiveDocument!;
        doc.SendStringToExecute("UNDO Back ", true, true, false);
        return new Dictionary<string, object> { ["back"] = "queued" };
    }



    /// <summary>回退 v2——删除式回退原子件：按 handle 精确擦除（主线程事务内）</summary>
    private static object EraseEntity(Dictionary<string, object> p)
    {
        var hV = p["handle"];
        var handle = hV is System.Text.Json.JsonElement je ? je.GetString()! : hV?.ToString() ?? throw new ArgumentException("缺 handle");
        var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
        var ent = FindByHandle(tr, GssoftApp.DocumentManager.MdiActiveDocument!.Database, handle) ?? throw new InvalidOperationException($"句柄 {handle} 未找到");
        ent.UpgradeOpen();
        ent.Erase();
        // §9.2 B0a 缺陷修（2026-12-04）：live 累计范围不随删除回退——删光新建实体后
        // zoom_extents 仍缩放到已删除内容的旧范围=空白视图（用户实测）。删除即失效 live，
        // 回落 db.Extmin/Extmax 权威范围。
        _liveMinX = double.MaxValue; _liveMinY = double.MaxValue;
        _liveMaxX = double.MinValue; _liveMaxY = double.MinValue;
        return new Dictionary<string, object> { ["handle"] = handle, ["erased"] = true };
    }
        /// <summary>M5 #34 修复：新建图层改独立事务（事务内新建 LayerTableRecord+Add 死锁——#34 实锤；且存在即报错边界不变）</summary>
        private static object CreateLayer(Dictionary<string, object> p)
        {
            var name = ((System.Text.Json.JsonElement)p["name"]).GetString()!;
            var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
            // 预检（独立事务外——只读）
            using (var trPre = db.TransactionManager.StartTransaction())
            {
                var ltPre = (LayerTable)trPre.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (ltPre.Has(name)) throw new InvalidOperationException($"层 {name} 已存在——新建请用其他名称（set_layer_props 改既有层）");
                trPre.Commit();
            }
            var color = 7;
            if (p.TryGetValue("color", out var col)) color = Convert.ToInt32(((System.Text.Json.JsonElement)col).GetDouble());
            // 独立事务（非共享 TopTransaction——#34 死锁规避）+ AddNewlyCreatedDBObject 注册
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
                var ltr = new LayerTableRecord { Name = name };
                ltr.Color = CadColor.FromColorIndex(ColorMethod.ByAci, (short)color);
                var ltrId = lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
                tr.Commit();
            }
            return new Dictionary<string, object> { ["name"] = name, ["created"] = true, ["color"] = color };
        }

        /// <summary>M5 批B-1 删除图层（空层才可删——有实体引用时报错）
        /// v1.1 Track1.2 C5（2026-12-19，用户批方案 a）：复核口径对齐——模型空间→模型空间+全部布局
        /// （与 list_layers entity_count 同口径）；顺修既有隐患：e.Layer==name 大小写敏感漏检
        /// （lt.Has 不敏感可过存在检查、引用检查漏检直接删有实体层）→ 统一 OrdinalIgnoreCase。</summary>
        private static object DeleteLayer(Dictionary<string, object> p)
        {
            var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
            var name = ((System.Text.Json.JsonElement)p["name"]).GetString()!;
            var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(name)) throw new InvalidOperationException($"层 {name} 不存在");
            if (name == "0") throw new InvalidOperationException("图层 0 不可删除");
            // 引用复核（C5：全布局口径+不敏感比较——先计数再判定，拒绝消息带具体数字）
            var used = CountLayerRefs(tr, db, name);
            if (used > 0) throw new InvalidOperationException($"层 {name} 仍有 {used} 处实体引用（模型空间+全部布局口径）——不可删除（先清空或移动实体）");
            var ltr = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForWrite);
            ltr.UpgradeOpen();
            ltr.Erase();
            return new Dictionary<string, object> { ["name"] = name, ["deleted"] = true };
        }

        /// <summary>C5（v1.1 Track1.2）：图层引用计数——模型空间+全部布局全量实体按层比对（OrdinalIgnoreCase）；
        /// 与 list_layers entity_count / get_block_usage_stats 计数口径一致——审核报表说零就真的零。
        /// M5-#33 教训保持：OfType<Entity> 不用 Cast（ProxyObject 非 Entity——InvalidCast）。</summary>
        private static int CountLayerRefs(Transaction tr, Database db, string layerName)
        {
            var count = 0;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var host = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                if (!host.IsLayout) continue;   // 口径=模型空间+全部布局（与 list_layers perLayer 同面）
                foreach (ObjectId entId in host)
                {
                    if (tr.GetObject(entId, OpenMode.ForRead) is Entity ent
                        && ent.Layer.Equals(layerName, StringComparison.OrdinalIgnoreCase))
                        count++;
                }
            }
            return count;
        }

        /// <summary>v1.1 Track1.2（2026-12-18）：删除块定义（B 族写门禁三重安全）——支腿1"清理瘦身"删步执行工具。
        /// 三重安全：①匿名/布局名前置拒 ②删除前内部二次复核引用计数（调 CountBlockRefs/CountNestedRefs
        /// 与 get_block_usage_stats 同口径——不信任调用方传参）③CAD UNDO 可回退（事务外原生撤销栈）。
        /// 与 delete_layer 同构：拒绝路径全 throw（直通分支 catch → EXECUTION_ERROR 带具体计数）。</summary>
        private static object DeleteBlockDefinition(Dictionary<string, object> p)
        {
            var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
            var name = ((System.Text.Json.JsonElement)p["block_name"]).GetString()!;
            var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
            // ① 匿名块/布局名前置拒（* 前缀=匿名块与布局空间命名域）
            if (name.StartsWith("*")) throw new InvalidOperationException($"块 {name} 为匿名块或布局——不可删除");
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (!bt.Has(name)) throw new InvalidOperationException($"块 {name} 不存在（get_block_usage_stats 可查全表）");
            // ② 内部二次复核（不信任调用方——同口径双计数非双零必拒）
            var direct = CountBlockRefs(tr, db, name);
            var nested = CountNestedRefs(tr, db, name);
            if (direct > 0 || nested > 0)
                throw new InvalidOperationException($"块 {name} 仍有 {direct + nested} 处引用（direct={direct}, nested={nested}）——拒绝删除（先清理引用实体或改用 get_block_usage_stats 复查）");
            // ③ 复核双零过 → 删除（写门禁 Revalidate target 校验在薄桥侧已过）
            var btr = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForWrite);
            btr.UpgradeOpen();
            btr.Erase();
            return new Dictionary<string, object> { ["block_name"] = name, ["deleted"] = true, ["note"] = "块定义已删除——CAD UNDO 可回退" };
        }

        /// <summary>v1.1 Track1.3（2026-12-21）：图纸白盒清理（B 族写门禁）——支腿1"清理瘦身"批量执行工具。
        /// 双符号表：①未引用块定义（CountBlockRefs/CountNestedRefs 双零——与 get_block_usage_stats/
        /// delete_block_definition 同口径，排除 * 匿名块与布局块）②空图层（CountLayerRefs 零引用——
        /// 与 delete_layer 同口径，保护层 0）。dry_run 默认 true：快照清单先行零副作用，人确认后
        /// dry_run=false 再执行；execute 复用 delete_block_definition/delete_layer 同款删除路径
        /// （先复核再删——复核逻辑不信任首扫结果，两遍扫描防窗口期漂移）。
        /// 安全排除（批准方案五点③）：Defpoints/冻结层/锁定层强制跳过，回执 excluded_layers 名单标注；
        /// 匿名块+布局块数量大，回执 excluded_block_count 计数标注（名单不进回执防爆）。
        /// 实现路径注记（⑤）：native GcDbDatabase.purge() 未走托管面终审，用户批（12-21）直接落
        /// 方案C 白盒实现——白名单+逐项复核+dry_run 语义天然贴合，native 整批语义与白名单冲突。
        /// 回执 entity_count 前后（批准方案五点④）：SafeModelSpaceCount 口径（与 _target_stamp 对齐）——
        /// purge 删符号表记录不动实体，前后相等=清理未伤实体的验证指标；size 前后走 save_doc file_size
        /// （skill 配方步 purge→save→get_doc_info，本工具不动文件）。
        /// 拒绝路径全 throw（直通分支 catch → EXECUTION_ERROR）；删除后 CAD UNDO 可回退。</summary>
        private static object PurgeDrawing(Dictionary<string, object> p)
        {
            var dryRun = true;   // 默认 true——快照先行，人确认后再执行（B-17 安全默认值口径）
            if (p.TryGetValue("dry_run", out var dr) && ((System.Text.Json.JsonElement)dr).ValueKind == System.Text.Json.JsonValueKind.False)
                dryRun = false;
            var doc = GssoftApp.DocumentManager.MdiActiveDocument ?? throw new InvalidOperationException("无活动文档");
            var db = doc.Database;
            var tr = db.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var ecBefore = SafeModelSpaceCount(db);   // 五点④：前后 entity_count——验证"清理未伤实体"

            // v1.1 热修（2026-12-22）：首扫走单遍引用索引 O(N)——替代逐块双计数 O(N×M)
            //（原实现 1,260 块 ≈ 9,100 万次 GetObject → 30s EXECUTION_TIMEOUT → MainChannelDead 全通道污染）
            var idx = BuildRefIndex(tr, db);
            var directMap = idx.direct;
            var nestedMap = idx.nested;
            var layerMap = idx.layerRefs;
            int D(string n) => directMap.TryGetValue(n, out var v) ? v : 0;
            int Nn(string n) => nestedMap.TryGetValue(n, out var v) ? v : 0;
            int L(string n) => layerMap.TryGetValue(n, out var v) ? v : 0;

            // ① 扫描：未引用块定义（复用 get_block_usage_stats 双计数口径——排除匿名块+布局块）
            var purgeBlocks = new List<string>();
            var excludedBlockCount = idx.excludedBlockCount;
            foreach (ObjectId id in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (btr.Name.StartsWith("*") || btr.IsLayout) continue;
                if (D(btr.Name) == 0 && Nn(btr.Name) == 0)
                    purgeBlocks.Add(btr.Name);
            }
            // ② 扫描：空图层（CountLayerRefs 零引用口径——层 0 恒保护同 delete_layer；Defpoints/
            //    冻结/锁定强制排除并回执标注——批准方案五点③）
            var purgeLayers = new List<string>();
            var excludedLayers = new List<string>();
            foreach (ObjectId id in lt)
            {
                var ltr = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (ltr.IsErased) continue;
                if (ltr.Name == "0") { excludedLayers.Add($"{ltr.Name}(基线层保护)"); continue; }
                if (ltr.Name.StartsWith("*")) { excludedLayers.Add($"{ltr.Name}(匿名/特殊层)"); continue; }
                if (ltr.Name.Equals("Defpoints", StringComparison.OrdinalIgnoreCase))
                { excludedLayers.Add($"{ltr.Name}(Defpoints 语义保护层)"); continue; }
                if (ltr.IsFrozen) { excludedLayers.Add($"{ltr.Name}(冻结层)"); continue; }
                if (ltr.IsLocked) { excludedLayers.Add($"{ltr.Name}(锁定层)"); continue; }
                if (L(ltr.Name) == 0)
                    purgeLayers.Add(ltr.Name);
            }

            if (dryRun)
            {
                return new Dictionary<string, object>
                {
                    ["dry_run"] = true,
                    ["purge_blocks"] = purgeBlocks,
                    ["purge_layers"] = purgeLayers,
                    ["block_count"] = purgeBlocks.Count,
                    ["layer_count"] = purgeLayers.Count,
                    ["excluded_block_count"] = excludedBlockCount,
                    ["excluded_layers"] = excludedLayers,
                    ["entity_count_before"] = ecBefore,
                    ["note"] = "快照清单（零副作用）——确认后 dry_run=false 执行；删除后 CAD UNDO 可回退",
                };
            }

            // ③ 执行：块定义逐个删除（复核双零——不信任首扫；先删块引用计数再失效防漂移）
            var deletedBlocks = new List<string>();
            var failedBlocks = new List<string>();
            foreach (var name in purgeBlocks)
            {
                try
                {
                    if (CountBlockRefs(tr, db, name) > 0 || CountNestedRefs(tr, db, name) > 0)
                    { failedBlocks.Add(name); continue; }   // 窗口期新增引用——跳过不删（保守侧）
                    var btr = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForWrite);
                    btr.UpgradeOpen();
                    btr.Erase();
                    deletedBlocks.Add(name);
                }
                catch { failedBlocks.Add(name); }
            }
            // ④ 执行：空图层逐个删除（复核零引用——先块后层：删块后其嵌套实体随之消失，层复核更准）
            var deletedLayers = new List<string>();
            var failedLayers = new List<string>();
            foreach (var name in purgeLayers)
            {
                try
                {
                    if (CountLayerRefs(tr, db, name) > 0)
                    { failedLayers.Add(name); continue; }   // 删块后引用仍非零（自证首扫过期）——跳过
                    var ltr = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForWrite);
                    ltr.UpgradeOpen();
                    ltr.Erase();
                    deletedLayers.Add(name);
                }
                catch { failedLayers.Add(name); }
            }
            var ecAfter = SafeModelSpaceCount(db);   // 五点④：前后相等=清理未伤实体
            return new Dictionary<string, object>
            {
                ["dry_run"] = false,
                ["deleted_blocks"] = deletedBlocks,
                ["deleted_layers"] = deletedLayers,
                ["skipped_blocks"] = failedBlocks,
                ["skipped_layers"] = failedLayers,
                ["excluded_block_count"] = excludedBlockCount,
                ["excluded_layers"] = excludedLayers,
                ["entity_count_before"] = ecBefore,
                ["entity_count_after"] = ecAfter,
                ["block_count"] = deletedBlocks.Count,
                ["layer_count"] = deletedLayers.Count,
                ["note"] = $"清理完成：{deletedBlocks.Count} 块定义 + {deletedLayers.Count} 空图层已删——CAD UNDO 可回退；entity_count 前后相等=未伤实体（size 变化经 save_doc 后看 file_size）",
            };
        }

        /// <summary>M5 批A-3 保存当前文档</summary>
        private static object SaveDoc(Dictionary<string, object> p)
        {
            var doc = GssoftApp.DocumentManager.MdiActiveDocument ?? throw new InvalidOperationException("无活动文档");
            // M5-#39 修：SaveAs 在 Invoker 文档锁内再 lock(db) 触发"Operation is not valid"——
            // 且异常与落盘结果不一致（SaveAs 实际成功）——改为：落盘时间戳核验为准+去内层 lock
            var fi = new System.IO.FileInfo(doc.Name);
            var before = fi.Exists ? fi.LastWriteTimeUtc : System.DateTime.MinValue;
            Exception? saveErr = null;
            try
            {
                doc.Database.SaveAs(doc.Name, true, DwgVersion.Current, doc.Database.SecurityParameters);
            }
            catch (Exception ex) { saveErr = ex; }
            var fi2 = new System.IO.FileInfo(doc.Name);
            var savedOk = fi2.Exists && fi2.LastWriteTimeUtc > before;
            if (!savedOk && saveErr is not null) throw saveErr;   // 真失败才抛
            // v1.1 Track1.2 增密④：file_size——瘦身前后字节对比（FileInfo 现成零额外 IO）
            var receipt = new Dictionary<string, object> { ["saved"] = true, ["path"] = doc.Name };
            if (savedOk) receipt["file_size"] = fi2.Length;
            return receipt;
        }

        /// <summary>v1.1 热修（2026-12-22）：单遍引用索引——O(N) 替代"逐块双计数"O(N×M)。
        /// 病灶定量：1,260 块 × CountBlockRefs+CountNestedRefs（每次全量遍历 ~7.25 万实体）
        /// ≈ 9,100 万次 GetObject → 主线程 30s 必超时 → MainChannelDead 污染全通道瘫。
        /// 口径不变：direct=布局 BTR 顶层 INSERT 解引用比对；nested=用户块定义内部 INSERT
        /// （宿主≠自身不计）；层引用=布局 BTR 全实体按层比对（OrdinalIgnoreCase）。
        /// 与 CountBlockRefs/CountNestedRefs/CountLayerRefs 逐块调用严格同值（首次扫描快照语义）。</summary>
        private static (Dictionary<string, int> direct, Dictionary<string, int> nested, Dictionary<string, int> layerRefs, int excludedBlockCount)
        BuildRefIndex(Transaction tr, Database db)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var direct = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var nested = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var layerRefs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var excludedBlockCount = 0;
            foreach (ObjectId btrId in bt)
            {
                var host = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                bool isLayout = host.IsLayout;
                bool isUserBlock = !isLayout && !host.Name.StartsWith("*");
                foreach (ObjectId entId in host)
                {
                    if (tr.GetObject(entId, OpenMode.ForRead) is not Entity ent) continue;
                    // 层引用口径（C5）：布局 BTR 全实体按层比对
                    if (isLayout)
                    {
                        if (layerRefs.TryGetValue(ent.Layer, out var lc)) layerRefs[ent.Layer] = lc + 1;
                        else layerRefs[ent.Layer] = 1;
                    }
                    if (ent is not BlockReference br) continue;
                    var targetName = (tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord)?.Name;
                    if (string.IsNullOrEmpty(targetName)) continue;
                    if (isLayout)
                    {
                        // direct 口径：布局顶层 INSERT 全计（宿主布局 BTR 不排除自身名）
                        if (direct.TryGetValue(targetName, out var c)) direct[targetName] = c + 1;
                        else direct[targetName] = 1;
                    }
                    else if (isUserBlock && !host.Name.Equals(targetName, StringComparison.OrdinalIgnoreCase))
                    {
                        // nested 口径：用户块定义内部 INSERT（自引用不计）
                        if (nested.TryGetValue(targetName, out var nc)) nested[targetName] = nc + 1;
                        else nested[targetName] = 1;
                    }
                }
            }
            // excludedBlockCount 口径对齐首扫：匿名块+布局块数量（第二次遍历纯计数零实体访问）
            foreach (ObjectId btrId in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                if (btr.Name.StartsWith("*") || btr.IsLayout) excludedBlockCount++;
            }
            return (direct, nested, layerRefs, excludedBlockCount);
        }

        /// <summary>M5 批B-2 另存为</summary>
        private static object SaveAsDoc(Dictionary<string, object> p)
        {
            var doc = GssoftApp.DocumentManager.MdiActiveDocument ?? throw new InvalidOperationException("无活动文档");
            var path = ((System.Text.Json.JsonElement)p["path"]).GetString()!;
            lock (doc.Database)
            {
                doc.Database.SaveAs(path, true, DwgVersion.Current, doc.Database.SecurityParameters);
            }
            return new Dictionary<string, object> { ["saved_as"] = path };
        }

        /// <summary>M5 批B-3 打开文档（切换活动文档——多文档管理）</summary>
        private static object OpenDoc(Dictionary<string, object> p)
        {
            var path = ((System.Text.Json.JsonElement)p["path"]).GetString()!;
            if (!System.IO.File.Exists(path)) throw new InvalidOperationException($"文件不存在: {path}");
            var dm = GssoftApp.DocumentManager;
            foreach (Document d in dm)
                if (string.Equals(d.Name, path, StringComparison.OrdinalIgnoreCase))
                { dm.MdiActiveDocument = d; return new Dictionary<string, object> { ["opened_existing"] = true, ["document_id"] = path }; }
            var nd = dm.Open(path, false);
            dm.MdiActiveDocument = nd;
            return new Dictionary<string, object> { ["opened"] = true, ["document_id"] = path };
        }

        /// <summary>M5 批B-4 改块属性值</summary>
        private static object SetBlockAttr(Dictionary<string, object> p)
        {
            var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
            var handle = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;
            var tag = ((System.Text.Json.JsonElement)p["tag"]).GetString()!;
            var value = ((System.Text.Json.JsonElement)p["value"]).GetString()!;
            var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
            var ent = FindByHandle(tr, db, handle) as BlockReference ?? throw new InvalidOperationException($"句柄 {handle} 非块引用或未找到");
            var br = (BlockReference)ent;
            var changed = false;
            foreach (ObjectId aid in br.AttributeCollection)
            {
                var aref = (AttributeReference)tr.GetObject(aid, OpenMode.ForWrite);
                if (string.Equals(aref.Tag, tag, StringComparison.OrdinalIgnoreCase))
                { aref.TextString = value; changed = true; break; }
            }
            if (!changed) throw new InvalidOperationException($"块 {handle} 无属性 tag={tag}");
            return new Dictionary<string, object> { ["handle"] = handle, ["tag"] = tag, ["value"] = value, ["changed"] = true };
        }

        /// <summary>M5 批B-5 改文字内容</summary>
        private static object ModifyText(Dictionary<string, object> p)
        {
            var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
            var handle = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;
            var text = ((System.Text.Json.JsonElement)p["text"]).GetString()!;
            var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
            var ent = FindByHandle(tr, db, handle);
            if (ent is DBText dt) { dt.UpgradeOpen(); dt.TextString = text; }
            else if (ent is MText mt) { mt.UpgradeOpen(); mt.Contents = text; }
            else throw new InvalidOperationException($"句柄 {handle} 非文字实体（DBText/MText）");
            return new Dictionary<string, object> { ["handle"] = handle, ["text"] = text, ["changed"] = true };
        }

        /// <summary>M5 批B-6a 复制实体（基点+目标点）</summary>
        private static object CopyEntity(Dictionary<string, object> p)
        {
            var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
            var handle = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;
            var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
            var ent = (Entity)FindByHandle(tr, db, handle)!;
            var dxv = GetDouble(p, "target", "x") - GetDouble(p, "base", "x");
            var dy = GetDouble(p, "target", "y") - GetDouble(p, "base", "y");
            var clone = (Entity)ent.Clone();
            clone.TransformBy(Matrix3d.Displacement(new Vector3d(dxv, dy, 0)));
            var bt3 = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt3["*Model_Space"], OpenMode.ForWrite);
            var newId = ms.AppendEntity(clone);
            tr.AddNewlyCreatedDBObject(clone, true);
            return new Dictionary<string, object> { ["handle"] = clone.Handle.ToString(), ["source"] = handle, ["copied"] = true };
        }

        /// <summary>M5 批B-6b 移动实体（基点+目标点位移向量）</summary>
        private static object MoveEntity(Dictionary<string, object> p)
        {
            var tr = GssoftApp.DocumentManager.MdiActiveDocument!.Database.TransactionManager.TopTransaction ?? throw new InvalidOperationException("无活动事务");
            var handle = ((System.Text.Json.JsonElement)p["handle"]).GetString()!;
            var db = GssoftApp.DocumentManager.MdiActiveDocument!.Database;
            var ent = (Entity)FindByHandle(tr, db, handle)!;
            ent.UpgradeOpen();
            var dxv = GetDouble(p, "target", "x") - GetDouble(p, "base", "x");
            var dy = GetDouble(p, "target", "y") - GetDouble(p, "base", "y");
            ent.TransformBy(Matrix3d.Displacement(new Vector3d(dxv, dy, 0)));
            return new Dictionary<string, object> { ["handle"] = handle, ["moved"] = true };
        }

}