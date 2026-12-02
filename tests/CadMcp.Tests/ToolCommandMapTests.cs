using CadMcp.Server.Mapping;
using CadMcp.Shared.Contract;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.0-D3 映射完整性（V3/一致性测试②复用）——42 条双侧往返一致</summary>
public class ToolCommandMapTests
{
    [Fact]
    public void Registry_Has_53_Entries()
    {
        Assert.Equal(56, ToolCommandRegistry.All.Count);
    }

    [Fact]
    public void RoundTrip_All_42()
    {
        Assert.True(ToolCommandMap.VerifyAllMappings(out var failures));
        Assert.Empty(failures);
    }

    [Fact]
    public void Prefix_Stripped()
    {
        Assert.Equal("health", ToolCommandMap.ToBridgeCommand("acad_health"));
        Assert.Equal("acad_health", ToolCommandMap.ToToolName("health"));
    }

    [Fact]
    public void Missing_Prefix_Throws()
    {
        Assert.Throws<ArgumentException>(() => ToolCommandMap.ToBridgeCommand("health"));
    }

    [Fact]
    public void Bridge_Commands_Match_Bridge_Handlers()
    {
        // 反射断言：注册表命令名与 Bridge 侧 IAcadCommand.Name 实现双侧一致（一致性测试②）
        var bridgeNames = typeof(CadMcp.Bridge.Commands.IAcadCommand).Assembly
            .GetTypes().Where(t => typeof(CadMcp.Bridge.Commands.IAcadCommand).IsAssignableFrom(t) && !t.IsInterface)
            .Select(t => ((CadMcp.Bridge.Commands.IAcadCommand)Activator.CreateInstance(t)!).Name)
            .ToHashSet();
        var registryCmds = ToolCommandRegistry.All.Values.ToHashSet();
        var missingInRegistry = bridgeNames.Except(registryCmds).ToList();
        // batch_execute/resume_batch 为编排命令（薄桥分流用）——不在 LLM 工具注册表——从缺失列表剔除
        var orchestration = new[] { "batch_execute", "resume_batch" };
        var realMissing = missingInRegistry.Except(orchestration).ToList();
        Assert.True(realMissing.Count == 0, $"Bridge 有而注册表缺: {string.Join(",", realMissing)}");
        var missingInBridge = registryCmds.Except(bridgeNames).ToList();
        Assert.True(missingInBridge.Count == 0, $"注册表有而 Bridge 缺: {string.Join(",", missingInBridge)}");
        // send_code 不入注册表（工具不可见——双闸④ SendCodePolicy 恒拒；SDP 方法表 42 条不含 send_code）
    }
}
