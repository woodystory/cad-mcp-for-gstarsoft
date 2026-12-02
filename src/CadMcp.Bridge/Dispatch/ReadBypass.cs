using CadMcp.Bridge.Execution;

namespace CadMcp.Bridge.Dispatch;

/// <summary>SDP §4.8 / 薄桥⑰ ReadBypass 读路径旁路接口【新建】。
/// 语义一句话：旁路绕的是队，不是锁（§4.8 并发定案——ReadDirect 内部仍过 Invoker 读锁，仅绕过调度队列等待）。
/// 四开关组合矩阵（优先级定案：能力探测 > 配置）：
///   SupportsReadBypass=false（acad 壳）→ 无论配置一律主线程（配置不能在无能力平台上强开）；
///   gcad 壳（⑫ CommandCompletionDriver）→ 配置+判据双 true 才旁路。
/// 一句话：能力是物理事实，配置只是意愿。g1.0 三道闸默认全关（种子默认 false），β 启用=改一行配置。</summary>
public static class ReadBypassGate
{
    /// <summary>三道闸总检查（Dispatcher 锁外 preflight 增步——§4.8.C）：全过返回 true（可走旁路），任一不过 false（主线程）。
    /// 闸①配置开关（ReadBypassEnabled）闸③回退开关（运行异常即时翻回）共用一个配置位——语义：false=关。</summary>
    public static bool ShouldBypass(
        bool capabilitySupportsReadBypass,   // 能力探测（SupportsReadBypass——物理事实）
        bool readBypassEnabled,              // 闸①③ 配置开关（意愿+回退共用位——默认 false）
        bool commandIsReadOnly,              // 判据① 纯只读（IAcadCommand.ReadOnly 同源——B 族 false）
        bool resultIsSnapshotSafe,           // 判据② 快照型（返回纯数据不持引用——C 族 true）
        bool idempotentSafe)                 // 判据③ 幂等安全（重复执行无副作用）
    {
        // 能力探测优先：无能力平台（acad 壳）配置恒无效——防错配触发 NotSupportedException
        if (!capabilitySupportsReadBypass) return false;
        // 三道闸：配置关 → 主线程
        if (!readBypassEnabled) return false;
        // 三判据（硬编码检查——默认拒绝语义）：任一不满足 → 主线程
        if (!commandIsReadOnly || !resultIsSnapshotSafe || !idempotentSafe) return false;
        return true;
    }

    /// <summary>ReadDirect 直读入口（旁路可用时由调度器执行）：Capability false → NotSupportedException（平台差异显式暴露——§4.8.A）。</summary>
    public static T ReadDirect<T>(ISchedulerDriver driver, Func<T> readWork)
    {
        if (!driver.SupportsReadBypass)
            throw new NotSupportedException("当前调度器不支持读旁路（acad 壳/占位调度器）——走主线程队列");
        return driver.ReadDirect(readWork);
    }
}

/// <summary>§4.8.A 调度器驱动接口（旁路能力位——⑫ CommandCompletionDriver 实现 true；acad IdleDriver/占位 false）。
/// 注意：IIdleScheduler（OnIdle/Reattach）保持 acad 侧原样——本接口是 gcad ⑫ 的新面，占位调度器以默认实现兼容。</summary>
public interface ISchedulerDriver
{
    /// <summary>能力探测（物理事实—— acad=false / gcad ⑫=true）</summary>
    bool SupportsReadBypass { get; }

    /// <summary>绕队列直读（仅 SupportsReadBypass=true 可调；内部过 Invoker 读锁——旁路绕队不绕锁）</summary>
    T ReadDirect<T>(Func<T> readWork);
}
