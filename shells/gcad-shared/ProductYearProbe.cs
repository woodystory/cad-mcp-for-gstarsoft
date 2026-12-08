using System.Diagnostics;

namespace GcadShell;

/// <summary>B-18（2026-12-06 真机用户抓出）：浩辰 2025 上 <c>gcad_health</c> 的 <c>acad_version</c> 报 "2024"。
/// 真因不是 ACADVER / DXF 版本码映射（AC1032 那套），也不是桥的识别能力——是壳常量：
/// gcad2425 单壳服务 2024+2025 双版本，<c>ProductYearFromAssembly</c> 只能返一个值（"2024"），
/// 于是三渠道同源同错：health 回执 acad_version / gcad_get_doc_info 同字段 / discovery 的 gcad_version。
///
/// 修法：运行期取真值，三级降级——
///   ① 进程主模块 FileVersion 主版本（gcad.exe 25.0.0.0628 → 25 → "2025"）
///   ② exe 所在目录名含 20xx（"…\浩辰CAD2025\gcad.exe" → "2025"）
///   ③ 都拿不到才回落壳名映射，Source="shell"（可观测，便于现场判断该信谁）
/// 探测全程 try/catch——版本号再错也不能让 CAD 崩。</summary>
public static class ProductYearProbe
{
    /// <summary>合法年份区间：挡掉 FileVersion 255.255 / 1.0 之类垃圾值被算成 2255 或 2001</summary>
    private const int MinYear = 2020;
    private const int MaxYear = 2035;

    /// <summary>壳程序集名 → 产品年（兜底语义与 App.ProductYearFromAssembly 一致）</summary>
    public static string FromAssemblyName(string? assemblyName) => assemblyName switch
    {
        "gcad23" => "2023",
        "gcad2425" => "2024",   // 双版本壳无法二选一——仅兜底；真值必须靠运行期探测
        "gcad26" => "2026",
        _ => "2026",
    };

    /// <summary>主版本号 → 产品年："25"→2025、"2025"→2025、越界→null</summary>
    public static string? FromMajor(int major)
    {
        var year = major >= MinYear ? major : (major >= 20 && major <= 99 ? 2000 + major : 0);
        return year >= MinYear && year <= MaxYear ? year.ToString() : null;
    }

    /// <summary>exe 路径 → 产品年：只看 exe 所在目录名，避免盘符/用户名里的四位数字误命中</summary>
    public static string? FromExePath(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return null;
        try
        {
            var dir = Path.GetFileName(Path.GetDirectoryName(exePath));
            if (string.IsNullOrEmpty(dir)) return null;
            for (var i = 0; i + 4 <= dir.Length; i++)
            {
                if (!char.IsDigit(dir[i]) || !char.IsDigit(dir[i + 3])) continue;
                // 数字边界：2025 前后不许接数字（"120250" 不是年份）
                if (i > 0 && char.IsDigit(dir[i - 1])) continue;
                if (i + 4 < dir.Length && char.IsDigit(dir[i + 4])) continue;
                if (!int.TryParse(dir.Substring(i, 4), out var y)) continue;
                if (y >= MinYear && y <= MaxYear) return y.ToString();
            }
        }
        catch { /* 路径解析异常等价于没探测到 */ }
        return null;
    }

    /// <summary>组合判定：file（可信最高）→ path → shell</summary>
    public static (string Year, string Source) Resolve(string? assemblyName, string? exePath, int fileMajor)
    {
        var byMajor = FromMajor(fileMajor);
        if (byMajor is not null) return (byMajor, "file");

        var byPath = FromExePath(exePath);
        if (byPath is not null) return (byPath, "path");

        return (FromAssemblyName(assemblyName), "shell");
    }

    /// <summary>读当前进程主模块（自己读自己）：路径 + FileVersion 主版本。任何失败一律回 (null, 0)。
    /// 注：不读 CAD API 的 Application.Version——那需要在主线程且要过 marshal，此处在模块初始化阶段，越简单越安全。</summary>
    public static (string? ExePath, int FileMajor) ProbeCurrentProcess()
    {
        try
        {
            var exe = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(exe)) return (null, 0);
            var fv = FileVersionInfo.GetVersionInfo(exe);
            var major = fv.FileMajorPart > 0 ? fv.FileMajorPart : fv.ProductMajorPart;
            return (exe, major);
        }
        catch
        {
            return (null, 0);
        }
    }
}
