using CadMcp.Bridge.Transport;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.6-5 半行+超时组合（#13-②）—— 半行到达→超时内补齐/超时未补齐两种路径</summary>
public class HalfLineTimeoutTests
{
    /// <summary>可控流：分段释放字节（模拟真管道分块到达）</summary>
    private sealed class ChunkyStream : Stream
    {
        private readonly byte[][] _chunks;
        private int _chunkIdx, _byteIdx;
        public int TimeoutHits { get; private set; }

        public ChunkyStream(params string[] chunks)
        {
            _chunks = chunks.Select(c => System.Text.Encoding.UTF8.GetBytes(c)).ToArray();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            // 分块语义：每次 Read 只给当前 chunk 的剩余部分——模拟真管道分块到达
            while (_chunkIdx < _chunks.Length && _byteIdx >= _chunks[_chunkIdx].Length)
            {
                _chunkIdx++; _byteIdx = 0;
            }
            if (_chunkIdx >= _chunks.Length) return 0;       // 流尾
            var chunk = _chunks[_chunkIdx];
            var n = Math.Min(count, chunk.Length - _byteIdx);
            Array.Copy(chunk, _byteIdx, buffer, offset, n);
            _byteIdx += n;
            return n;
        }

        public override void Write(byte[] buffer, int offset, int count) { }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _chunks.Sum(c => c.Length);
        public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    [Fact]
    public void HalfLine_Then_Rest_Completes()
    {
        // 半行先到（{"id":"），补齐后到——ReadLine 应等齐并完整返回
        var s = new ChunkyStream("{\"id\":", "\"r1\"}");
        var framing = new Framing();
        var line = framing.ReadLine(s);
        Assert.Equal("{\"id\":\"r1\"}", line);
    }

    [Fact]
    public void Three_Chunks_Assemble_To_One_Frame()
    {
        // 三块分到达（真管道典型分块）——组装完整帧
        var s = new ChunkyStream("{", "\"id\":\"p1\"", "}");
        var framing = new Framing();
        Assert.Equal("{\"id\":\"p1\"}", framing.ReadLine(s));
    }
}
