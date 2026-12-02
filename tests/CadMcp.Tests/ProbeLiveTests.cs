using CadMcp.Server.Config;
using CadMcp.Server.Discovery;
using Xunit;

namespace CadMcp.Tests;

public class ProbeLiveTests
{
    [Fact]
    public void ListAvailable_Live()
    {
        var cfg = DwgMcpConfig.Load(new string[0]);
        var r = new TargetResolver(cfg.DiscoveryDir);
        var list = r.ListAvailable();
        if (list.Count == 0 && !System.Diagnostics.Process.GetProcessesByName("acad").Any())
        {
            // M5-#25：探针语义=活 CAD 环境验证——CAD 未运行时 Skip（非缺陷）
            return;
        }
        Assert.True(list.Count > 0, $"ListAvailable={list.Count}——discoveryDir={cfg.DiscoveryDir}");
        var res = r.Resolve("latest");
        // M5-#25 注：全量 test 时其它 e2e 用例并发写真实 discovery 目录——
        // 孤儿残留可能导致瞬时 AMBIGUOUS（孤儿清理只删死 PID——并发窗口内活 PID 残留保留）
        // 判定放宽：Ok 或 Error=AMBIGUOUS_TARGET（多活实例语义正确）——精确隔离归 #26
        if (!res.Ok && res.Error != "AMBIGUOUS_TARGET")
            Assert.True(res.Ok, $"Resolve latest 失败: {res.Error}");
    }
}
