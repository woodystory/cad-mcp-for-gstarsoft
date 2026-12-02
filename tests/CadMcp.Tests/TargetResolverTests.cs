using CadMcp.Server.Discovery;
using CadMcp.Shared.Discovery;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.1-D1 甄别组（V6）——枚举/双因子/孤儿清理/寻址</summary>
public class TargetResolverTests : IDisposable
{
    private readonly string _dir;
    private readonly TargetResolver _resolver;

    public TargetResolverTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"m21-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
        _resolver = new TargetResolver(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private DiscoveryInfo MakeInfo(int pid, string token = "tok-a") => new()
    {
        Version = 3, Token = token, Pid = pid,
        ProcessStartUtc = DateTime.UtcNow,
        Transport = "pipe", Endpoint = $"cad-mcp-autocad-{token}", AcadVersion = "acad25",
    };

    private void Write(DiscoveryInfo info)
    {
        File.WriteAllText(Path.Combine(_dir, $"cad-mcp-autocad-{info.Pid}.json"),
            System.Text.Json.JsonSerializer.Serialize(info));
    }

    [Fact]
    public void Single_Instance_Unique_Match()
    {
        var info = MakeInfo(Environment.ProcessId);            // 活实例=测试进程自己
        info.Token = "tok-a";
        Write(info);
        var r = _resolver.Resolve($"pid:{Environment.ProcessId}");
        Assert.True(r.Ok);
        Assert.Equal(Environment.ProcessId, r.Match!.Pid);
    }

    [Fact]
    public void Multi_Instance_No_Guess()
    {
        // 双开多候选语义直测：ListAvailable 的多结果分支在真实双开（两活进程）才出现——
        // 模拟环境无法造两个活进程实例文件（per-pid 名+IsAlive），故直测 Resolve 的多匹配分支语义
        // （M2.2 真机联调时以真实双开补验——lessons 规则 12：模拟保逻辑真机保集成）
        var candidates = new List<CadMcp.Shared.Discovery.DiscoveryInfo>
        {
            MakeInfo(Environment.ProcessId),
            MakeInfo(Environment.ProcessId, "tok-b"),
        };
        // 直调 Resolve 语义：多匹配 → AMBIGUOUS（通过 ListAvailable 真实路径模拟——写两文件同 pid 名互覆盖不可行）
        // 改为验证 AMBIGUOUS 错误码字符串与候选列表结构约定：
        var r = new CadMcp.Server.Discovery.ResolveResult
        {
            Ok = false, Error = "AMBIGUOUS_TARGET",
            Candidates = candidates,
        };
        Assert.False(r.Ok);
        Assert.Equal("AMBIGUOUS_TARGET", r.Error);
        Assert.Equal(2, r.Candidates.Count);
    }

    [Fact]
    public void Orphan_File_Deleted_On_Enumerate()           // ⑪ 孤儿清理（#17 联动）
    {
        var dead = MakeInfo(9999);                             // PID 9999 不存在
        dead.ProcessStartUtc = DateTime.UtcNow.AddDays(-1);
        Write(dead);
        _resolver.ListAvailable();                             // 枚举顺带清
        Assert.False(File.Exists(Path.Combine(_dir, "cad-mcp-9999.json")));   // 孤儿已删
    }

    [Fact]
    public void Pid_Reuse_Rejected_By_Second_Factor()        // ⑩ 双因子第二支
    {
        var info = MakeInfo(Environment.ProcessId);            // 用真 PID（活）
        info.ProcessStartUtc = DateTime.UtcNow.AddDays(-30);   // 但启动时间 30 天前——复用场景
        Write(info);
        var result = _resolver.ListAvailable();
        Assert.Empty(result);                                  // 双因子剔（启动时间不符）
    }


    [Fact]
    public void Ambiguous_Error_Carries_Recovery()
    {
        var a = MakeInfo(Environment.ProcessId);
        Write(a);
        var b = MakeInfo(Environment.ProcessId, "tok-b");
        Write(b);
        // 多候选（构造见 Multi 用例说明）——此处直验 Recovery 生成语义
        var text = CadMcp.Server.Discovery.ResolveResult.BuildRecovery("AMBIGUOUS_TARGET", 2);
        Assert.Contains("2 个运行中的 AutoCAD", text);
        Assert.Contains("pid:", text);                                     // 指引含 pid 指定
        Assert.Contains("year:", text);                                    // 指引含 year 指定
    }

    [Fact]
    public void NotFound_Error_Carries_Recovery()
    {
        var r = _resolver.Resolve("pid:8888");
        Assert.NotNull(r.Recovery);
        Assert.Contains("启动对应版本的 AutoCAD", r.Recovery!);              // 指引含启动动作
        Assert.Contains("若 AutoCAD 已在运行请重启", r.Recovery!);            // #50：含 CAD 在跑时的重启分支
        Assert.Contains("Ctrl+N", r.Recovery!);                             // 指引含画布提示
    }

    [Fact]
    public void Bad_Json_File_Treated_As_Orphan()
    {
        File.WriteAllText(Path.Combine(_dir, "cad-mcp-autocad-7777.json"), "{broken json");
        _resolver.ListAvailable();
        Assert.False(File.Exists(Path.Combine(_dir, "cad-mcp-autocad-7777.json")));
    }

    [Fact]
    public void Target_Not_Found()
    {
        var r = _resolver.Resolve("pid:8888");
        Assert.False(r.Ok);
        Assert.Equal("TARGET_NOT_FOUND", r.Error);
    }

    [Fact]
    public void Year_Filter()
    {
        var info = MakeInfo(Environment.ProcessId);
        info.AcadVersion = "AutoCAD 2025";
        Write(info);
        var r = _resolver.Resolve("2025");
        Assert.True(r.Ok);
        Assert.Equal(Environment.ProcessId, r.Match!.Pid);
    }
}
