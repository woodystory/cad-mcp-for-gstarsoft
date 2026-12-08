using System.Text.Json;

namespace CadMcp.Server.Config;

/// <summary>SDP §7.1.4② / §4.5-C — DwgMcpConfig 9 字段（M2.0-D1）</summary>
public sealed class DwgMcpConfig
{
    public string Transport { get; set; } = "stdio";                 // stdio | http
    public int HttpPort { get; set; } = 8791;
    public bool ReadOnlyPolicy { get; set; } = false;                // 只读模式（默认可写=发布语义；DWGMCP_READONLY=true/--readonly true 可收紧——C 用例期 true 遗留已改，2026-12-03 §9.1.0 P-06 实测）
    public bool SendCodeEnabled { get; set; } = false;               // 恒 false（v1.0）
    public string[] SupportedVersions { get; set; } = ["2023", "2024", "2025", "2026"];   // 序 6（壳⑦）：浩辰四版本批（2023/2024/2025/2026）
    public int ResponseBudgetBytes { get; set; } = 1_500_000;        // 回执预算（90MB 流式上限内的响应切片）
    public int CallTimeoutMs { get; set; } = 120_000;
    public string LogLevel { get; set; } = "Info";
    public string DiscoveryDir { get; set; } = "";                   // 空=默认 %LOCALAPPDATA%/cad-mcp/discovery
    public bool ReadBypassEnabled { get; set; } = false;             // ⑰ §4.8.C 闸①③（配置+回退共用位）——g1.0 种子默认 false，β 改一行配置即启用

    /// <summary>预算校验（②过程句：ValidateResponseBudget）——越界抛</summary>
    public void ValidateResponseBudget()
    {
        if (ResponseBudgetBytes is < 100_000 or > 15_000_000)
            throw new InvalidOperationException($"ResponseBudgetBytes 越界: {ResponseBudgetBytes}（允许 100KB-15MB）");
    }

    /// <summary>三层装载：CLI > env > 文件（SDP ②过程句）</summary>
    public static DwgMcpConfig Load(string[] cliArgs, string? configPath = null)
    {
        // ③层 文件（最低优先级）
        var cfg = new DwgMcpConfig();
        var path = configPath ?? FindConfigFile();
        if (path is not null && File.Exists(path))
        {
            var loaded = JsonSerializer.Deserialize<DwgMcpConfig>(File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (loaded is not null) cfg = loaded;
        }

        // ②层 env（覆盖文件）
        cfg.Transport = Environment.GetEnvironmentVariable("DWGMCP_TRANSPORT") ?? cfg.Transport;
        cfg.HttpPort = int.TryParse(Environment.GetEnvironmentVariable("DWGMCP_HTTP_PORT"), out var p) ? p : cfg.HttpPort;
        if (bool.TryParse(Environment.GetEnvironmentVariable("DWGMCP_READONLY"), out var ro)) cfg.ReadOnlyPolicy = ro;
        if (int.TryParse(Environment.GetEnvironmentVariable("DWGMCP_BUDGET"), out var b)) cfg.ResponseBudgetBytes = b;
        cfg.LogLevel = Environment.GetEnvironmentVariable("DWGMCP_LOGLEVEL") ?? cfg.LogLevel;
        cfg.DiscoveryDir = Environment.GetEnvironmentVariable("DWGMCP_DISCOVERY_DIR") ?? cfg.DiscoveryDir;

        // ①层 CLI（最高优先级）—— --transport stdio --port 8791 --readonly true --budget N
        for (var i = 0; i < cliArgs.Length - 1; i++)
        {
            switch (cliArgs[i])
            {
                case "--transport": cfg.Transport = cliArgs[i + 1]; i++; break;
                case "--port": cfg.HttpPort = int.Parse(cliArgs[i + 1]); i++; break;
                case "--readonly": cfg.ReadOnlyPolicy = bool.Parse(cliArgs[i + 1]); i++; break;
                case "--budget": cfg.ResponseBudgetBytes = int.Parse(cliArgs[i + 1]); i++; break;
                case "--config": break;   // 已在 FindConfigFile 处理
            }
        }

        cfg.ValidateResponseBudget();
        return cfg;
    }

    private static string? FindConfigFile()
    {
        // 候选序：CWD（向后兼容）→ exe 同目录（E-05 排障发现：宿主 spawn 的 CWD 不可控——
        // WorkBuddy 连接器代理等宿主不保证 CWD=exe 目录，文件层配置必须在 exe 目录兜底可被发现）。
        var dirs = new List<string> { ".", AppContext.BaseDirectory };
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath);
        if (!string.IsNullOrEmpty(exeDir)) dirs.Add(exeDir);
        return FindConfigFileIn(dirs);
    }

    /// <summary>按候选目录序搜索配置文件（可注入目录序——单测友好；命中即返回首个）</summary>
    public static string? FindConfigFileIn(IEnumerable<string> baseDirs)
    {
        foreach (var dir in baseDirs)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            foreach (var rel in new[] { "dwgmcp.server.json", Path.Combine("config", "dwgmcp.server.json") })
            {
                var cand = Path.Combine(dir, rel);
                if (File.Exists(cand)) return cand;
            }
        }
        return null;
    }
}
