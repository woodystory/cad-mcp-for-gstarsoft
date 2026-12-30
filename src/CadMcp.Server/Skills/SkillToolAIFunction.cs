using CadMcp.Server.Skills;
using Microsoft.Extensions.AI;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CadMcp.Server.Skills;

/// <summary>
/// v1.0.1 S 族——skill 动态工具面：每个 catalog skill 注册为同名 MCP 工具。
/// 动机（2026-12-30 实测）：skill 名只活在 skill_list 运行时回执里，不在宿主工具索引上——
/// 用户点名 "cadx-drawing-audit" 时宿主侧检索不命中，自然语句触发呈概率性。
/// 工具名=技能名直接进宿主索引（ToolSearch 按名命中）=最强触发信号。
/// 零权限面纪律与 M 族一致：纯文件读、不走 LoggedCall/CallGates、不进 ToolCommandRegistry/ParamSchemas。
/// Invoke 实时重扫 catalog（name 只烧进工具名不烧内容）——"改完即生效"承诺不破。
/// </summary>
public sealed partial class SkillToolAIFunction : AIFunction
{
    /// <summary>MCP 工具名合法字符集（字母/数字/下划线/连字符/点）——超集跳过注册</summary>
    [GeneratedRegex("^[A-Za-z0-9_.-]+$")]
    private static partial Regex LegalToolName();

    private readonly SkillCatalog _catalog;
    private readonly string _skillName;

    public SkillToolAIFunction(SkillCatalog catalog, string skillName)
    {
        _catalog = catalog;
        _skillName = skillName;
    }

    public override string Name => _skillName;

    /// <summary>Description = 固定头（工具身份）+ frontmatter description（触发词弱信号兜底）+ 固定尾注。
    /// 实时取（不走构造快照）——用户改 SKILL.md 描述后下轮注入即生效，与"改完即生效"口径一致。</summary>
    public override string Description
    {
        get
        {
            var desc = _catalog.List().Entries
                .FirstOrDefault(e => string.Equals(e.Name, _skillName, StringComparison.OrdinalIgnoreCase))
                ?.Description;
            return $"CAD 技能「{_skillName}」的直达工具（本工具即技能本体）" +
                   (string.IsNullOrWhiteSpace(desc) ? "" : $"——{desc}") +
                   "。调用即返回该技能 SKILL.md 全文（工具配方/规则条目/输出格式），" +
                   "按返回全文逐步执行，无需先调 skill_list。";
        }
    }

    public override JsonElement JsonSchema { get; } = JsonSerializer.Deserialize<JsonElement>(
        """{"type":"object","properties":{},"required":[],"additionalProperties":false}""");

    /// <summary>S 族注册准入判定（供工厂批量过滤）：名字合法且不撞保留名</summary>
    public static bool IsRegistrable(string skillName, ISet<string> reservedNames) =>
        skillName.Length > 0 &&
        LegalToolName().IsMatch(skillName) &&
        !reservedNames.Contains(skillName);   // 保留名集合建议 OrdinalIgnoreCase 构建——SDK 名匹配大小写敏感，防御取保守侧

    protected override ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        try
        {
            // 实时重扫（与 skill_read 同一 catalog 口径——同 name 用户区胜出）
            var listing = _catalog.List();
            var entry = listing.Entries.FirstOrDefault(e =>
                string.Equals(e.Name, _skillName, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
                return SkillReadAIFunction.MakeError("SKILL_NOT_FOUND",
                    $"技能已被移除或改名: {_skillName}",
                    "调 skill_list 查看当前可用技能清单");

            var content = File.ReadAllText(entry.FilePath);
            var receipt = new Dictionary<string, object>
            {
                ["ok"] = true,
                ["name"] = entry.Name,
                ["source"] = entry.Source,
                ["content"] = content,
                ["file_path"] = entry.FilePath,
                ["instruction"] = "以上为技能配方全文——按其中工具配方逐步执行，完成前遵循输出格式节呈现铁律。",
            };
            if (entry.Version.Length > 0) receipt["version"] = entry.Version;
            if (entry.Description.Length > 0) receipt["description"] = entry.Description;
            if (entry.Warnings.Count > 0) receipt["warnings"] = entry.Warnings;

            return ValueTask.FromResult<object?>(receipt);
        }
        catch (Exception ex)
        {
            return SkillReadAIFunction.MakeError("EXECUTION_ERROR", ex.Message,
                "检查 skill 文件状态（是否被移动/删除）与文件系统权限后重试");
        }
    }
}
