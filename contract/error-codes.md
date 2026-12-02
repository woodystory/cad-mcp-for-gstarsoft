# cad-mcp 错误码表（error-codes.md）

> SDP §4.6-B 派生 · M1.1-1 落地 · 20 项三段式（机器码/人话/LLM 处置建议）· 错误即文档

| # | 机器码 | 人话解释 | LLM 处置建议 |
|---|--------|---------|-------------|
| 1 | unauthorized | 鉴权 token 不符 | 读发现文件取正确 token 重试 |
| 2 | UNKNOWN_COMMAND | 命令未注册 | tools/list 核对命令名 |
| 3 | INVALID_PARAMS | 参数非法 | 按 recovery 字段修正参数重试 |
| 4 | TARGET_LOST | 目标 CAD 进程已退出或 PID 被复用 | 重新甄别目标（list→switch→verify） |
| 5 | TARGET_CHANGED | 目标实例 generation 变化 | 重新绑定后重发 |
| 6 | AMBIGUOUS_TARGET | 多个 CAD 实例匹配 | 按 id: 精确寻址 |
| 7 | TARGET_UNCONFIRMED | 目标未确认 | 先发 health 确认 |
| 8 | DOCUMENT_CHANGED | 活动图与预期不符 | 按恢复指引切换图纸后重发 |
| 9 | DOCUMENT_UNCONFIRMED | 写前活动图未验证 | 先验证再写 |
| 10 | PAIRING_REQUIRED | 协议戳不匹配 | 网关与插件成对升级 |
| 11 | TARGET_VERIFICATION_FAILED | 探测回执核验失败 | 重连或重新甄别 |
| 12 | CONNECT_TIMEOUT | 无法连接目标 | CAD 未启动？先启动 CAD |
| 13 | READ_TIMEOUT | 读超时（queued 排队未启动→可安全取消重发；已启动→不可取消查状态） | 按 queued 标志分流：排队→重发；已启动→查状态 |
| 14 | WRITE_TIMEOUT | 投递结果未知 | 查主机状态再决定重试 |
| 15 | POLICY_READONLY | 只读模式拒绝写操作 | 提示用户放开只读模式 |
| 16 | POLICY_LISP_DENIED | run_lisp 被安全策略硬拒 | 不重试（安全红线） |
| 17 | POLICY_SENDCODE_DISABLED | send_code 未使能 | 不重试（安全红线） |
| 18 | PREFLIGHT_FAILED | 批量预检拦截（附逐项原因） | 拆批或修正后重试 |
| 19 | BATCH_PARTIAL | 用户授权后的部分完成 | 按逐项 result 处理失败项 |
| 20 | SERVER_BUSY | 并发已满 | 稍后重试（重试安全） |
