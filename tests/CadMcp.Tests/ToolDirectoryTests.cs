using CadMcp.Server.Tools;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.0-D4 工具目录（V2）——53 条可见/族划分/只读推导</summary>
public class ToolDirectoryTests
{
    [Fact]
    public void Tools_List_56_Visible()
    {
        Assert.True(ToolDirectory.VerifyCount(out var n));
        Assert.Equal(56, n);
    }

    [Fact]
    public void Family_Split_C20_B36()
    {
        var tools = ToolDirectory.Build();
        Assert.Equal(20, tools.Count(t => t.Family == "C"));
        Assert.Equal(36, tools.Count(t => t.Family == "B"));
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
        Assert.All(ToolDirectory.Build(), t => Assert.StartsWith("acad_", t.Name));
    }
}
