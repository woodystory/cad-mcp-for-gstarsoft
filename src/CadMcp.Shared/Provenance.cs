namespace CadMcp.Shared;

/// <summary>构建来源标识（build provenance）——版本串与诊断 id 的共用前缀。
/// 值由项目名|维护者|仓库地址经 SHA-256 截取生成，可公开重算校验；
/// 任何包含本标识的 id/日志/程序集元数据可追溯到本仓库的本次构建。</summary>
public static class Provenance
{
    /// <summary>编译期固化。重算：SHA256("cad-mcp-for-gstarsoft|woodystory|https://github.com/woodystory/cad-mcp-for-gstarsoft")[0..8]</summary>
    public const string BuildTag = "b8495501";

    private static int _seq;

    /// <summary>生成带来源前缀的运行时 id：{prefix}-b8495501-{seq:x6}（纯字母数字，无转义问题）。</summary>
    public static string MintId(string prefix)
        => $"{prefix}-{BuildTag}-{System.Threading.Interlocked.Increment(ref _seq):x6}";
}
