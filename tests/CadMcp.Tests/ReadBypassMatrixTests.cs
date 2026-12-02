using CadMcp.Bridge.Dispatch;
using CadMcp.Bridge.Execution;
using CadMcp.Server.Config;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑰ ReadBypass 验收（§7.1.4⑰）：四开关组合矩阵（能力探测>配置）+ 三判据默认拒绝 + NotSupportedException 断言。
/// acad 壳真机 NotSupportedException（跨仓真机项）——挂账 g1.0 集成首测（本测试以占位调度器模拟同语义）。</summary>
public class ReadBypassMatrixTests
{
    /// <summary>能力=false 调度器（acad 壳/占位——物理事实）</summary>
    private sealed class NoCapDriver : ISchedulerDriver
    {
        public bool SupportsReadBypass => false;
        public T ReadDirect<T>(Func<T> readWork) => throw new NotSupportedException("acad 壳无旁路能力");
    }

    /// <summary>能力=true 调度器（gcad ⑫ 驱动的接口面）</summary>
    private sealed class CapDriver : ISchedulerDriver
    {
        public bool SupportsReadBypass => true;
        public T ReadDirect<T>(Func<T> readWork) => readWork();
    }

    // —— 四开关组合矩阵（能力探测 > 配置）——

    [Theory]
    [InlineData(false, false)]   // acad 壳 + 配置关 → 主线程
    [InlineData(false, true)]    // acad 壳 + 配置开 → 仍主线程（能力探测优先——防错配强开）
    public void NoCapability_Always_MainThread(bool enabled, bool _)
    {
        Assert.False(ReadBypassGate.ShouldBypass(
            capabilitySupportsReadBypass: false, readBypassEnabled: enabled,
            commandIsReadOnly: true, resultIsSnapshotSafe: true, idempotentSafe: true));
    }

    public static readonly TheoryData<bool, bool, bool, bool, bool, bool> Matrix = new()
    {
        // cap, enabled, ro, snap, idem, expected
        { true,  true,  true,  true,  true,  true },    // gcad + 配置开 + 三判据全过 → 旁路
        { true,  false, true,  true,  true,  false },   // gcad + 配置关 → 主线程（闸①）
        { true,  true,  false, true,  true,  false },   // 判据① 不满足 → 主线程
        { true,  true,  true,  false, true,  false },   // 判据② 不满足 → 主线程
        { true,  true,  true,  true,  false, false },   // 判据③ 不满足 → 主线程
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public void Full_Matrix(bool cap, bool en, bool ro, bool snap, bool idem, bool expected)
    {
        Assert.Equal(expected, ReadBypassGate.ShouldBypass(cap, en, ro, snap, idem));
    }

    // —— NotSupportedException 语义（跨仓真机项的本地等价断言）——

    [Fact]
    public void ReadDirect_On_NoCapability_Throws_NotSupported()
    {
        Assert.Throws<NotSupportedException>(() => ReadBypassGate.ReadDirect(new NoCapDriver(), () => 1));
    }

    [Fact]
    public void ReadDirect_On_Capable_Executes()
    {
        Assert.Equal(42, ReadBypassGate.ReadDirect(new CapDriver(), () => 42));
    }

    // —— 三道闸配置位（种子默认 false）——

    [Fact]
    public void Config_Seed_Default_Is_False()
    {
        var cfg = new DwgMcpConfig();
        Assert.False(cfg.ReadBypassEnabled);   // g1.0 种子默认——β 改一行配置即启用
    }
}
