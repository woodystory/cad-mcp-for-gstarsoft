using CadMcp.Shared.Geometry;
using Xunit;

namespace CadMcp.Tests;

/// <summary>v1.0.1 候选·B2（2026-12-08）：FrameRect 纯函数全覆盖——解析/归一/包含/异常。
/// 抽到 Shared 后壳侧 ExtractDeviceList 与此共用同一实现（三壳 Compile Link 源码级共享）。</summary>
public class FrameRectTests
{
    [Fact]
    public void Parse_Normal_Corners()
    {
        var r = FrameRect.Parse("0,0,100,100");
        Assert.Equal(0, r.X1); Assert.Equal(0, r.Y1); Assert.Equal(100, r.X2); Assert.Equal(100, r.Y2);
    }

    [Fact]
    public void Parse_With_Spaces()
    {
        var r = FrameRect.Parse(" 0 , 0 , 100 , 100 ");
        Assert.Equal(100, r.X2);
    }

    [Theory]
    [InlineData("0,0,100")]            // 三段
    [InlineData("0,0,100,100,50")]     // 五段
    [InlineData("a,b,c,d")]            // 非数字
    [InlineData("0,0,,100")]           // 空段
    [InlineData("")]                   // 空串
    public void Parse_Invalid_Throws(string input)
    {
        Assert.Throws<ArgumentException>(() => FrameRect.Parse(input));
    }

    [Fact]
    public void Parse_Null_Throws() => Assert.Throws<ArgumentException>(() => FrameRect.Parse(null));

    [Fact]
    public void Contains_Inside_And_Edge()
    {
        var r = FrameRect.Parse("0,0,100,100");
        Assert.True(r.Contains(50, 50));     // 内
        Assert.True(r.Contains(0, 0));       // 边界（含）
        Assert.True(r.Contains(100, 100));   // 对角（含）
        Assert.False(r.Contains(100.1, 50)); // 越界
        Assert.False(r.Contains(-0.1, 50));  // 负向越界
    }

    [Fact]
    public void Contains_Reversed_Corners_Normalized()
    {
        // x1>x2 / y1>y2（反向角点）——自动归一（Shell 侧不要求模型传序）
        var r = FrameRect.Parse("100,100,0,0");
        Assert.True(r.Contains(50, 50));
        Assert.True(r.Contains(0, 0));
        Assert.False(r.Contains(150, 50));
    }

    [Fact]
    public void Contains_Negative_Coords()
    {
        var r = FrameRect.Parse("-50,-50,50,50");
        Assert.True(r.Contains(0, 0));
        Assert.True(r.Contains(-50, -50));
        Assert.False(r.Contains(50.5, 0));
    }
}
