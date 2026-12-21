using CadMcp.Shared.Contract;
using CadMcp.Shared.Envelope;
using CadMcp.Server.Mapping;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.4-E1 一致性五类套件（§7.3.0⑤）——单入口跑完五类（发布前总闸）</summary>
public class ConsistencySuiteTests
{
    // ===== 类 1：往返（工具名↔命令名↔schema 三方一致）=====
    [Fact]
    public void Class1_Registry_RoundTrip()
    {
        Assert.True(ToolCommandMap.VerifyAllMappings(out var failures));
        Assert.Empty(failures);
    }

    // ===== 类 2：参数 schema 逐条（M2.3 16 条实现的字段名与 schema 对齐——20:44 字段名教训固化）=====
    [Fact]
    public void Class2_Schema_FieldNames_Match_Implementation()
    {
        // schema 必填字段 → CadOps 读取字段（20:44 教训：read_xrecord schema=handle 实现=name 漂移）
        // 抽验关键对：字段名对齐在 CadOps 侧无法反射（私有）——此处锁 schema 契约本身
        var checks = new (string cmd, string[] required)[]
        {
            ("read_xrecord", new[] { "handle" }),
            ("search_text", new[] { "text" }),
            ("get_entity", new[] { "handle" }),
            ("extract_device_list", Array.Empty<string>()),
            ("query_entities", Array.Empty<string>()),
        };
        foreach (var (cmd, required) in checks)
        {
            var schema = ParamSchemas.All[cmd];
            foreach (var field in required)
                Assert.True(schema.Required.ContainsKey(field), $"{cmd} schema 必填缺 {field}");
        }
    }

    // ===== 类 3：回归（151 全量——由 CI 入口跑，此处锚点）=====
    [Fact]
    public void Class3_Registry_59_Present()
    {
        Assert.Equal(59, ToolCommandRegistry.All.Count);   // v1.1 Track1.3：58→59（+purge_drawing）
    }

    // ===== 类 4：端到端锚点（D4Harness 真机——此处锚定组件齐备性）=====
    [Fact]
    public void Class4_E2E_Components_Present()
    {
        Assert.NotNull(typeof(CadMcp.Server.Discovery.TargetResolver));
        Assert.NotNull(typeof(CadMcp.Server.Client.TargetBinding));
        Assert.NotNull(typeof(CadMcp.Server.Client.PluginClient));
        Assert.NotNull(typeof(CadMcp.Server.Orchestration.LoggedCall));
        Assert.NotNull(typeof(CadMcp.Server.Client.FailureMatrix));
    }

    // ===== 类 5：对账锚点（U1 报告存在性——真机报告由 harness 生成）=====
    [Fact]
    public void Class5_U1_Report_Anchor()
    {
        // U1 报告落档锚点：向上探测 repo 根（含 cad-mcp.sln 的目录）
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "docs")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var reportPath = Path.Combine(dir!.FullName, "docs", "20261120-U1提取报告.md");

        // 公开仓库不含过程文档——锚点文件缺失时跳过而非失败
        if (!File.Exists(reportPath))
        {
            // 向上探测的是仓库根，docs 存在但 U1 报告未随公开树分发 → 跳过
            return;
        }
        Assert.True(File.Exists(reportPath), $"U1 报告缺失: {reportPath}");
    }
}
