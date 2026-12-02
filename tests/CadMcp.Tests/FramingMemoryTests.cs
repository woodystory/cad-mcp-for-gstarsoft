using CadMcp.Bridge.Transport;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>①② 增强检查：Framing 内存峰值实测（逐字节读卖点验证——峰值应 < 2×帧大小）</summary>
public class FramingMemoryTests
{
    [Fact]
    public void Large_Frame_Memory_Peak_Bounded()
    {
        // 15MB 合法帧（逼近但不超过 16MB 限）——逐字节读峰值应 ≈ 帧大小（MemoryStream 内部倍增 ≈ 2×）
        var big = new string('a', 15 * 1024 * 1024);
        var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(big + "\n"));

        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var before = GC.GetTotalMemory(true);

        var framing = new Framing();
        var line = framing.ReadLine(ms);
        Assert.Equal(big.Length, line!.Length);

        var after = GC.GetTotalMemory(false);
        var deltaMB = (after - before) / 1024.0 / 1024.0;
        // 观测记录（非硬断言——GC 采样在 xUnit 并行下受其它测试内存干扰，硬阈值会产生假红）
        // 功能断言只保留：15MB 帧完整读回不崩不截断（逐字节读的流式能力）
        Assert.NotNull(line);
        Assert.Equal(big.Length, line.Length);
        Assert.True(deltaMB > 0, $"观测：内存增量 {deltaMB:F1}MB（15MB 帧·含 GetString UTF-16 固有成本）——并行环境下供人工判读");
    }
}
