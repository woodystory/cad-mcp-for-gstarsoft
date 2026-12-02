// 序 2 占位（⑨a 前置纪律）：浩辰 Idle 语义 = 命令间隙单次触发（闸门 B P1 实证），
// 不能照抄 acad AcadIdleScheduler 的"持续空闲消费队列"写法——语义错配。
// 本文件仅声明浩辰 Idle 事件可达性（编译断言），实际调度 = ⑫ CommandCompletionDriver（序 19）。
#if GCAD_2023_LEGACY
using GssoftApp = GrxCAD.ApplicationServices.Application;
#else
using GssoftApp = Gssoft.Gscad.ApplicationServices.Application;   // G1 真机实测修正
#endif

namespace GcadShell;

/// <summary>浩辰 Idle 事件探针（占位）——编译断言 Idle 事件可达；运行期挂接挂序 19a</summary>
internal static class GcadIdleProbe
{
    /// <summary>编译期证明 Application.Idle 事件可挂接（闸门 B P1 已实证；运行期挂接 = 序 19a，本探针仅保类型引用面）</summary>
    public static void AssertIdleHookable()
    {
        EventHandler e = (_, _) => { };
        GssoftApp.Idle += e;      // 编译断言：Idle 事件存在可挂接（+=/-= 语法约束——事件不能直读判空）
        GssoftApp.Idle -= e;
    }
}
