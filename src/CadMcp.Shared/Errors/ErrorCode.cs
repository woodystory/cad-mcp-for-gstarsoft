namespace CadMcp.Shared.Errors;

/// <summary>SDP §4.6-B — 错误码 20 项（2026-11-19 审查整改 B3 补绑定域 4 码；§7.3.0 登记表权威值）</summary>
public enum ErrorCode
{
    // ── 鉴权/命令域（薄桥⑥⑦）──
    Unauthorized,                    // token 比对失败
    UnknownCommand,                  // 未注册命令
    InvalidParams,                   // schema 校验拒

    // ── 目标绑定域（server 传输）──
    TargetLost,                      // 进程死/PID 复用
    TargetChanged,                   // generation 变
    AmbiguousTarget,                 // 多实例候选
    TargetUnconfirmed,               // 未确认目标
    DocumentChanged,                 // 换绑对账失败（B3 补）
    DocumentUnconfirmed,             // 写前活动图未验证（B3 补）
    PairingRequired,                 // 协议戳不匹配（B3 补）
    TargetVerificationFailed,        // 探测回执核验失败（B3 补）

    // ── 超时/连接域 ──
    ConnectTimeout,                  // 连接失败
    ReadTimeout,                     // 已启动不可取消
    WriteTimeout,                    // 投递未知

    // ── 策略闸域 ──
    PolicyReadonly,                  // 只读模式拒写
    PolicyLispDenied,                // run_lisp 硬拒
    PolicySendcodeDisabled,          // send_code 未使能

    // ── 批量域 ──
    PreflightFailed,                 // 六禁拦截（附逐项原因）
    BatchPartial,                    // 用户授权后部分完成（BATCH_PARTIAL 复活语义——SDP §6.2 暂停态）
    ServerBusy,                      // 并发已满（满即拒，2026-11-19 新增）
}
