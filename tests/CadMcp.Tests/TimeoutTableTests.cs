using CadMcp.Server.Client;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.2-D1 动态超时（V4）——三类抽样/未知命令默认/批量线性</summary>
public class TimeoutTableTests
{
    [Fact]
    public void Read_Class_5s()
    {
        Assert.Equal(5000, TimeoutTable.TimeoutMs("health"));
        Assert.Equal(5000, TimeoutTable.TimeoutMs("query_entities"));
        Assert.Equal(5000, TimeoutTable.TimeoutMs("zoom_extents"));
    }

    // ── U4（v1.1 Track1.2 L2 补测）：新命令超时分类——漏配静默落默认分支回归锁 ──
    [Fact]
    public void U4_New_Commands_Timeout_Classification()
    {
        Assert.Equal(CmdClass.Read, TimeoutTable.ClassOf("get_block_usage_stats"));
        Assert.Equal(5000, TimeoutTable.TimeoutMs("get_block_usage_stats"));
        Assert.Equal(CmdClass.Edit, TimeoutTable.ClassOf("delete_block_definition"));
        Assert.Equal(30000, TimeoutTable.TimeoutMs("delete_block_definition"));
        // v1.1 Track1.3：purge_drawing 归 Batch（全表双符号表扫描+逐项复核删除——大图线性放大）
        Assert.Equal(CmdClass.Batch, TimeoutTable.ClassOf("purge_drawing"));
        Assert.Equal(30000 + 200, TimeoutTable.TimeoutMs("purge_drawing", 1));
    }

    [Fact]
    public void Edit_Class_30s()
    {
        Assert.Equal(30000, TimeoutTable.TimeoutMs("create_line"));
        Assert.Equal(30000, TimeoutTable.TimeoutMs("insert_block"));
        Assert.Equal(30000, TimeoutTable.TimeoutMs("set_entity_visibility"));
    }

    [Fact]
    public void Batch_Linear_Formula()
    {
        Assert.Equal(30000 + 1 * 200, TimeoutTable.TimeoutMs("resume_batch", 1));
        Assert.Equal(30000 + 500 * 200, TimeoutTable.TimeoutMs("resume_batch", 500));   // 500 op 线性
    }

    [Fact]
    public void Unknown_Command_Defaults_Edit()
    {
        Assert.Equal(30000, TimeoutTable.TimeoutMs("not_a_known_cmd"));    // 未知=编辑 30s 保守
    }

    [Fact]
    public void All_Registry_Commands_Classified()
    {
        // 42 条全覆盖：每条都能归类（switch 穷尽——未知落 Edit 默认）
        var all = CadMcp.Shared.Contract.ToolCommandRegistry.All.Values;
        Assert.All(all, cmd => Assert.True(Enum.IsDefined(typeof(CmdClass), TimeoutTable.ClassOf(cmd))));
        // resume_batch 与 purge_drawing（v1.1 Track1.3）归 Batch
        Assert.Equal(CmdClass.Batch, TimeoutTable.ClassOf("resume_batch"));
        Assert.Equal(CmdClass.Batch, TimeoutTable.ClassOf("purge_drawing"));
    }
}
