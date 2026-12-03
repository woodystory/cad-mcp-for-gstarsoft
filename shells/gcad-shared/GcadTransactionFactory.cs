#if GCAD_2023_LEGACY
using GrxCAD.ApplicationServices;
using GrxCAD.DatabaseServices;
#else
using Gssoft.Gscad.ApplicationServices;
using Gssoft.Gscad.DatabaseServices;
#endif

namespace CadMcp.Bridge.Execution;

/// <summary>SDP §7.1.6 壳③ 浩辰版 — 真事务工厂（M1.7-D3）：浩辰 TransactionManager → ICadTransaction</summary>
public sealed class GcadTransactionFactory : ICadTransactionFactory
{
    /// <summary>文档锁对象（M1.7 实测补——Idle 上下文写操作必须 LockDocument，否则 eLockViolation）</summary>
    private DocumentLock? _docLock;

    /// <summary>G1 真机诊断：主线程 ID（壳 Initialize 记录）</summary>
    public static int MainThreadId { get; set; }

    public ICadTransaction Begin()
    {
        CadMcp.Bridge.Transport.LoopLog.Write($"事务 Begin: 取文档 tid={Environment.CurrentManagedThreadId} mainTid={MainThreadId}");
#if !GCAD_2023_LEGACY
        try
        {
            var docProbe = Gssoft.Gscad.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            var coreProbe = Gssoft.Gscad.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument;
            CadMcp.Bridge.Transport.LoopLog.Write($"diag: app.doc={docProbe?.Name ?? "null"} core.doc={coreProbe?.Name ?? "null"}");
        }
        catch (Exception dxe) { CadMcp.Bridge.Transport.LoopLog.Write($"diag EX: {dxe.GetType().Name}: {dxe.Message}"); }
#endif
        var doc = GetActiveDocument()
                  ?? throw new InvalidOperationException("无活动文档");
        CadMcp.Bridge.Transport.LoopLog.Write("事务 Begin: LockDocument");
        _docLock = doc.LockDocument();              // ⑮ LockDocument——写资格（SDP ⑮ 设计落地）
        CadMcp.Bridge.Transport.LoopLog.Write("事务 Begin: StartTransaction");
        var tr = doc.Database.TransactionManager.StartTransaction();
        return new GcadTransaction(tr, _docLock, doc);
    }

#if GCAD_2023_LEGACY
    private static Document? GetActiveDocument() => GrxCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
#else
    // G1 真机实测修正（2026-12-02）：Core.Application.DocumentManager 在 COM marshal 回调上下文返回 null（MdiActiveDocument 取不到）——
    // 换 Application（门B P2 探针同款入口，实测可取文档）。Core 版保留注记备查。
    private static Document? GetActiveDocument() => Gssoft.Gscad.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
#endif
}

/// <summary>浩辰 Transaction 的 ICadTransaction 适配（Run 传真 Transaction 给 CadOp）</summary>
public sealed class GcadTransaction : ICadTransaction
{
    private readonly Transaction _tr;
    private readonly DocumentLock? _docLock;
    private readonly Document _doc;
    public GcadTransaction(Transaction tr, DocumentLock? docLock = null, Document? doc = null)
    {
        _tr = tr;
        _docLock = docLock;
        _doc = doc!;
    }

    public T Run<T>(Func<T> work) => work();      // work 闭包内直接用 DocumentManager...（事务已 Start）

    public void Commit()
    {
        CadMcp.Bridge.Transport.LoopLog.Write("事务 Commit 调用");
        _tr.Commit();
        CadMcp.Bridge.Transport.LoopLog.Write("事务 Commit 完成");
    }
    public void Rollback() => _tr.Abort();         // UNDO 零痕迹 = Abort
    public void Dispose()
    {
        _tr.Dispose();
        _docLock?.Dispose();                       // 释放文档锁
    }
}
