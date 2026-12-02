using CadMcp.Bridge.Transport;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑩ NamedPipe 收单浩辰适配（响应写加一跳）验收——§7.1.4⑩ 全项：
/// 模拟管道端到端（一致性⑤语义在浩辰适配件上复验）+ 响应写断言（响应经队列、写跳线程消费）。</summary>
public class GcadPipeTransportTests
{
    [Fact]
    public void ProcessFrame_Response_Enqueued_To_Write_Jump()
    {
        // 响应写断言：帧处理后响应既返回又入队（加一跳模型——收单与写解耦的数据面）
        var t = new GcadPipeTransportServer("gcad-test-pipe-1");
        t.CreateReserved();
        t.StartAcceptLoop(frame => $"{{\"id\":\"r1\",\"ok\":true}}");

        var (resp, depth) = t.ProcessFrameWithQueueAssert("{\"id\":\"r1\",\"cmd\":\"health\",\"params\":{},\"auth_token\":\"tok\"}");
        Assert.NotNull(resp);
        Assert.Contains("\"ok\":true", resp!);
        Assert.True(depth >= 1, $"响应应入队（加一跳）——实际 depth={depth}");
        t.Close();
    }

    [Fact]
    public void WriteWorker_Consumes_Queue()
    {
        // 写跳线程消费断言：入队后等待消费，队列归零
        var t = new GcadPipeTransportServer("gcad-test-pipe-2");
        t.CreateReserved();
        t.StartAcceptLoop(_ => "{\"ok\":true}");
        t.ProcessFrame("{\"id\":\"r2\",\"cmd\":\"health\",\"params\":{},\"auth_token\":\"tok\"}");
        Assert.True(t.PendingWriteCount >= 1);

        // 写跳线程 500ms 节拍消费——最多等 2s
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (t.PendingWriteCount > 0 && DateTime.UtcNow < deadline)
            Thread.Sleep(50);
        Assert.Equal(0, t.PendingWriteCount);
        t.Close();
    }

    [Fact]
    public void BlockingQueue_Basic_Semantics()
    {
        // 队列本体：Enqueue/Dequeue 往返 + 空超时返回 null
        var q = new BlockingResponseQueue();
        Assert.Equal(0, q.Count);
        Assert.Null(q.Dequeue(TimeSpan.FromMilliseconds(100)));   // 空队列超时——不阻塞死

        q.Enqueue("a");
        q.Enqueue("b");
        Assert.Equal(2, q.Count);
        Assert.Equal("a", q.Dequeue(TimeSpan.FromMilliseconds(100)));   // FIFO
        Assert.Equal("b", q.Dequeue(TimeSpan.FromMilliseconds(100)));
        Assert.Equal(0, q.Count);
    }
}
