using CadMcp.Server.Config;
using CadMcp.Server.Discovery;
using CadMcp.Server.Client;
using CadMcp.Server.Orchestration;
using CadMcp.Server.Skills;
using CadMcp.Server.Tools;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Server;

namespace CadMcp.Server.Host;

/// <summary>M5-#25 — MCP 工具面工厂（ToolDirectory 43 条目 → AIFunction 动态注册——§7.1.4③ V2 清偿）</summary>
public static class McpToolFactory
{
    /// <summary>构建全部工具的 AIFunction 列表（43 条目——gcad_health 真实现由 LoggedCall 链覆盖）</summary>
    public static IEnumerable<ModelContextProtocol.Server.McpServerTool> BuildAll(DwgMcpConfig cfg)
    {
        var entries = ToolDirectory.Build();
        // 序 4 宿主位过滤（§7.1.1 契约③）：gcad server 固定期望 gstarsoft——三态甄别（通过/autodesk 拒/缺字段拒）
        var resolver = new TargetResolver(cfg.DiscoveryDir, expectedHost: "gstarsoft");
        // B-16 修（2026-12-06 真机）：家族口径一处定死，文案与薄桥自检同步用它——
        // 原实现文案层另看 env，env 缺失时同一进程里"解析用 gstarsoft、文案报 AutoCAD"自相矛盾。
        FailureMatrix.FamilyHint = resolver.Family ?? "gstarsoft";

        // sender 工厂：每次调用惰性解析发现文件 → 唯一目标 → Client（M2.2 语义——Resolve 四步）
        Func<LoggedCall.ISendBoundAsync> senderFactory = () =>
        {
            var r = resolver.Resolve("latest");
            if (!r.Ok || r.Match is null)
                // #50：message 只报事实；恢复指引全权由 BridgeAIFunction catch 的 recovery 四态判定给出
                //（此前拼接 BuildRecovery「请启动 AutoCAD」与 recovery「请重启」打架——用户实测混乱根源之二）
                throw new InvalidOperationException("TARGET_NOT_FOUND: 未发现 CAD 薄桥（无运行实例且无加载记录）");
            // M5-#25 会话绑定注入：health 捕获的 document_id+pid → Owner（薄桥锁内复验消费）
            LoggedCall.TargetBindingOwner? owner = null;
            if (BridgeAIFunction.SessionBinding is { } sb)
                owner = new LoggedCall.TargetBindingOwner { Pid = sb.Pid.ToString(), DocumentId = sb.DocumentId };
            return PluginClient.FromDiscovery(r.Match, owner);
        };

        foreach (var e in entries)
            yield return ModelContextProtocol.Server.McpServerTool.Create(
                new BridgeAIFunction(e, cfg, senderFactory));

        // W1 skill 机制（Track 1.1 定案 8）——机制工具随包发，工具面 58→60：
        // 纯文件读双源目录，不进 ToolCommandRegistry/ParamSchemas（薄桥命令契约池），
        // 不走 LoggedCall/CallGates（零权限面，CAD 离线可用）。58 基准口径不变（原子工具面）。
        var catalog = SkillCatalog.CreateDefault();
        yield return ModelContextProtocol.Server.McpServerTool.Create(
            new SkillListAIFunction(catalog));
        yield return ModelContextProtocol.Server.McpServerTool.Create(
            new SkillReadAIFunction(catalog));
    }
}
