using CadMcp.Server.Tools;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.0-D4 工具目录（V2）——53 条可见/族划分/只读推导</summary>
public class ToolDirectoryTests
{
    [Fact]
    public void Tools_List_59_Visible()
    {
        Assert.True(ToolDirectory.VerifyCount(out var n));
        Assert.Equal(59, n);
    }

    [Fact]
    public void Family_Split_C21_B38()
    {
        var tools = ToolDirectory.Build();
        Assert.Equal(21, tools.Count(t => t.Family == "C"));
        Assert.Equal(38, tools.Count(t => t.Family == "B"));
    }

    [Fact]
    public void ReadOnly_Matches_Family()
    {
        var tools = ToolDirectory.Build();
        Assert.All(tools, t => Assert.Equal(t.Family == "C", t.IsReadOnly));   // C=只读 B=写
    }

    [Fact]
    public void All_Tools_Have_Acad_Prefix()
    {
        Assert.All(ToolDirectory.Build(), t => Assert.StartsWith("gcad_", t.Name));
    }

    // ── U5（v1.1 Track1.2 L2 补测）：新条目派生属性——Build() 反射派生错位回归锁 ──
    [Fact]
    public void U5_New_Entries_Derived_Properties()
    {
        var tools = ToolDirectory.Build();
        var stats = tools.Single(t => t.Name == "gcad_get_block_usage_stats");
        Assert.Equal("C", stats.Family);
        Assert.True(stats.IsReadOnly);
        Assert.Equal("get_block_usage_stats", stats.BridgeCommand);
        var del = tools.Single(t => t.Name == "gcad_delete_block_definition");
        Assert.Equal("B", del.Family);
        Assert.False(del.IsReadOnly);
        Assert.Equal("delete_block_definition", del.BridgeCommand);
        var purge = tools.Single(t => t.Name == "gcad_purge_drawing");   // v1.1 Track1.3 增量
        Assert.Equal("B", purge.Family);
        Assert.False(purge.IsReadOnly);
        Assert.Equal("purge_drawing", purge.BridgeCommand);
    }

    // ── U6（v1.1 Track1.2 L2 补测）：描述兜底全量检测——Descriptions 漏条目静默兜底回归锁 ──
    // 价值最高：Build() 漏描述时不报错不红测试（用通用文案顶上），只有真机模型匹配不到产品锚点才暴露
    //（12-06 实测缺陷同病根）。全量遍历而非只查两条新命令——以后加任何工具漏写描述都自动红。
    [Fact]
    public void U6_All_Entries_Have_Real_Description()
    {
        foreach (var t in ToolDirectory.Build())
            Assert.NotEqual($"浩辰 CAD 命令 {t.BridgeCommand}", t.Description);
    }
}
