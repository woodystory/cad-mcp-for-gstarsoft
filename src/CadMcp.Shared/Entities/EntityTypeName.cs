using System;
using System.Collections.Generic;

namespace CadMcp.Shared.Entities;

/// <summary>v1.0.0b·#g19（2026-12-08）：entity_type 输入归一——DXF 名与 .NET 托管类名双向可命中。
/// 真机实证（gcad 12-08 两次踩坑）：query_entities 传 DXF 名 INSERT 静默返回 0——
/// 壳侧按 ent.GetType().Name（.NET 托管名 BlockReference）精确匹配，DXF 名无映射。
/// 抽到 Shared：三壳 Compile Link 源码级共享 + 纯函数零 CAD 依赖 100% 单测（同 FrameRect 模式）。</summary>
public static class EntityTypeName
{
    /// <summary>DXF 名（AI 常用口径）→ .NET 托管类名（壳侧 typeof 匹配口径）。托管名原样通过。</summary>
    private static readonly Dictionary<string, string> DxfAlias = new(StringComparer.OrdinalIgnoreCase)
    {
        ["INSERT"] = "BlockReference",
        ["LWPOLYLINE"] = "Polyline",
        ["POLYLINE"] = "Polyline",          // 老式 2D/3D 多段线托管同为 Polyline 家族（近似归一，宁多勿漏）
        ["ATTDEF"] = "AttributeDefinition",
        ["ATTRIB"] = "AttributeReference",
        ["DIMENSION"] = "Dimension",        // Dimension 是托管基类——按基类名命中各派生
        ["MTEXT"] = "MText",
        ["SOLID"] = "Solid3d",              // DXF SOLID 常指三维实体口语；真正的 2D 填充迹托管名 Trace——罕见，实体口语优先
        ["3DSOLID"] = "Solid3d",
        ["TABLE"] = "Table",
        ["VIEWPORT"] = "Viewport",
        ["XLINE"] = "Xline",
        ["RAY"] = "Ray",
        ["WIPEOUT"] = "Wipeout",
        ["LEADER"] = "Leader",
        ["MULTILEADER"] = "MLeader",
        ["HELIX"] = "Helix",
        ["ARCALIGNEDTEXT"] = "ArcAlignedText",
        ["SECTIONVIEWSTYLE"] = "SectionViewStyle",
    };

    /// <summary>
    /// 归一 entity_type 输入：DXF 别名（INSERT 等）转托管名；未知/托管名原样返回。
    /// 返回 null 表示输入为空——调用方按"不过滤"处理。
    /// 语义：宁归一勿静默零结果（#g19 修复纪律——输入有效就应命中）。
    /// </summary>
    public static string? Normalize(string? entityType)
    {
        if (string.IsNullOrWhiteSpace(entityType)) return null;
        var trimmed = entityType.Trim();
        return DxfAlias.TryGetValue(trimmed, out var mapped) ? mapped : trimmed;
    }

    /// <summary>托管名 → DXF 名（回执展示用，可选能力；无映射返回原样）。</summary>
    public static string ToDxf(string managedName)
        => managedName switch
        {
            "BlockReference" => "INSERT",
            "Polyline" => "LWPOLYLINE",
            "MText" => "MTEXT",
            "AttributeDefinition" => "ATTDEF",
            "AttributeReference" => "ATTRIB",
            "Solid3d" => "3DSOLID",
            _ => managedName.ToUpperInvariant(),
        };
}
