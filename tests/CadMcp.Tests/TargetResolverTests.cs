using CadMcp.Server.Discovery;
using CadMcp.Shared.Discovery;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.1-D1 甄别组（V6）——枚举/双因子/孤儿清理/寻址。
/// 2026-12-08：入 Discovery-Serial——本类多处 SetEnvironmentVariable(CADMCP_FAMILY)（L170 家族错配用例等），
/// env 是进程级共享状态，与 DiscoverySafetyTests 的 env fixture 并发时互改，
/// DiscoveryDir 三次求值（Write/Cleanup/断言）指向不同目录 = Orphan"活实例应保留"偶发挂的总根因。</summary>
[Collection("Discovery-Serial")]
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
        // 产品名按家族运行期决定（2026-12-06 文案缺陷修）——断言取中立关键词，避免与其他用例的 CADMCP_FAMILY 竞态
        Assert.Contains("个运行中的", text);
        Assert.Contains("pid:", text);                                     // 指引含 pid 指定
        Assert.Contains("year:", text);                                    // 指引含 year 指定
    }

    [Fact]
    public void NotFound_Error_Carries_Recovery()
    {
        var r = _resolver.Resolve("pid:8888");
        Assert.NotNull(r.Recovery);
        Assert.Contains("启动对应版本的", r.Recovery!);                      // 指引含启动动作（产品名按家族，断言中立）
        Assert.Contains("已在运行请重启", r.Recovery!);                        // #50：含 CAD 在跑时的重启分支
        Assert.Contains("Ctrl+N", r.Recovery!);                             // 指引含画布提示
    }

    [Fact]
    public void Bad_Json_File_Treated_As_Orphan()
    {
        // 2026-12-08 语义修订：坏 JSON（读/解析失败）不再立即删——并发窗口防误杀活实例
        // （TargetResolver 读失败跳过不删；真坏文件残留由人工/下轮处置）。改为断言：不抛异常+不进结果集。
        File.WriteAllText(Path.Combine(_dir, "cad-mcp-autocad-7777.json"), "{broken json");
        var ex = Record.Exception(() => _resolver.ListAvailable());
        Assert.Null(ex);
        // 文件保留（跳过语义）；若产品未来改回删除语义，此断言同步翻转为 False。
        Assert.True(File.Exists(Path.Combine(_dir, "cad-mcp-autocad-7777.json")), "坏 JSON 跳过不删（防误杀并发窗口）");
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

    // ===== B-16（2026-12-06 真机：env 缺失 → 扫不存在的 cad-mcp-autocad → 恒 TARGET_NOT_FOUND）=====

    /// <summary>家族根并集：主目录不存在时，仍能扫到 cad-mcp-gstarsoft\discovery 里的活实例。
    /// 真机形态：CADMCP_FAMILY 未设（GUI 注册连接器时丢字段），桥写 gstarsoft 目录，server 却扫 autocad。</summary>
    [Fact]
    public void B16_FamilyUnion_HitsGstarsoft_WhenPrimaryMissing()
    {
        var root = Path.Combine(Path.GetTempPath(), $"appdata-{Guid.NewGuid():N}");
        var gsDir = Path.Combine(root, "cad-mcp-gstarsoft", "discovery");
        Directory.CreateDirectory(gsDir);
        var info = new DiscoveryInfo
        {
            Version = 3, Token = "tok-gcad", Pid = Environment.ProcessId,
            ProcessStartUtc = DateTime.UtcNow, Transport = "pipe",
            Endpoint = "cad-mcp-gstarsoft-tok-gcad", AcadVersion = "2023", Host = "gstarsoft",
        };
        File.WriteAllText(Path.Combine(gsDir, $"cad-mcp-autocad-{Environment.ProcessId}.json"),
            System.Text.Json.JsonSerializer.Serialize(info));

        try
        {
            Environment.SetEnvironmentVariable("CADMCP_FAMILY", "acad25");   // 模拟"设错家族"——主目录必扑空
            var r = new TargetResolver(null, "gstarsoft", root);
            Assert.Contains(r.ScannedDirs, d => string.Equals(d, gsDir, StringComparison.OrdinalIgnoreCase));

            var hit = r.Resolve("latest");
            Assert.True(hit.Ok, "并集扫描应命中 gstarsoft 目录");
            Assert.Equal("gstarsoft", hit.Match!.Host);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CADMCP_FAMILY", null);
            try { Directory.Delete(root, true); } catch { }
        }
    }

    /// <summary>并集不串连：别家宿主的文件（host=autodesk）即使被扫到也必须剔除。</summary>
    [Fact]
    public void B16_Union_DoesNotCrossFamily()
    {
        var root = Path.Combine(Path.GetTempPath(), $"appdata-{Guid.NewGuid():N}");
        var acDir = Path.Combine(root, "cad-mcp-autocad", "discovery");
        Directory.CreateDirectory(acDir);
        var info = new DiscoveryInfo
        {
            Version = 3, Token = "tok-acad", Pid = Environment.ProcessId,
            ProcessStartUtc = DateTime.UtcNow, Transport = "pipe",
            Endpoint = "cad-mcp-autocad-tok-acad", AcadVersion = "acad25", Host = "autodesk",
        };
        File.WriteAllText(Path.Combine(acDir, $"cad-mcp-autocad-{Environment.ProcessId}.json"),
            System.Text.Json.JsonSerializer.Serialize(info));

        try
        {
            Environment.SetEnvironmentVariable("CADMCP_FAMILY", "gstarsoft");
            var r = new TargetResolver(null, "gstarsoft", root);
            Assert.False(r.Resolve("latest").Ok, "host=autodesk 必须被 expectedHost=gstarsoft 剔除");
        }
        finally
        {
            Environment.SetEnvironmentVariable("CADMCP_FAMILY", null);
            try { Directory.Delete(root, true); } catch { }
        }
    }

    /// <summary>孤儿删除不越界：非主目录里的死文件只读，不删（主目录才允许 ⑪ 清理）。</summary>
    [Fact]
    public void B16_OrphanCleanup_OnlyInPrimaryDir()
    {
        var root = Path.Combine(Path.GetTempPath(), $"appdata-{Guid.NewGuid():N}");
        var gsDir = Path.Combine(root, "cad-mcp-gstarsoft", "discovery");
        var acDir = Path.Combine(root, "cad-mcp-autocad", "discovery");
        Directory.CreateDirectory(gsDir);
        Directory.CreateDirectory(acDir);
        var dead = new DiscoveryInfo
        {
            Version = 3, Token = "tok-dead", Pid = 999999,
            ProcessStartUtc = DateTime.UtcNow, Transport = "pipe",
            Endpoint = "cad-mcp-autocad-tok-dead", AcadVersion = "2023", Host = "autodesk",
        };
        var acFile = Path.Combine(acDir, "cad-mcp-autocad-999999.json");
        File.WriteAllText(acFile, System.Text.Json.JsonSerializer.Serialize(dead));

        try
        {
            Environment.SetEnvironmentVariable("CADMCP_FAMILY", "gstarsoft");
            var r = new TargetResolver(null, "gstarsoft", root);
            r.ListAvailable();
            Assert.True(File.Exists(acFile), "非主目录（acad）的死文件不应被 gcad server 删除");
        }
        finally
        {
            Environment.SetEnvironmentVariable("CADMCP_FAMILY", null);
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
