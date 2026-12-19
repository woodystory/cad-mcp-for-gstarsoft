namespace CadMcp.Server.Skills;

/// <summary>skill_list 单次列举结果（条目 + 目录级警告）</summary>
public sealed class SkillListing
{
    public List<SkillEntry> Entries { get; init; } = new();
    public List<string> CatalogWarnings { get; init; } = new();
}

/// <summary>单个 skill 条目（frontmatter 三字段 + 来源 + 格式缺陷警告——§3.4 显式可见）</summary>
public sealed class SkillEntry
{
    public required string Name { get; init; }
    public string Version { get; init; } = "";
    public string Description { get; init; } = "";
    public string Source { get; set; } = "";              // 预置 / 用户 / 用户（覆盖预置）
    public required string FilePath { get; init; }
    public List<string> Warnings { get; init; } = new();  // 该条目自身的格式缺陷
}

/// <summary>
/// W1 skill 机制（Track 1.1 机制设计文档 §3.3 定案 8）——双源 skill 扫描与合并。
/// 零权限面：纯文件读双源目录、无状态幂等、不触碰 CAD；实时读盘无缓存（C3 改完即生效）。
/// 不进 ToolCommandRegistry/ParamSchemas/ToolDirectory——那是薄桥命令契约池，机制工具独立载体。
/// </summary>
public sealed class SkillCatalog
{
    /// <summary>frontmatter 三字段必填（§2.2）；正文行数上限（§2.5 T3）</summary>
    public const int MaxBodyLines = 200;

    public string PresetDir { get; }
    public string UserDir { get; }

    public SkillCatalog(string presetDir, string userDir)
    {
        PresetDir = presetDir;
        UserDir = userDir;
    }

    /// <summary>生产双源：预置区=安装目录 skills\（server exe 上一级）；用户区=env CADMCP_SKILL_DIR 或 ~/cad-mcp-skills/</summary>
    public static SkillCatalog CreateDefault()
    {
        var preset = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "skills"));
        var user = Environment.GetEnvironmentVariable("CADMCP_SKILL_DIR");
        if (string.IsNullOrWhiteSpace(user))
            user = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "cad-mcp-skills");
        return new SkillCatalog(preset, user);
    }

    /// <summary>实时扫描双源并合并（§3.3：两源全量合并；同 name 用户区胜出并标注）</summary>
    public SkillListing List()
    {
        var catalogWarnings = new List<string>();
        var entries = new List<SkillEntry>();
        var byName = new Dictionary<string, SkillEntry>(StringComparer.OrdinalIgnoreCase);

        if (!Directory.Exists(PresetDir))
            catalogWarnings.Add($"预置区不存在: {PresetDir}（安装包不完整？）");

        AddEntries(Scan(PresetDir), "预置");
        AddEntries(Scan(UserDir), "用户");

        void AddEntries(List<(string Path, string Fallback)> files, string source)
        {
            foreach (var (path, fallback) in files)
            {
                try
                {
                    var lines = File.ReadAllLines(path);
                    var (fields, bodyLines, warns) = ParseFrontmatter(lines, fallback);

                    var name = fields.TryGetValue("name", out var n) && n.Length > 0 ? n : fallback;
                    if (!fields.TryGetValue("name", out var nf) || nf.Length == 0)
                        warns.Add("frontmatter 缺 name（以文件名兜底）");
                    if (!fields.TryGetValue("description", out var d) || d.Length == 0)
                        warns.Add("frontmatter 缺 description（触发载体缺失——该 skill 不会被 description 触发）");
                    if (!fields.TryGetValue("version", out var v) || v.Length == 0)
                        warns.Add("frontmatter 缺 version");
                    if (bodyLines > MaxBodyLines)
                        warns.Add($"正文超限: {bodyLines} 行 > {MaxBodyLines}（§2.5 T3）");

                    var entry = new SkillEntry
                    {
                        Name = name,
                        Version = v ?? "",
                        Description = d ?? "",
                        Source = source,
                        FilePath = path,
                        Warnings = warns,
                    };

                    if (byName.TryGetValue(entry.Name, out var prev))
                    {
                        if (source == "用户")
                        {
                            // §3.3 同 name 冲突：用户区胜出并标注（显式覆盖语义）
                            entry.Source = "用户（覆盖预置）";
                            entries.Remove(prev);
                            entries.Add(entry);
                            byName[entry.Name] = entry;
                        }
                        else
                        {
                            // 同源同名（预置两文件/用户两文件同名）：保留首个 + 目录级警告（不静默吞）
                            catalogWarnings.Add($"同源同名 skill 只保留首个: {entry.Name}（{path}）");
                        }
                    }
                    else
                    {
                        entries.Add(entry);
                        byName.Add(entry.Name, entry);
                    }
                }
                catch (Exception ex)
                {
                    // 单文件读取失败不拖垮整张清单——目录级警告显式可见（优于静默跳过）
                    catalogWarnings.Add($"skill 读取失败: {path} — {ex.Message}");
                }
            }
        }

        return new SkillListing { Entries = entries, CatalogWarnings = catalogWarnings };
    }

    /// <summary>
    /// 单源扫描（每源两种形态，§2.1）：①&lt;root&gt;/&lt;子目录&gt;/SKILL.md（标准形态）②&lt;root&gt;/*.md（散置兼容形态）。
    /// 只扫两层不递归；. 开头隐藏目录/文件跳过。
    /// </summary>
    private static List<(string Path, string Fallback)> Scan(string root)
    {
        var found = new List<(string, string)>();
        if (!Directory.Exists(root)) return found;
        foreach (var dir in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            if (Path.GetFileName(dir).StartsWith(".")) continue;
            var p = Path.Combine(dir, "SKILL.md");
            if (File.Exists(p)) found.Add((p, Path.GetFileName(dir)));
        }
        foreach (var f in Directory.GetFiles(root, "*.md").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            if (Path.GetFileName(f).StartsWith(".")) continue;
            found.Add((f, Path.GetFileNameWithoutExtension(f)));
        }
        return found;
    }

    /// <summary>
    /// frontmatter 行式解析（零第三方依赖）：开头 --- 到闭合 --- 之间取 key: value。
    /// description 的 &gt;/| 折叠形态拼接后续缩进行（真 YAML 形态——1.1 质检 A 定案）；未知字段一律忽略不报错（E-a 向前兼容）。
    /// 返回：字段表 / 正文行数（闭合 --- 之后）/ frontmatter 级警告。
    /// </summary>
    internal static (Dictionary<string, string> Fields, int BodyLines, List<string> Warnings) ParseFrontmatter(
        string[] lines, string fallbackName)
    {
        var warnings = new List<string>();
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (lines.Length == 0 || lines[0].TrimEnd() != "---")
        {
            warnings.Add("缺 frontmatter（文件须以 --- 开头）");
            return (fields, lines.Length, warnings);
        }
        var close = -1;
        for (var i = 1; i < lines.Length; i++)
            if (lines[i].TrimEnd() == "---") { close = i; break; }
        if (close < 0)
        {
            warnings.Add("frontmatter 未闭合（缺结尾 ---）");
            return (fields, lines.Length, warnings);
        }

        for (var i = 1; i < close; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) continue;
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;   // 非键值行忽略
            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            if (value is ">" or "|" or ">-" or "|-")
            {
                var parts = new List<string>();
                var j = i + 1;
                for (; j < close; j++)
                {
                    var l2 = lines[j];
                    if (string.IsNullOrWhiteSpace(l2)) continue;
                    if (l2[0] == ' ' || l2[0] == '\t') parts.Add(l2.Trim());
                    else break;
                }
                value = string.Join(" ", parts);
                i = j - 1;
            }
            fields[key] = value;
        }

        return (fields, lines.Length - close - 1, warnings);
    }
}
