using CadMcp.Bridge.Commands;
using CadMcp.Bridge.Lifecycle;
using CadMcp.Bridge.Transport;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.6-4 真实 NamedPipe 端到端（#13-①）—— NamedPipeServerStream/ClientStream 真内核管道（非 MemoryStream）</summary>
public class RealPipeTests
{
    private static int _seq2 = 0;
    [Fact]
    public async Task Real_Pipe_RoundTrip_Three_Frames()
    {
        var pipeName = $"cad-mcp-e2e-{Guid.NewGuid():N}";
        var app = new AcadApp();
        app.Initialize(pipeName, fakePid: 20000 + System.Threading.Interlocked.Increment(ref _seq2));          // 管道名=token（Initialize 内 CreateReserved）
        Assert.True(app.Transport.Created);

        // 客户端线程：连真管道→发 3 帧→收 3 响应
        var responses = new List<string>();
        var clientTask = Task.Run(async () =>
        {
            await using var client = new System.IO.Pipes.NamedPipeClientStream(".", $"cad-mcp-autocad-{pipeName}",
                System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
            await client.ConnectAsync(5000);     // 5s 连接超时
            var framing = new Framing();
            var frames = new[]
            {
                $"{{\"id\":\"p1\",\"cmd\":\"run_lisp\",\"auth_token\":\"{pipeName}\"}}",
                $"{{\"id\":\"p2\",\"cmd\":\"not_a_command\",\"auth_token\":\"{pipeName}\"}}",
                $"{{\"id\":\"p3\",\"cmd\":\"send_code\",\"auth_token\":\"{pipeName}\"}}",
            };
            foreach (var f in frames)
            {
                framing.WriteLine(client, f);
                responses.Add(framing.ReadLine(client)!);
            }
        });

        // 收单循环已内建（M1.7 StartAcceptLoop 后台线程：WaitForConnection→ReadLine→handler→WriteLine）
        await clientTask;
        Assert.Equal(3, responses.Count);
        Assert.Contains("POLICY_LISP_DENIED", responses[0]);
        Assert.Contains("UNKNOWN_COMMAND", responses[1]);
        Assert.Contains("POLICY_SENDCODE_DISABLED", responses[2]);
        app.Terminate(pipeName);
    }
}
