using System.Runtime.InteropServices;
#if GCAD_2023_LEGACY
using GrxCAD.ApplicationServices;
using GrxCAD.DatabaseServices;
using GssoftApp = GrxCAD.ApplicationServices.Application;
#else
using Gssoft.Gscad.ApplicationServices;
using Gssoft.Gscad.DatabaseServices;
using GssoftApp = Gssoft.Gscad.ApplicationServices.Application;   // G1 真机实测修正
#endif

namespace GcadShell;

/// <summary>
/// #1 COM 代理（M3.2 五步①）：主线程创建的 ComVisible 代理——收单线程经 RCW 调用时
/// COM 自动 marshal 到主线程消息泵执行——不依赖 Idle 事件（#16 根治）。
/// 浩辰化（序 2）：Autodesk→Gssoft 直译（闸门 A 报告：命名空间行替换级差异）；Application 取 Core.Application（2024+）或 GrxCAD.ApplicationServices.Application（2023 旧世系）。
/// </summary>
[ComVisible(true)]
public sealed class CadOpProxy
{
    /// <summary>主线程创建时注册的 CadOp 回调（App.Initialize 注入）</summary>
    private readonly Func<string, Dictionary<string, object>, object> _cadOp;
    private readonly CadMcp.Bridge.Execution.DocumentInvoker _invoker;
    private readonly CadMcp.Bridge.Execution.ICadTransactionFactory _txFactory;

    /// <summary>全局引用（收单线程取用）——主线程 Initialize 时赋值</summary>
    public static CadOpProxy? Current { get; private set; }

    public CadOpProxy(Func<string, Dictionary<string, object>, object> cadOp,
        CadMcp.Bridge.Execution.DocumentInvoker invoker,
        CadMcp.Bridge.Execution.ICadTransactionFactory txFactory)
    {
        _cadOp = cadOp;
        _invoker = invoker;
        _txFactory = txFactory;
        Current = this;
    }

    /// <summary>COM 入口——收单线程调用——事务包裹走 Invoker（锁内复验+事务+Reattach 全链）。
    /// G1 真机定案（2026-12-02）：浩辰 DocumentManager 线程敏感（回调 tid≠mainTid，工作线程取文档恒 null），
    /// 事务包裹（Begin→LockDocument）在工作线程必抛——文档族命令的主线程执行 = 序 19 ⑫ 调度器职责域；
    /// G1 验收面 = health 直通（进程级身份，无文档依赖）。</summary>
    public string ExecuteCommand(string cmd, string paramsJson)
    {
        var p = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(paramsJson)
                ?? new Dictionary<string, object>();
        // G1 直通分支：health 无事务包裹（进程级信息——工作线程安全）
        if (cmd == "health")
        {
            var healthData = _cadOp(cmd, p) is System.Collections.Generic.Dictionary<string, object> hd
                ? hd
                : new System.Collections.Generic.Dictionary<string, object> { ["raw"] = _cadOp(cmd, p) };
            return System.Text.Json.JsonSerializer.Serialize(new System.Collections.Generic.Dictionary<string, object>
            {
                ["data"] = healthData,
            });
        }
        // M3.3-G4.1（契约②恢复）：_target 自证捕获——与直通分支同款（锁内事务捕获→回执附字段）
        object? targetStamp = null;
        var result = _invoker.Invoke<object>(
            tx =>
            {
                var ts = _cadOp("_target_stamp", p);
                targetStamp = ts;
                return _cadOp(cmd, p);
            },
            _txFactory);
        // 包装回执：_target + data（与直通分支结构一致——server 侧对账无需区分通道）
        object dataDict = result is System.Collections.Generic.Dictionary<string, object> dd
            ? dd
            : new System.Collections.Generic.Dictionary<string, object> { ["raw"] = result };
        var receipt = new System.Collections.Generic.Dictionary<string, object>();
        if (targetStamp is System.Collections.Generic.Dictionary<string, object> tsd)
            receipt["_target"] = tsd;
        receipt["data"] = dataDict;
        return System.Text.Json.JsonSerializer.Serialize(receipt);
    }

    /// <summary>COM 入口——健康检查（通道可用性探测）</summary>
    public string Ping() => "pong:" + (GssoftApp.DocumentManager.MdiActiveDocument?.Name ?? "no-doc");
}
