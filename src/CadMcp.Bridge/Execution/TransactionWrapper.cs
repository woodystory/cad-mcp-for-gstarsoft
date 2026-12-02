namespace CadMcp.Bridge.Execution;

/// <summary>SDP §4.4-E / 薄桥⑯ — 真事务包裹（γ 差异化：all-or-nothing + 暂停态三选项）</summary>
public sealed class TransactionWrapper
{
    /// <summary>薄桥⑯ 真事务：Commit 或异常回滚（UNDO 零痕迹）——硬失败→暂停呈报三选项（SDP §6.2）</summary>
    public T Run<T>(Func<T> work) => throw new NotImplementedException("M1.5 — SDP §7.1.3⑯");
}
