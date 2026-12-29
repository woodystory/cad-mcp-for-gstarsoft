using CadMcp.Server.Skills;
using Microsoft.Extensions.AI;
using System.Text.Json;

namespace CadMcp.Server.Skills;

/// <summary>
/// W1 skill 机制——skill_list 的 MCP 工具载体（机制工具，独立于 BridgeAIFunction 管道）：
/// 纯文件读双源目录、无状态幂等、不触碰 CAD（零权限面——机制设计文档 §5.3）。
/// 触发入口 = 本工具的 Description（§1.4 双载体之一，宿主每轮注入 AI 上下文）。
/// </summary>
public sealed class SkillListAIFunction : AIFunction
{
    private readonly SkillCatalog _catalog;
    public override string Name => "skill_list";
    public override string Description =>
        "查看可用 CAD 技能清单（skill 机制）——当用户提到图纸审核、发图前体检、图纸体检、发图前检查、" +
        "重命名、编号重编、错别字校对、清理图纸等 CAD 任务时，" +
        "先调用此工具查看可用技能；返回各技能 name/version/description 全文（含触发话头），" +
        "命中后调 skill_read(name) 取全文按配方执行。实时读盘无缓存（改完即生效）：预置区（安装目录 skills\\）" +
        "+ 用户区（~/cad-mcp-skills/，可 env CADMCP_SKILL_DIR 改址）；同 name 用户区胜出（显式覆盖预置）。";

    public override JsonElement JsonSchema { get; } = JsonSerializer.Deserialize<JsonElement>(
        """{"type":"object","properties":{},"required":[],"additionalProperties":false}""");

    public SkillListAIFunction(SkillCatalog catalog) => _catalog = catalog;

    protected override ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        try
        {
            var listing = _catalog.List();
            var skills = listing.Entries.Select(e =>
            {
                var d = new Dictionary<string, object>
                {
                    ["name"] = e.Name,
                    ["source"] = e.Source,
                };
                if (e.Version.Length > 0) d["version"] = e.Version;
                if (e.Description.Length > 0) d["description"] = e.Description;
                if (e.Warnings.Count > 0) d["warnings"] = e.Warnings;
                return d;
            }).ToList();

            var receipt = new Dictionary<string, object>
            {
                ["ok"] = true,
                ["count"] = skills.Count,
                ["skills"] = skills,
                ["source_dirs"] = new Dictionary<string, object>
                {
                    ["preset"] = _catalog.PresetDir,
                    ["user"] = _catalog.UserDir,
                },
                ["usage"] = "命中任务或用户显式点名后，调 skill_read(name) 取全文按配方执行。" +
                            "本清单即本机 CAD skill 全集（双源已合并）——勿在 agent 技能目录、工作区或磁盘另行搜找 SKILL.md；清单外无隐藏技能。",
            };
            if (listing.CatalogWarnings.Count > 0)
                receipt["catalog_warnings"] = listing.CatalogWarnings;

            return ValueTask.FromResult<object?>(receipt);
        }
        catch (Exception ex)
        {
            // 扫描层意外异常 → 错误作为结果（三段式，与既有工具口径一致）
            return ValueTask.FromResult<object?>(new Dictionary<string, object>
            {
                ["ok"] = false,
                ["error"] = new Dictionary<string, object>
                {
                    ["code"] = "EXECUTION_ERROR",
                    ["message"] = ex.Message,
                    ["recovery"] = "检查 skill 目录配置（CADMCP_SKILL_DIR）与文件系统权限后重试",
                },
            });
        }
    }
}
