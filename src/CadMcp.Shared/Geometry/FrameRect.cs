using System;

namespace CadMcp.Shared.Geometry;

/// <summary>v1.0.1 候选·B2（2026-12-08）：frame_filter "x1,y1,x2,y2" 显式矩形解析与包含判定。
/// 抽到 Shared 的动机：①三壳（net48×2+net8）Compile Link 源码级共享——壳侧 ExtractDeviceList 与
/// 测试工程共用同一实现，逻辑改动一处生效；②纯函数零依赖——可脱离浩辰/CAD 环境 100% 单测覆盖。
/// 语义（方案 a，用户拍板）：显式矩形两角点；x1&gt;x2 / y1&gt;y2 自动归一；非法输入抛
/// ArgumentException（Shell 侧转 INVALID_PARAMS 回执，不静默忽略——契约缺陷修复纪律）。</summary>
public sealed class FrameRect
{
    public double X1 { get; }
    public double Y1 { get; }
    public double X2 { get; }
    public double Y2 { get; }

    private FrameRect(double x1, double y1, double x2, double y2)
    {
        X1 = x1; Y1 = y1; X2 = x2; Y2 = y2;
    }

    /// <summary>解析 "x1,y1,x2,y2" 四数字（逗号分隔，允许空白）。格式非法抛 ArgumentException。</summary>
    public static FrameRect Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("frame_filter 为空（应为 \"x1,y1,x2,y2\" 四个数字）");
        var parts = text.Split(',');
        if (parts.Length != 4
            || !double.TryParse(parts[0].Trim(), out var x1)
            || !double.TryParse(parts[1].Trim(), out var y1)
            || !double.TryParse(parts[2].Trim(), out var x2)
            || !double.TryParse(parts[3].Trim(), out var y2))
            throw new ArgumentException("frame_filter 须为 \"x1,y1,x2,y2\" 四个数字（两角点坐标）");
        return new FrameRect(x1, y1, x2, y2);
    }

    /// <summary>点包含判定（含边界）——x1&gt;x2 / y1&gt;y2 自动归一，不要求角点顺序。</summary>
    public bool Contains(double x, double y)
    {
        var lx = Math.Min(X1, X2); var hx = Math.Max(X1, X2);
        var ly = Math.Min(Y1, Y2); var hy = Math.Max(Y1, Y2);
        return x >= lx && x <= hx && y >= ly && y <= hy;
    }
}
