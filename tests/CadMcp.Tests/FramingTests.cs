using CadMcp.Bridge.Transport;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.3-3/5 —— S5 帧边界测试 + 帧往返冒烟（MemoryStream 模拟）</summary>
public class FramingTests
{
    [Fact]
    public void WriteLine_Then_ReadLine_RoundTrip()
    {
        var ms = new MemoryStream();
        var framing = new Framing();
        framing.WriteLine(ms, "{\"id\":\"r1\"}");
        ms.Position = 0;
        Assert.Equal("{\"id\":\"r1\"}", framing.ReadLine(ms));
    }

    [Fact]
    public void Multi_Frame_Sequence()
    {
        var ms = new MemoryStream();
        var framing = new Framing();
        framing.WriteLine(ms, "{\"a\":1}");
        framing.WriteLine(ms, "{\"b\":2}");
        ms.Position = 0;
        Assert.Equal("{\"a\":1}", framing.ReadLine(ms));
        Assert.Equal("{\"b\":2}", framing.ReadLine(ms));
        Assert.Null(framing.ReadLine(ms));      // 流尽→null
    }

    [Fact]
    public void Oversize_Read_Throws()
    {
        // 读侧限流：16MB 无 \n → FrameTooLargeException
        var big = new string('x', (int)FramingLimits.RequestBytes + 10);
        var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(big));
        var framing = new Framing();
        Assert.Throws<Framing.FrameTooLargeException>(() => framing.ReadLine(ms));
    }

    [Fact]
    public void ReadLine_Truncated_Last_Line_Still_Returns_Content()
    {
        // 半行（无 \n 结尾）——读到流尾返回已有内容（等待补齐由上层超时控制）
        var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"partial\":true}"));
        var framing = new Framing();
        Assert.Equal("{\"partial\":true}", framing.ReadLine(ms));
    }
}
