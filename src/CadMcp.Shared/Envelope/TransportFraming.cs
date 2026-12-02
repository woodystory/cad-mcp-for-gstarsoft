namespace CadMcp.Shared.Envelope;

/// <summary>SDP §4.4-B — 帧限流五常量（M1.0 骨架）+ NDJSON 逐行帧读写（M1.3-3 实现）</summary>
public static class FramingLimits
{
    public const long RequestBytes = 16 * 1024 * 1024;   // 16MB
    public const long ResponseBytes = 32 * 1024 * 1024;  // 32MB
    public const int MaxConnections = 8;
    public const int InputTimeoutSeconds = 30;
    public const int WriteTimeoutSeconds = 30;
}

/// <summary>M1.3-3 — 帧读写器（薄桥③：逐行读取+限流+超时）</summary>
public sealed class Framing
{
    /// <summary>限流异常（>16MB 请求拒）</summary>
    public sealed class FrameTooLargeException : Exception
    {
        public FrameTooLargeException(long size) : base($"帧 {size} 字节超限（16MB）") { }
    }

    /// <summary>读一行 NDJSON（带限流——超 16MB 抛 FrameTooLargeException）</summary>
    public string? ReadLine(Stream s)
    {
        using var ms = new MemoryStream();
        var buf = new byte[1];
        long total = 0;
        while (true)
        {
            var n = s.Read(buf, 0, 1);
            if (n == 0) return total == 0 ? null : ms.ToArray().Length == 0 ? null : System.Text.Encoding.UTF8.GetString(ms.ToArray());
            if (buf[0] == (byte)'\n')
                return System.Text.Encoding.UTF8.GetString(ms.ToArray());
            ms.WriteByte(buf[0]);
            total++;
            if (total > FramingLimits.RequestBytes)
                throw new FrameTooLargeException(total);
        }
    }

    /// <summary>写一行 NDJSON（\n 结尾）</summary>
    public void WriteLine(Stream s, string frame)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(frame + "\n");
        if (bytes.Length > FramingLimits.ResponseBytes)
            throw new FrameTooLargeException(bytes.Length);
        s.Write(bytes, 0, bytes.Length);
        s.Flush();
    }
}
