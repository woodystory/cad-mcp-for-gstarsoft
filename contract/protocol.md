# cad-mcp 协议文本（protocol.md）

> SDP §4.6-A 派生 · M1.1-1 落地 · schema v3 兼容 · 2026-11-19

## 1. 传输与帧

- 传输：NamedPipe（默认，具名管道 `cad-mcp-autocad`；接收线程名 `cad-mcp-autocad-accept`）/ Tcp 127.0.0.1 备选
- 帧：NDJSON——一行一个 JSON 信封，UTF-8 无 BOM，`\n` 结尾
- 限流：请求 16MB / 响应 32MB / 连接 8 并发 / 输入超时 30s / 写超时 30s

## 2. 就绪语义

薄桥就绪时刻 = 后台收单线程启动（六步启动序第⑤步末）。发现文件落盘即"营业"：
- `%LOCALAPPDATA%\cad-mcp-autocad\cad-mcp-<pid>.json`（per-pid 实例文件）
- `%LOCALAPPDATA%\cad-mcp-<family>\cad-mcp-<year>.json`（year alias 最新指针，family=acad25/26/27）

server 通过发现文件甄别目标（Resolve 四步→双因子存活→Commit 绑定）。

## 3. 信封

- 请求：`{id, cmd, params, auth_token, target?}`
- 响应：`{id, ok, result | error, _target}`
- `result` 与 `error` 互斥；`_target` 自证回执（实际目标图指纹）恒带

## 4. 失败处置矩阵

### 4.0 错误四类划分（LLM 先判类、再取动作）

LLM 收到错误码后，先判断它属于哪一类——**类决定重试策略基调，再查具体处置动作**：

| 类 | 重试策略基调 | 成员码 |
|----|------------|--------|
| **自愈类** | LLM 自主修正后重试（无需用户介入） | unauthorized / UNKNOWN_COMMAND / INVALID_PARAMS / CONNECT_TIMEOUT / SERVER_BUSY / PREFLIGHT_FAILED |
| **重绑定类** | 先执行恢复链（list→switch→verify），再重发 | TARGET_LOST / TARGET_CHANGED / DOCUMENT_CHANGED / DOCUMENT_UNCONFIRMED / TARGET_UNCONFIRMED / PAIRING_REQUIRED / TARGET_VERIFICATION_FAILED |
| **红线类** | **永不重试**（安全红线）——如实转告用户 | POLICY_LISP_DENIED / POLICY_SENDCODE_DISABLED |
| **用户决策类** | 转告用户，等用户决定 | POLICY_READONLY / BATCH_PARTIAL / paused 三选项（见 §5） |

### 4.1 逐码处置表

| 错误码 | 语义 | LLM 处置 |
|--------|------|---------|
| unauthorized | token 不符 | 读发现文件取正确 token 重试 | [自愈类]
| UNKNOWN_COMMAND | 命令未注册 | tools/list 核对 | [自愈类]
| INVALID_PARAMS | 参数非法 | 按 error.recovery 修正参数重试 | [自愈类]
| TARGET_LOST | 目标进程死/PID 复用 | 重新甄别（list→switch→verify）后重发 | [重绑定类]
| TARGET_CHANGED | generation 变/活动图变 | 重新绑定后重发 | [重绑定类]
| AMBIGUOUS_TARGET | 多实例候选 | 按 id: 寻址精确指定 |
| TARGET_UNCONFIRMED | 未确认目标 | 先 health 确认 | [重绑定类]
| DOCUMENT_CHANGED | 换绑对账失败 | 按恢复指引 switch 后重发 | [重绑定类]
| DOCUMENT_UNCONFIRMED | 写前活动图未验证 | 先验证再写 | [重绑定类]
| PAIRING_REQUIRED | 协议戳不匹配 | 网关与插件成对升级 | [重绑定类]
| TARGET_VERIFICATION_FAILED | 探测回执核验失败 | 重连或重甄别 | [重绑定类]
| CONNECT_TIMEOUT | 连接失败 | CAD 未启动？先启动 CAD | [自愈类]
| READ_TIMEOUT | 读超时（queued 排队未启动→可安全取消重发；已启动→不可取消查状态） | 按 queued 标志分流：排队→重发；已启动→查状态 |
| WRITE_TIMEOUT | 投递未知 | 查主机状态再重试 |
| POLICY_READONLY | 只读模式拒写 | 提示用户放开只读 | [用户决策类]
| POLICY_LISP_DENIED | run_lisp 硬拒 | 不重试（安全红线） | [红线类]
| POLICY_SENDCODE_DISABLED | send_code 未使能 | 不重试（安全红线） | [红线类]
| PREFLIGHT_FAILED | 六禁拦截（附逐项原因） | 拆批/修正后重试 | [自愈类]
| BATCH_PARTIAL | 用户授权后部分完成 | 按逐项 result 处理失败项 | [用户决策类]
| SERVER_BUSY | 并发已满 | 稍后重试（重试安全） | [自愈类]

## 5. 批量暂停态（2026-11-19 二次定案）

硬失败 → **事务暂停**：释放文档锁、断开连接，事务上下文保留在薄桥内存。
薄桥返回 paused 回执，含：batch_id（恢复凭据）、失败项详情、已执行数、
三选项说明与中间操作代价告知（手动改动保留，回退只撤 AI 事务内操作）。

**LLM 收到 paused 回执后的动作**：向用户如实转述失败原因与三选项
（①回退 ②停止保留 ③跳过继续），等待用户选择；
用户选择后调用 acad_resume_batch 工具（参数 batch_id + decision），
薄桥重锁文档、恢复上下文、执行决策。

载荷细节见 SDP §6.3（paused 回执结构与 resume_batch 校验链）。
