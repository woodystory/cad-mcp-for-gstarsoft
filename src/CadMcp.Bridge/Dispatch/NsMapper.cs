namespace CadMcp.Bridge.Dispatch;

/// <summary>SDP §4.4-H / 薄桥⑬ NsMapper 适配层【新建·零逻辑纪律】。
/// 职责边界（§4.4-H 定案）：只做命名翻译与缺失 API 替代写法分发，禁止夹带业务逻辑——
/// 超 200 行或出现条件业务分支即触发架构评审。
///
/// 双世系切换的落地形态 = **编译期别名**（壳源码 #if GCAD_2023_LEGACY 分支——序 2 实证落地），
/// 本文件承载的是：①别名表自证（映射面文档化）②缺失 API 替代写法分发点（浩辰缺失接口时的统一入口）。
/// 运行时抽象（接口/工厂/反射）零使用——与"零逻辑原则"自洽。</summary>
public static class NsMapper
{
    /// <summary>别名表自证（选型调研 §三 映射表 gcad 侧代码化——两世系共用类名集）。
    /// 键 = acad 侧类型名（Handler 习惯叫法），值 = gcad 双世系下的实际类型（编译期由 using 决定，此处仅作映射面文档与运行期查询用）。</summary>
    public static readonly IReadOnlyDictionary<string, string> AliasTable = new Dictionary<string, string>
    {
        // 命名空间级（4 行 using 的映射面——实际切换由 shells/gcad-shared 条件编译承载）
        ["ApplicationServices"] = "GrxCAD.ApplicationServices (2023) | Gssoft.Gscad.ApplicationServices (2024+)",
        ["Colors"] = "GrxCAD.Colors | Gssoft.Gscad.Colors",
        ["DatabaseServices"] = "GrxCAD.DatabaseServices | Gssoft.Gscad.DatabaseServices",
        ["Geometry"] = "GrxCAD.Geometry | Gssoft.Gscad.Geometry",
        // 程序集级（2023 旧世系 gmdb/gmap vs 2024+ 三件套）
        ["asm-2023"] = "gmdb.dll + gmap.dll（GrxCAD.*）",
        ["asm-2024+"] = "GcDbMgd.dll + GcCoreMgd.dll + GcMgd.dll（Gssoft.Gscad.*）",
    };

    /// <summary>缺失 API 替代写法分发点（A12）：浩辰缺失接口 → 统一登记+分发。
    /// 选型调研已知缺失：Customization 命名空间部分、Utils.EntLast（均有替代写法）。
    /// 每条登记 = acad API 名 → 浩辰替代写法描述；Handler 遇缺失 API 时经此查替代，不自行散落处理。</summary>
    public static readonly IReadOnlyDictionary<string, string> FallbackRegistry = new Dictionary<string, string>
    {
        // 已知缺失（选型调研 §三）——登记替代写法方向；具体实现随 §8 核对结果逐条补
        ["Utils.EntLast"] = "取最后实体：遍历 ModelSpace 尾部 ObjectId（替代写法——序 14 C 族实现时落）",
        ["Customization.*"] = "自定义界面接口部分缺失——工具面不依赖（§1.4 非目标：不做 UI 层）",
    };

    /// <summary>缺失 API 查询（Handler 调用点）——命中返回替代写法描述，未登记返回 null（调用方走 §8 核对补登记）。</summary>
    public static string? TryGetFallback(string acadApiName)
        => FallbackRegistry.TryGetValue(acadApiName, out var fb) ? fb : null;

    /// <summary>⑬ diag 诊断字段构造（A13：原始值+类型——错误路径标准件）。
    /// get_entity 传不存在 handle 场景：{"handle": "1F2A", "handle_type": "String"}。</summary>
    public static Dictionary<string, object> BuildDiag(string paramName, object? rawValue)
        => new()
        {
            [paramName] = rawValue?.ToString() ?? "(null)",
            [paramName + "_type"] = rawValue?.GetType().Name ?? "null",
        };

    /// <summary>异常路径 diag 附加（Dispatcher catch 调用）：扫描请求参数，命中异常消息中出现的原始值 → 该参数进 diag。
    /// 未命中任何参数时返回 null（不产空 diag——回执保持干净）。</summary>
    public static Dictionary<string, object>? BuildDiagFromException(Exception ex, Dictionary<string, object>? reqParams)
    {
        if (reqParams is null || reqParams.Count == 0) return null;
        var msg = ex.Message;
        Dictionary<string, object>? diag = null;
        foreach (var (key, value) in reqParams)
        {
            var raw = value is System.Text.Json.JsonElement je ? je.ToString() : value?.ToString();
            if (raw is not null && raw.Length > 0 && raw.Length < 200 && msg.Contains(raw, StringComparison.Ordinal))
            {
                diag ??= new Dictionary<string, object>();
                diag[key] = raw;
                diag[key + "_type"] = value is System.Text.Json.JsonElement ? "JsonElement:" + value.GetType().Name : value?.GetType().Name ?? "null";
            }
        }
        return diag;
    }
}
