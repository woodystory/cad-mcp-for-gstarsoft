using CadMcp.Server.Config;
using CadMcp.Server.Host;
using CadMcp.Server.Skills;
using CadMcp.Server.Tools;
using Microsoft.Extensions.AI;
using Xunit;

namespace CadMcp.Tests;

/// <summary>
/// W1 skill 机制（Track 1.1 机制设计文档定案 8）——skill_list 双源扫描/解析/合并回归锁。
/// 全部走 tmp 目录注入，零真机文件系统依赖；SkillCatalog 纯函数可单测。
/// </summary>
public class SkillCatalogTests : IDisposable
{
    private readonly string _root;
    private readonly string _preset;
    private readonly string _user;

    public SkillCatalogTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cadmcp-skill-tests", Guid.NewGuid().ToString("N"));
        _preset = Path.Combine(_root, "preset");
        _user = Path.Combine(_root, "user");
        Directory.CreateDirectory(_preset);
        Directory.CreateDirectory(_user);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* tmp 清理失败不阻塞 */ }
    }

    private SkillCatalog MakeCatalog() => new(_preset, _user);

    // ── 锁 1：单行 frontmatter 三字段解析 ──
    [Fact]
    public void Parse_Single_Line_Frontmatter()
    {
        var f = Path.Combine(_preset, "a", "SKILL.md");
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllLines(f,
        [
            "---",
            "name: cadx-demo-a",
            "description: 单行描述文本",
            "version: 0.1.0",
            "---",
            "",
            "## 工具配方",
            "正文第一行",
        ]);

        var listing = MakeCatalog().List();
        var e = Assert.Single(listing.Entries);
        Assert.Equal("cadx-demo-a", e.Name);
        Assert.Equal("0.1.0", e.Version);
        Assert.Equal("单行描述文本", e.Description);
        Assert.Equal("预置", e.Source);
        Assert.Empty(e.Warnings);
    }

    // ── 锁 2：description 的 > 折叠多行形态（真 YAML——1.1 质检 A 定案）拼接为单串 ──
    [Fact]
    public void Parse_Folded_Description()
    {
        var f = Path.Combine(_user, "b.md");   // 散置兼容形态
        File.WriteAllLines(f,
        [
            "---",
            "name: cadx-demo-b",
            "description: >",
            "  发图前审核瘦身：清点零引用块与空图层，出三列体检报表，清理须人工逐条确认。",
            "  当用户提到图纸审核、发图前检查、图纸瘦身、清理图纸时使用。",
            "  只读统计与经确认的删除；不做图层改名、不动标注内容。",
            "version: 0.1.0",
            "---",
            "正文",
        ]);

        var listing = MakeCatalog().List();
        var e = Assert.Single(listing.Entries);
        Assert.Equal("cadx-demo-b", e.Name);
        // YAML > 折叠标量语义：换行折叠为单个空格——AI 消费侧按自然语言理解，空格无碍
        Assert.Equal(
            "发图前审核瘦身：清点零引用块与空图层，出三列体检报表，清理须人工逐条确认。 " +
            "当用户提到图纸审核、发图前检查、图纸瘦身、清理图纸时使用。 " +
            "只读统计与经确认的删除；不做图层改名、不动标注内容。",
            e.Description);
        Assert.Equal("用户", e.Source);
        Assert.Empty(e.Warnings);
    }

    // ── 锁 3：双源全量合并 + 来源字段标注 ──
    [Fact]
    public void List_Merges_Both_Sources_With_Source_Tag()
    {
        WriteSkill(_preset, "preset-skill", "0.1.0", "预置描述");
        WriteSkill(_user, "user-skill", "0.2.0", "用户描述");

        var listing = MakeCatalog().List();
        Assert.Equal(2, listing.Entries.Count);
        Assert.Contains(listing.Entries, e => e.Name == "preset-skill" && e.Source == "预置");
        Assert.Contains(listing.Entries, e => e.Name == "user-skill" && e.Source == "用户");
    }

    // ── 锁 4：同 name 冲突——用户区胜出并标注（§3.3 显式覆盖语义），预置条目不再单列 ──
    [Fact]
    public void List_User_Wins_On_Name_Conflict()
    {
        WriteSkill(_preset, "conflicted", "1.0.0", "预置版描述");
        WriteSkill(_user, "conflicted", "9.9.9", "用户覆盖版描述");

        var listing = MakeCatalog().List();
        var e = Assert.Single(listing.Entries);
        Assert.Equal("用户（覆盖预置）", e.Source);
        Assert.Equal("9.9.9", e.Version);
        Assert.Equal("用户覆盖版描述", e.Description);
    }

    // ── 锁 5：格式缺陷显式可见（§3.4）——缺字段警告 + name 缺失 stem 兜底 + 正文超限 ──
    [Fact]
    public void List_Missing_Fields_And_Overlong_Body_Warn()
    {
        // 缺 name/version（description 在位）——name 以目录名兜底
        var f1 = Path.Combine(_preset, "noname", "SKILL.md");
        Directory.CreateDirectory(Path.GetDirectoryName(f1)!);
        File.WriteAllLines(f1, ["---", "description: 有描述缺名字", "---", "正文"]);

        // 正文超 200 行
        var body = Enumerable.Range(1, 201).Select(i => $"第{i}行").ToArray();
        var f2 = Path.Combine(_user, "toolong.md");
        File.WriteAllLines(f2, ["---", "name: cadx-toolong", "description: 超长正文", "version: 0.1.0", "---", .. body]);

        var listing = MakeCatalog().List();
        Assert.Equal(2, listing.Entries.Count);

        var noname = listing.Entries.Single(e => e.Name == "noname");
        Assert.Contains(noname.Warnings, w => w.Contains("缺 name"));
        Assert.Contains(noname.Warnings, w => w.Contains("缺 version"));

        var toolong = listing.Entries.Single(e => e.Name == "cadx-toolong");
        Assert.Contains(toolong.Warnings, w => w.Contains("正文超限") && w.Contains("201"));
    }

    // ── 锁 6：BuildAll 工具面计数（两机制工具随包发）——59 原子 + skill_list + skill_read = 61 ──
    [Fact]
    public void Factory_Tool_Surface_61_Two_Skill_Tools()
    {
        var cfg = new DwgMcpConfig { DiscoveryDir = Path.Combine(_root, "discovery") };
        var tools = McpToolFactory.BuildAll(cfg).ToList();
        Assert.Equal(61, tools.Count);
        Assert.Contains(tools, t => t.ProtocolTool.Name == "skill_list");
        Assert.Contains(tools, t => t.ProtocolTool.Name == "skill_read");
    }

    // ── 锁 7（skill_read）：命中返回全文 + 元字段（frontmatter + 正文原文） ──
    [Fact]
    public async Task Read_Returns_Full_Content_On_Hit()
    {
        WriteSkill(_preset, "readme-skill", "0.3.0", "读取目标技能");
        var read = new SkillReadAIFunction(MakeCatalog());

        var r = await read.InvokeAsync(new AIFunctionArguments { ["name"] = "readme-skill" }) as Dictionary<string, object>;
        Assert.NotNull(r);
        Assert.Equal(true, r!["ok"]);
        Assert.Equal("readme-skill", r["name"]);
        Assert.Equal("0.3.0", r["version"]);
        var content = Assert.IsType<string>(r["content"]);
        Assert.Contains("name: readme-skill", content);       // frontmatter 在
        Assert.Contains("## 工具配方", content);               // 正文在（WriteSkill 通用正文）
        Assert.Contains("## 规则条目", content);
    }

    // ── 锁 8（skill_read）：未命中 → SKILL_NOT_FOUND + recovery 指引 skill_list ──
    [Fact]
    public async Task Read_Not_Found_Error_Recovery()
    {
        var read = new SkillReadAIFunction(MakeCatalog());
        var r = await read.InvokeAsync(new AIFunctionArguments { ["name"] = "no-such-skill" }) as Dictionary<string, object>;
        Assert.NotNull(r);
        Assert.Equal(false, r!["ok"]);
        var err = Assert.IsType<Dictionary<string, object>>(r["error"]);
        Assert.Equal("SKILL_NOT_FOUND", err["code"]);
        Assert.Contains("skill_list", (string)err["recovery"]);
    }

    // ── 锁 9（skill_read）：缺 name 参数 → MISSING_NAME ──
    [Fact]
    public async Task Read_Missing_Name_Error()
    {
        var read = new SkillReadAIFunction(MakeCatalog());
        var r = await read.InvokeAsync(new AIFunctionArguments()) as Dictionary<string, object>;
        Assert.NotNull(r);
        Assert.Equal(false, r!["ok"]);
        var err = Assert.IsType<Dictionary<string, object>>(r["error"]);
        Assert.Equal("MISSING_NAME", err["code"]);
    }

    // ── 锁 10（skill_read）：name 匹配大小写不敏感（OrdinalIgnoreCase——与 catalog 同口径） ──
    [Fact]
    public async Task Read_Case_Insensitive_Match()
    {
        WriteSkill(_preset, "cadx-case-demo", "0.1.0", "大小写演示");
        var read = new SkillReadAIFunction(MakeCatalog());
        var r = await read.InvokeAsync(new AIFunctionArguments { ["name"] = "CADX-CASE-DEMO" }) as Dictionary<string, object>;
        Assert.NotNull(r);
        Assert.Equal(true, r!["ok"]);
        Assert.Equal("cadx-case-demo", r["name"]);
    }

    // ── 锁 11（skill_list，v1.0.1 B4）：Description 触发词覆盖教程触发句（"发图前体检"教训——
    //    触发词不覆盖用户原话 → agent 不自发调 skill_list → 跑去磁盘搜 SKILL.md，2026-12-29 实证）──
    [Fact]
    public void List_Description_Covers_Trigger_Words()
    {
        var list = new SkillListAIFunction(MakeCatalog());
        Assert.Contains("发图前体检", list.Description);
        Assert.Contains("图纸体检", list.Description);
        Assert.Contains("发图前检查", list.Description);
        Assert.Contains("错别字校对", list.Description);
    }

    // ── 锁 12（skill_list，v1.0.1 B5）：回执 usage 防跑偏提示——清单即全集，勿另行搜找
    //    （同一教训：agent 拿"用户级目录没有"当结论，双机制撞名未防）──
    [Fact]
    public async Task List_Usage_AntiWander_Hint()
    {
        WriteSkill(_preset, "cadx-usage-demo", "0.1.0", "防跑偏演示");
        var list = new SkillListAIFunction(MakeCatalog());
        var r = await list.InvokeAsync(new AIFunctionArguments()) as Dictionary<string, object>;
        Assert.NotNull(r);
        var usage = Assert.IsType<string>(r!["usage"]);
        Assert.Contains("本清单即本机 CAD skill 全集", usage);
        Assert.Contains("勿在 agent 技能目录、工作区或磁盘另行搜找", usage);
        Assert.Contains("清单外无隐藏技能", usage);
    }

    // ── S 族（v1.0.1，2026-12-30）：skill 动态工具面——工具名=技能名进宿主索引 ──

    // 锁 S1：有 skill → BuildSkillTools 产出同名工具且 Description 承载 frontmatter description
    [Fact]
    public async Task SkillTool_Registered_Per_Skill_With_Description()
    {
        WriteSkill(_preset, "cadx-s1-demo", "0.3.0", "直达工具演示");
        var catalog = MakeCatalog();
        var listing = catalog.List();
        var tools = McpToolFactory.BuildSkillTools(catalog, listing.Entries,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)).ToList();
        var t = Assert.Single(tools);
        Assert.Equal("cadx-s1-demo", t.ProtocolTool.Name);
        Assert.Contains("直达工具演示", t.ProtocolTool.Description);
        Assert.Contains("无需先调 skill_list", t.ProtocolTool.Description);
        var fn = new SkillToolAIFunction(MakeCatalog(), "cadx-s1-demo");
        var r1 = await fn.InvokeAsync(new AIFunctionArguments()) as Dictionary<string, object>;
        Assert.NotNull(r1);
        Assert.Equal(true, r1!["ok"]);
    }

    // 锁 S2：空目录 → 零 S 工具（正常空态）
    [Fact]
    public void SkillTool_Empty_Catalog_Yields_None()
    {
        var tools = McpToolFactory.BuildSkillTools(MakeCatalog(), MakeCatalog().List().Entries,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)).ToList();
        Assert.Empty(tools);
    }

    // 锁 S3：撞保留名跳过（skill_list/skill_read/原子工具名）
    [Fact]
    public void SkillTool_Name_Collision_Skipped()
    {
        WriteSkill(_preset, "skill_read", "0.1.0", "撞机制工具名");
        WriteSkill(_preset, "gcad_health", "0.1.0", "撞原子工具名");
        var catalog = MakeCatalog();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "skill_read", "gcad_health" };
        var tools = McpToolFactory.BuildSkillTools(catalog, catalog.List().Entries, reserved).ToList();
        Assert.Empty(tools);
    }

    // 锁 S4：非法工具名跳过（MCP 名规则外字符）
    [Fact]
    public void SkillTool_Illegal_Name_Skipped()
    {
        WriteSkill(_preset, "bad name!", "0.1.0", "非法名");
        var catalog = MakeCatalog();
        var tools = McpToolFactory.BuildSkillTools(catalog, catalog.List().Entries,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)).ToList();
        Assert.Empty(tools);
    }

    // 锁 S5：Invoke 回执 content=文件原文 + instruction 执行指令在位
    [Fact]
    public async Task SkillTool_Invoke_Returns_Full_Content()
    {
        WriteSkill(_preset, "cadx-s5-demo", "1.2.3", "回执全文演示");
        var catalog = MakeCatalog();
        var fn = new SkillToolAIFunction(catalog, "cadx-s5-demo");
        var r = await fn.InvokeAsync(new AIFunctionArguments()) as Dictionary<string, object>;
        Assert.NotNull(r);
        Assert.Equal(true, r!["ok"]);
        Assert.Equal("cadx-s5-demo", r["name"]);
        Assert.Contains("## 工具配方", Assert.IsType<string>(r["content"]));
        Assert.Contains("按其中工具配方逐步执行", Assert.IsType<string>(r["instruction"]));
        Assert.Equal("1.2.3", r["version"]);
    }

    // 锁 S6：skill 被删后 Invoke → SKILL_NOT_FOUND 三段式（实时重扫语义）
    [Fact]
    public async Task SkillTool_Invoke_After_Deletion_SkillNotFound()
    {
        WriteSkill(_preset, "cadx-s6-doomed", "0.1.0", "待删演示");
        var catalog = MakeCatalog();
        var fn = new SkillToolAIFunction(catalog, "cadx-s6-doomed");
        Directory.Delete(Path.Combine(_preset, "cadx-s6-doomed"), recursive: true);
        var r = await fn.InvokeAsync(new AIFunctionArguments()) as Dictionary<string, object>;
        Assert.NotNull(r);
        Assert.Equal(false, r!["ok"]);
        var err = Assert.IsType<Dictionary<string, object>>(r["error"]);
        Assert.Equal("SKILL_NOT_FOUND", err["code"]);
    }

    private static void WriteSkill(string root, string name, string version, string desc)
    {
        var dir = Path.Combine(root, name);
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "SKILL.md"),
        [
            "---",
            $"name: {name}",
            $"description: {desc}",
            $"version: {version}",
            "---",
            "## 工具配方",
            "（示例配方）",
            "",
            "## 规则条目",
            "（示例规则）",
            "",
            "## 输出格式",
            "（示例格式）",
        ]);
    }
}
