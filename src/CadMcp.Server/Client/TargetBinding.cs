using CadMcp.Shared.Discovery;

namespace CadMcp.Server.Client;

/// <summary>⑫⑬ 守卫判定输出（三态）</summary>
public enum BindingVerdict { Pass, TargetUnconfirmed, DocumentUnconfirmed, TargetChanged, TargetLost }

/// <summary>⑭ Commit 对账结果</summary>
public sealed class CommitResult
{
    public bool Ok { get; init; }
    public string? ErrorCode { get; init; }          // DOCUMENT_CHANGED
    public string? Expected { get; init; }           // 预期 document_id
    public string? Observed { get; init; }           // 观察值（health 回执）
    public string? Recovery { get; init; }           // 恢复命令串
}

/// <summary>SDP §4.5-D.2 — TargetBinding 状态机真实现（M2.1-D2，替换 M1.0 骨架）</summary>
public sealed class TargetBinding
{
    public int Generation { get; private set; } = 1;
    public string? BoundDocumentId { get; private set; }
    public string? BoundPid { get; private set; }
    public bool Lost { get; private set; }
    public bool InstanceVerified { get; set; }       // ⑫ 写前实例验证
    public bool DocumentVerified { get; set; }       // ⑫ 写前活动图验证

    /// <summary>Capture 惰性绑定（⑥步④）——记录当前绑定</summary>
    public void Capture(string pid, string documentId)
    {
        BoundPid = pid;
        BoundDocumentId = documentId;
        InstanceVerified = true;
        DocumentVerified = true;
    }

    /// <summary>⑫ 四守卫（写前）——逐个判定</summary>
    public BindingVerdict CheckGuards()
    {
        if (Lost) return BindingVerdict.TargetLost;                       // 守卫② lost 检查
        if (!InstanceVerified) return BindingVerdict.TargetUnconfirmed;   // 守卫③ 写前实例验证
        if (!DocumentVerified) return BindingVerdict.DocumentUnconfirmed; // 守卫④ 写前活动图验证
        return BindingVerdict.Pass;                                        // 守卫① generation 校验内含于 Validate
    }

    /// <summary>⑬ 发送前 Validate（字节出栈前最后一道）——三查</summary>
    public BindingVerdict ValidateBeforeSend(bool processAlive, int currentGeneration)
    {
        if (!processAlive) { Lost = true; return BindingVerdict.TargetLost; }                  // 进程死
        if (currentGeneration != Generation) return BindingVerdict.TargetChanged;              // generation 变
        return BindingVerdict.Pass;
    }

    /// <summary>⑭ Commit 对账：health 回执 stamp 核对 document_id</summary>
    public CommitResult Commit(string stampDocumentId, Func<string>? recoveryFactory = null)
    {
        if (stampDocumentId == BoundDocumentId)
        {
            Generation++;                     // 绑定提交——generation 推进
            return new CommitResult { Ok = true };
        }
        // 不符：预期 vs 观察并列+恢复命令（⑭过程句）
        return new CommitResult
        {
            Ok = false,
            ErrorCode = "DOCUMENT_CHANGED",
            Expected = BoundDocumentId,
            Observed = stampDocumentId,
            Recovery = recoveryFactory?.Invoke() ?? $"acad_list_layouts → acad_get_doc_info → 重绑后 verify",
        };
    }

    /// <summary>⑮ Recovery 文案生成器：list→switch→verify 结构化命令串</summary>
    public string RecoveryText()
        => "恢复步骤: 1) acad_health 查看当前实例与文档 → 2) acad_query_entities 确认目标图 → 3) 重新绑定（重发原命令）→ 若多实例: 指定 pid:<N> 或 year:<YYYY>";
}
