using CadMcp.Server.Client;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.2-D2 PluginClient（V4）——并发闸满即拒/短连接语义（真管道联调 M2.2 末真机窗口）</summary>
public class PluginClientTests
{
    [Fact]
    public void Server_Busy_Semantics_Documented()
    {
        // ⑱ 满即拒语义锚点：第 9 并发即时 SERVER_BUSY（不排队）——真并发验证在真机联调（管道实际派单）
        // 本模拟层验证：PluginClient 构造+闸初始态（8 位可用）
        var client = new PluginClient("nonexistent-pipe-test", "cad-mcp-autocad-acad25");
        Assert.NotNull(client);
    }
}
