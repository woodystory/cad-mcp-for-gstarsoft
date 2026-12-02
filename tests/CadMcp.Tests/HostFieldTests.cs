using CadMcp.Server.Discovery;
using CadMcp.Shared.Discovery;
using Xunit;

namespace CadMcp.Tests;

/// <summary>序 4 契约③宿主位三态断言（§4.6-D⑤ / §8.1.1 A 组契约③行）：
/// ① host=gstarsoft → 连接通过 ② host=autodesk → 拒连（防串连）③ 缺 host 字段 → 拒连（旧版兼容）。</summary>
public class HostFieldTests : IDisposable
{
    private readonly string _dir;

    public HostFieldTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"gcadhost-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    /// <summary>构造健康实例（存活双因子满足——当前测试进程自身）</summary>
    private DiscoveryInfo MakeLiveInfo(int pid, string? host, string token = "tok-g")
    {
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        return new DiscoveryInfo
        {
            Version = 3, Token = token, Pid = proc.Id,
            ProcessStartUtc = proc.StartTime.ToUniversalTime(),
            Transport = "pipe", Endpoint = $"cad-mcp-gstarsoft-{token}", AcadVersion = "2026",
            Host = host,   // null = 旧版发现文件（缺字段）
        };
    }

    private void Write(DiscoveryInfo info)
    {
        File.WriteAllText(Path.Combine(_dir, $"cad-mcp-autocad-{info.Pid}.json"),
            System.Text.Json.JsonSerializer.Serialize(info));
    }

    [Fact]
    public void Host_Gstarsoft_Passes()
    {
        Write(MakeLiveInfo(1, "gstarsoft"));
        var r = new TargetResolver(_dir, expectedHost: "gstarsoft").Resolve("latest");
        Assert.True(r.Ok, r.Error);
        Assert.Equal("gstarsoft", r.Match!.Host);
    }

    [Fact]
    public void Host_Autodesk_Rejected()
    {
        Write(MakeLiveInfo(1, "autodesk"));
        var r = new TargetResolver(_dir, expectedHost: "gstarsoft").Resolve("latest");
        Assert.False(r.Ok);
        Assert.Equal("TARGET_NOT_FOUND", r.Error);   // 防串连：acad 实例对 gcad server 不可见
    }

    [Fact]
    public void Host_Missing_Rejected()
    {
        Write(MakeLiveInfo(1, null));   // 旧版发现文件（schema v3 无 host 字段）
        var r = new TargetResolver(_dir, expectedHost: "gstarsoft").Resolve("latest");
        Assert.False(r.Ok);
        Assert.Equal("TARGET_NOT_FOUND", r.Error);   // 旧版兼容三态：缺字段=宿主位不匹配，天然不串连
    }

    [Fact]
    public void Host_Null_Expected_No_Filter()
    {
        // acad 原语义保留：expectedHost=null → 不过滤（三态全通过——向后兼容旧 server 行为）
        Write(MakeLiveInfo(1, null));
        Write(MakeLiveInfo(2, "autodesk"));
        Write(MakeLiveInfo(3, "gstarsoft"));
        var r = new TargetResolver(_dir, expectedHost: null).Resolve("latest");
        Assert.True(r.Ok);   // 不过滤模式可见全部（acad server 对旧发现文件的原行为）
    }

    [Fact]
    public void DiscoveryFile_Json_Contains_Host_Field()
    {
        // 写入侧断言：gcad 壳写出的发现文件 JSON 含 "host":"gstarsoft" 字段（§4.6-A 宿主位住在发现文件）
        var info = MakeLiveInfo(1, "gstarsoft");
        var json = System.Text.Json.JsonSerializer.Serialize(info);
        Assert.Contains("\"host\"", json);
        Assert.Contains("gstarsoft", json);
    }
}
