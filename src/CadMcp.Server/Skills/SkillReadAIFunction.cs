using CadMcp.Server.Skills;
using Microsoft.Extensions.AI;
using System.Text.Json;

namespace CadMcp.Server.Skills;

/// <summary>
/// W1 skill 机制——skill_read 的 MCP 工具载体（机制工具 commit 2）：
/// 链路第⑤步取全文（§3.1）+ 兜底 B 显式点名（§一 1.3）。
/// 纯文件读零权限面：只读 catalog 扫描结果里的 FilePath（路径非用户输入直传，无路径注入面），
/// 不写任何文件、不触碰 CAD；实时读盘无缓存（C3 改完即生效在读取侧的兑现）。
/// </summary>
public sealed class SkillReadAIFunction : AIFunction
{
    private readonly SkillCatalog _catalog;
    public override string Name => "skill_read";
    public override string Description =>
        "读取指定 CAD 技能的 SKILL.md 全文——skill_list 命中任务后（或用户显式点名某技能名）调用；" +
        "返回 frontmatter（name/version/description）与正文全文（工具配方/规则条目/输出格式三段式），" +
        "按文件内工具配方逐步执行。name 以 skill_list 返回的清单为准（大小写不敏感）。" +
        "同名动态工具已在工具面时优先调同名工具；本工具保留作清单兜底与显式点名。";

    public override JsonElement JsonSchema { get; } = JsonSerializer.Deserialize<JsonElement>(
        """{"type":"object","properties":{"name":{"type":"string"}},"required":["name"],"additionalProperties":false}""");

    public SkillReadAIFunction(SkillCatalog catalog) => _catalog = catalog;

    protected override ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        try
        {
            // ① 取参——缺失/空 → 错误回执（三段式，与既有工具口径一致）
            if (!arguments.TryGetValue("name", out var nameObj) || nameObj is null ||
                nameObj.ToString() is not { } name || name.Trim().Length == 0)
                return MakeError("MISSING_NAME", "缺少必填参数 name（技能名）",
                    "先调 skill_list 查看可用技能清单，再以清单中的 name 调用本工具");

            name = name.Trim();

            // ② 实时扫描双源（与 skill_list 同一 catalog 实例——同一扫描口径）
            var listing = _catalog.List();

            // ③ 按 name 匹配（OrdinalIgnoreCase——与 catalog 合并字典同口径）
            var entry = listing.Entries.FirstOrDefault(e =>
                string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
                return MakeError("SKILL_NOT_FOUND", $"未找到技能: {name}",
                    "先调 skill_list 查看可用技能清单；清单里也没有则检查用户区目录（~/cad-mcp-skills/ 或 env CADMCP_SKILL_DIR）文件是否在位");

            // ④ 读全文返回（frontmatter + 正文——配方/规则/输出格式三段式在正文里）
            var content = File.ReadAllText(entry.FilePath);
            var receipt = new Dictionary<string, object>
            {
                ["ok"] = true,
                ["name"] = entry.Name,
                ["source"] = entry.Source,
                ["content"] = content,
                ["file_path"] = entry.FilePath,
            };
            if (entry.Version.Length > 0) receipt["version"] = entry.Version;
            if (entry.Description.Length > 0) receipt["description"] = entry.Description;
            if (entry.Warnings.Count > 0) receipt["warnings"] = entry.Warnings;

            return ValueTask.FromResult<object?>(receipt);
        }
        catch (Exception ex)
        {
            return MakeError("EXECUTION_ERROR", ex.Message,
                "检查 skill 文件状态（是否被移动/删除）与文件系统权限后重试");
        }
    }

    /// <summary>S 族共享错误回执工厂（三段式口径一致）</summary>
    internal static ValueTask<object?> MakeError(string code, string message, string recovery) =>
        ValueTask.FromResult<object?>(new Dictionary<string, object>
        {
            ["ok"] = false,
            ["error"] = new Dictionary<string, object>
            {
                ["code"] = code,
                ["message"] = message,
                ["recovery"] = recovery,
            },
        });
}
