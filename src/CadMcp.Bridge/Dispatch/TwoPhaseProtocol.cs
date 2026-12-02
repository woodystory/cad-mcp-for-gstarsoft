using CadMcp.Shared.Envelope;

namespace CadMcp.Bridge.Dispatch;

/// <summary>SDP §4.4-E.3 / 薄桥⑱ 两阶段协议位（纯预留·实现挂 β）——⑪ 挂载点声明。
/// TmAgent 模式（闸门 B P3：浩辰 SendString 异步排队实证）——求值类命令 pending 存储后下轮注入。
/// g1.0 无求值工具族：本文件仅声明接口与记录结构（编译断言面），Dispatcher 不接线任何行为。</summary>
public interface IPendingEvalStore
{
    /// <summary>挂起一个求值请求（cmd 发出但结果未就绪）</summary>
    void Pend(EvalPendingRecord record);

    /// <summary>取回并移除挂起记录（下轮注入时调用）——无挂起返回 null</summary>
    EvalPendingRecord? Take(string requestId);

    /// <summary>挂起数（诊断用）</summary>
    int Count { get; }
}

/// <summary>求值挂起记录（两阶段协议的数据载体）</summary>
public sealed class EvalPendingRecord
{
    public required string RequestId { get; init; }
    public required string Command { get; init; }
    public required DateTime PendedUtc { get; init; }
    /// <summary>结果就绪后的回填槽（下轮注入时取走）</summary>
    public McpResponse? Result { get; set; }
}

/// <summary>内存实现（β 前的唯一形态——单机单实例语义，无持久化需求）</summary>
public sealed class InMemoryPendingEvalStore : IPendingEvalStore
{
    private readonly object _lock = new();
    private readonly Dictionary<string, EvalPendingRecord> _pendings = new();

    public int Count { get { lock (_lock) { return _pendings.Count; } } }

    public void Pend(EvalPendingRecord record)
    {
        lock (_lock) { _pendings[record.RequestId] = record; }
    }

    public EvalPendingRecord? Take(string requestId)
    {
        lock (_lock)
        {
            if (_pendings.TryGetValue(requestId, out var rec))
            {
                _pendings.Remove(requestId);
                return rec;
            }
            return null;
        }
    }
}
