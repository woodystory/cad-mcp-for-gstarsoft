# Installation Guide (MANUAL-INSTALL)

> Four MCP hosts supported: **WorkBuddy / Doubao Work / Qwen Work / Trae**.
> All connect as a **local stdio MCP server** — no review, no marketplace process, about two minutes each.
> Zero code needed: download & unzip → paste one config in the host → start GStarCAD, then drive CAD by conversation.
> **Jump straight to your host's section** — each is a complete flow from unzip to first use, one page per host.
> Applies to GStarCAD **2023 / 2024 / 2025 / 2026** (multiple versions may coexist) · v1.0.0 · 中文版：[docs/zh-CN/MANUAL-INSTALL.md](../zh-CN/MANUAL-INSTALL.md)
> **Requirements**: the **.NET 8 runtime** (the server depends on it; `Runtime 8.0+` — the Desktop Runtime or an SDK also satisfies it). Check with `dotnet --list-runtimes`; free download at dotnet.microsoft.com.
> Without it the server process never starts, which looks like "the connector won't connect and GStarCAD shows nothing" — see [§5.1](#51-the-one-authoritative-log).

## Quick navigation

| Your host | Section |
|---|---|
| WorkBuddy | [§1](#1-workbuddy) |
| Doubao Work | [§2](#2-doubao-work) |
| Qwen Work | [§3](#3-qwen-work) |
| Trae | [§4](#4-trae) |

## 0. Download & unzip (all hosts, 1 minute)

### Download

| Source | URL | When to use |
|---|---|---|
| **GitHub Releases** (primary) | https://github.com/woodystory/cad-mcp-for-gstarsoft/releases/tag/v1.0.0 | Prefer when reachable |
| **GitHub direct link** (zip) | https://github.com/woodystory/cad-mcp-for-gstarsoft/releases/download/v1.0.0/cad-mcp-for-gstarsoft-win-x64.zip | Skip the release page |
| **GitHub + acceleration prefix** | https://gh-proxy.com/https://github.com/woodystory/cad-mcp-for-gstarsoft/releases/download/v1.0.0/cad-mcp-for-gstarsoft-win-x64.zip | When direct connection stalls |
| **Gitee mirror** | https://gitee.com/woodystory/cad-mcp-for-gstarsoft/releases/download/v1.0.0/cad-mcp-for-gstarsoft-win-x64.zip | Fastest for mainland China direct connections |

The zip name is fixed as `cad-mcp-for-gstarsoft-win-x64.zip`; when a new version ships, replace `v1.0.0` in the URLs. The checksum file is directly fetchable too: append `.sha256` to any `.zip` URL above.

Each release ships a `.sha256` sidecar for integrity checking:

```powershell
Get-FileHash .\cad-mcp-for-gstarsoft-win-x64.zip -Algorithm SHA256
# compare with the .sha256 file content
```

### Unzip

Extract to a **space-free path** (e.g. `E:\cad-mcp-for-gstarsoft-win-x64\`). Expected contents:

![Unzipped package](../figures/install/workbuddy-01-install-安装包解压.png)

```
server\                 CadMcp.Server.exe + deps (.NET 8)
shells\gcad23\          2023 shell + net48 deps (11 files)
shells\gcad2425\        2024/2025 shell + net48 deps (one shell serves both versions)
shells\gcad26\          2026 shell (net8, no extra deps)
install-gstarsoft.ps1   uninstall-gstarsoft.ps1   ← manual fallback scripts (optional, see §6)
SKILL.md  README.md  README.zh-CN.md  MANUAL-INSTALL*.md
connector-meta.json  mcp.json  manifest.json  server.json
TRADEMARK-NOTES.md  LICENSE  icon.png  skills\
```

**Remember the server path** (this is what you will paste into the host config): `<unzip dir>\server\CadMcp.Server.exe`

> GStarCAD 2024 and 2025 share one shell (`gcad2425`) — no selection needed; the bridge install writes both `R24` and `R25` registry legs automatically.
>
> **Read only if connection issues arise**: Windows tags internet-downloaded zips with Mark-of-the-Web, which in some environments blocks DLL loading. Unblock with `Get-ChildItem . -Recurse -File | Unblock-File`. See §5 troubleshooting.

## 1. WorkBuddy

> Full flow: unzip (§0, done) → configure connector → start host (auto bridge install) → start GStarCAD → start using.

### 1.1 Configure the connector

**Step 1**: **Settings → Connectors → custom MCP / the "MCP service" panel**:

![WorkBuddy locate the connector config page](../figures/install/workbuddy-02-install-找到连接器配置页面.png)

**Step 2**: in the panel, paste this JSON, then **Save** → **back to the MCP list** → click **Trust** (the five red steps in the screenshot below):

```json
{
  "mcpServers": {
    "cad-mcp-for-gstarsoft": {
      "command": "E:\\cad-mcp-for-gstarsoft-win-x64\\server\\CadMcp.Server.exe",
      "args": ["--transport", "stdio"],
      "env": {
        "CADMCP_FAMILY": "gstarsoft"
      }
    }
  }
}
```

> **Edit one thing before pasting**: replace `E:\\cad-mcp-for-gstarsoft-win-x64` with your own unzip dir (§0). Backslashes must stay doubled inside JSON.
> `cad-mcp-for-gstarsoft` is only a display name — it becomes the tool prefix (`mcp__cad-mcp-for-gstarsoft__*`).

![WorkBuddy connector configuration](../figures/install/workbuddy-03-install-连接器配置.png)

> **WorkBuddy note**: it does not read `~/.workbuddy/mcp.json` (transparent proxy) — you must add the connector through its MCP service panel in the UI.
>
> Register **one** connector per server. Seeing several prefixes in the tool list (`mcp__cad-mcp-for-gstarsoft__`, `mcp__gstar__`, `mcp__gstarlianjieqi__`, …) means duplicate registration and duplicated tools — keep one.

### 1.2 Connect to GStarCAD

Once configured, **start the host** (the host spawns the server; on first start the bridge installs itself — detects GStarCAD version → deploys shell + deps → writes the registry auto-load key, no manual step), then ask in the conversation:

> 检查浩辰 CAD 连接状态 (Check GStarCAD connection status)

**The first ask triggers auto-initialization.** GStarCAD is probably not running yet, so the AI returns `TARGET_NOT_FOUND` — **this is the normal flow, not a failure**:

![WorkBuddy session auto-initialization](../figures/install/workbuddy-04-install-开始会话自动初始化.png)

1. **Start GStarCAD**, open or create a drawing (`Ctrl+N`) — the shell loads via the registry key (no trust prompt) and writes its boot log and discovery file
2. Open a **new** host session (tool lists are injected at session start), ask again → connected:

```json
{ "ok": true, "pid": 12345, "acad_version": "2026", "host": "gstarsoft",
  "active_document": "Drawing1.dwg", "process_start_utc": "..." }
```

### 1.3 Start using

Draw shapes and extract all entity info by natural language — the demo below draws five geometric shapes and extracts every entity:

![WorkBuddy demo: five shapes drawn, all entities extracted](../figures/install/workbuddy-05-demo-开始使用1.png)

Then draw one line to close the loop (`gcad_create_line`, `p1`/`p2` as `{"x":…,"y":…}` objects — not four loose numbers):

![WorkBuddy tool list demo](../figures/install/workbuddy-06-demo-开始使用2.png)

## 2. Doubao Work

> Full flow: unzip (§0, done) → create a custom connector → start host (auto bridge install) → start GStarCAD → start using.
> This host uses a field-by-field form.

### 2.1 Configure the connector

**Step 1**: entry **Connectors → Add MCP → Custom**:

![Doubao Work unzip](../figures/install/doubaowork-01-install-安装包解压.png)

![Doubao Work connector entry (1)](../figures/install/doubaowork-02-install-打开连接器配置界面1.png)

![Doubao Work connector entry (2)](../figures/install/doubaowork-03-install-打开连接器配置界面2.png)

**Step 2**: fill the connector form (this host has no JSON box — field by field):

| Field | Value |
|---|---|
| Server name | `CAD-MCP for GStarCAD` (any label) |
| Transport type | `STDIO` |
| Command | `E:\cad-mcp-for-gstarsoft-win-x64\server\CadMcp.Server.exe` (replace with your unzip dir, §0) |
| Arguments | leave empty (the server defaults to stdio) |
| Environment variables | `CADMCP_FAMILY` = `gstarsoft` |

![Doubao Work connector configuration](../figures/install/doubaowork-04-install-连接器配置.png)

### 2.2 Connect to GStarCAD

**Start the host** (auto bridge install), then ask "检查浩辰 CAD 连接状态" in the conversation. The first `TARGET_NOT_FOUND` is the normal flow:

![Doubao Work session auto-initialization](../figures/install/doubaowork-05-install-开始会话自动初始化.png)

1. **Start GStarCAD**, open or create a drawing
2. Open a **new** host session, ask again → connected

### 2.3 Start using

Draw shapes and extract entity info by natural language:

![Doubao Work demo](../figures/install/doubaowork-06-demo-开始使用.png)

## 3. Qwen Work

> Full flow: unzip (§0, done) → configure connector → start host (auto bridge install) → start GStarCAD → start using.

### 3.1 Configure the connector

**Step 1**: entry **Connector management → custom MCP**:

![Qwen Work unzip](../figures/install/qwenwork-01-install-安装包解压.png)

![Qwen Work connector entry](../figures/install/qwenwork-02-install-打开连接器配置界面.png)

**Step 2**: **add → paste JSON** (`通过 JSON 导入`), paste this, then **Import**:

```json
{
  "mcpServers": {
    "cad-mcp-for-gstarsoft": {
      "command": "E:\\cad-mcp-for-gstarsoft-win-x64\\server\\CadMcp.Server.exe",
      "args": ["--transport", "stdio"],
      "env": {
        "CADMCP_FAMILY": "gstarsoft"
      }
    }
  }
}
```

> Replace `E:\\cad-mcp-for-gstarsoft-win-x64` with your own unzip dir (§0); keep the doubled backslashes.

![Qwen Work connector configuration](../figures/install/qwenwork-03-install-连接器配置.png)

### 3.2 Connect to GStarCAD

**Start the host** (auto bridge install), then ask "检查浩辰 CAD 连接状态" in the conversation. The first `TARGET_NOT_FOUND` is the normal flow:

![Qwen Work session auto-initialization](../figures/install/qwenwork-04-install-开始会话自动初始化.png)

1. **Start GStarCAD**, open or create a drawing
2. Open a **new** host session, ask again → connected

### 3.3 Start using

Draw shapes and extract properties by natural language:

![Qwen Work demo (1)](../figures/install/qwenwork-05-demo-开始使用.png)

![Qwen Work demo (2)](../figures/install/qwenwork-06-demo-开始使用2.png)

## 4. Trae

> Full flow: unzip (§0, done) → MCP manual config → start host (auto bridge install) → start GStarCAD → start using.

### 4.1 Configure the connector

**Step 1**: entry **Settings → MCP → Add**:

![Trae unzip](../figures/install/Trae-01-install-安装包解压.png)

![Trae connector entry](../figures/install/Trae-02-install-打开连接器配置界面.png)

**Step 2**: **Add → Manual config** (`手动配置`), paste this JSON, then **Confirm**:

```json
{
  "mcpServers": {
    "cad-mcp-for-gstarsoft": {
      "command": "E:\\cad-mcp-for-gstarsoft-win-x64\\server\\CadMcp.Server.exe",
      "args": ["--transport", "stdio"],
      "env": {
        "CADMCP_FAMILY": "gstarsoft"
      }
    }
  }
}
```

> Replace `E:\\cad-mcp-for-gstarsoft-win-x64` with your own unzip dir (§0); keep the doubled backslashes.

![Trae connector configuration](../figures/install/Trae-03-install-连接器配置.png)

### 4.2 Connect to GStarCAD

**Start the host** (auto bridge install), then ask "检查浩辰 CAD 连接状态" in the conversation. The first `TARGET_NOT_FOUND` is the normal flow:

![Trae session auto-initialization](../figures/install/Trae-04-install-开始会话自动初始化.png)

1. **Start GStarCAD**, open or create a drawing
2. Open a **new** host session, ask again → connected

### 4.3 Start using

Draw shapes, read drawings, query the tool list:

![Trae demo](../figures/install/Trae-05-demo-开始使用.png)

![Trae tool list demo](../figures/install/Trae-06-demo-工具清单演示.png)

## 5. Troubleshooting

### 5.1 The one authoritative log

```powershell
$all = Get-Content "$env:LOCALAPPDATA\cad-mcp-diag\boot-gcad.log"
foreach ($p in ($all | Select-String 'pid=(\d+)' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Unique)) {
  "===== pid=$p ====="; $all | Where-Object { $_ -match "pid=$p " } | Select-Object -Last 8
}
```

**The last marker tells you where it stopped.**

| Last marker | Meaning | Fix |
|---|---|---|
| **`boot-gcad.log` absent, and `CadMcp.Server.exe` never shows up in Task Manager** | **The server never started — this is not a bridge problem** | **Check the .NET 8 runtime first**: `dotnet --list-runtimes`; if `Microsoft.NETCore.App 8.x` is missing, install it and retry (see Requirements above). If the log is still absent afterwards, verify the host's `command` path |
| No lines for the pid | GStarCAD never loaded the DLL | Check `Test-Path (Get-ItemProperty <key>).LOADER`; try manual `NETLOAD` |
| `① module loaded` then nothing | Module loaded, extension point not discovered | Shell/version mismatch (2023 must use `gcad23`) |
| `② Initialize entered` then nothing | Crashed before the dependency probe | Inspect `⓪ u` / `⓪ b` lines |
| `② c DEPS BROKEN` | Probe refused to install the bridge; **CAD stays alive** | See 5.2 |
| Stops at `③ s stepN` | Crashed inside step N of the six-step pipeline | Report the log segment |
| `⑤ Initialize OK` | **Bridge is serving in-process (normal)** | `gcad_health` should now return `ok=true` |
| `⑥ / ⑥b / ⑥c` | Clean shutdown | Normal, not a crash |

### 5.2 Dependency probe failure (`② c DEPS BROKEN`)

Cause: the dependency set under `deploy\<shell>\` got polluted by a foreign version (historically a net8 `System.Text.Json.dll` at 676,648 bytes overwrote the net48 one at 644,888, making GStarCAD 2024/2025 crash on startup).

```powershell
# 1. Close all GStarCAD instances and all MCP hosts
Get-Process gcad,CadMcp.Server -ErrorAction SilentlyContinue | Stop-Process -Force

# 2. Delete the whole deploy tree (server rebuilds it, per-shell isolated)
Remove-Item "$env:LOCALAPPDATA\cad-mcp-gstarsoft\deploy" -Recurse -Force

# 3. Restart the host (rebuilds deploy + rewrites registry LOADER), then start GStarCAD
```

Layout self-check — `System.Text.Json.dll` should only appear under net48 shells, at 644,888 bytes:

```powershell
Get-ChildItem "$env:LOCALAPPDATA\cad-mcp-gstarsoft\deploy" -Recurse -Filter System.Text.Json.dll |
  Select-Object FullName, Length
```

### 5.3 Bridge and pipe are up, yet `gcad_health` says `TARGET_NOT_FOUND`

Since v1.0.0 the server scans `%LOCALAPPDATA%\cad-mcp-*\discovery` and discriminates by the `host` field, so no manual `env` is needed. Confirm the discovery file exists and contains `"host": "gstarsoft"` with a `pid` matching the running `gcad.exe`:

```powershell
Get-ChildItem "$env:LOCALAPPDATA\cad-mcp-gstarsoft\discovery" -Filter *.json |
  ForEach-Object { "--- $($_.Name) ---"; Get-Content $_.FullName -Raw }
```

### 5.4 The model probes processes/COM instead of calling `gcad_health`

v1.0.0 ships `SKILL.md` + `connector-meta.json` (first `examples_zh` entry is exactly "检查浩辰 CAD 连接状态") and `gcad_health`'s description starts with that phrase. If the model still wanders, check that the host actually loaded the bundled `skills\` / `connector-meta.json`, and that only one connector is registered.

### 5.5 Bridge install did not happen (server first start Skipped / Deferred)

Self-check: `%TEMP%\gcad-bootstrap-status.txt`. The three non-success states and fixes:

| Status | Meaning | Fix |
|---|---|---|
| `Skipped: no GStarCAD detected` | No R23/R24/R25/R26 leg under the registry root | Confirm GStarCAD is installed and starts; then **restart the host** (the server re-runs the install) |
| `Skipped: shell sources missing` | `shells\` in the package is incomplete or the unzip was partial | Verify the zip with `.sha256`, re-extract, restart the host |
| `Deferred: … locked by running GStarCAD` | Key written, but the shell DLL was locked by a running GStarCAD and not updated | Close GStarCAD → restart the host (deploy completes on the next server start), then start GStarCAD |

### 5.6 DLL loading blocked / install keeps `Deferred` (Mark-of-the-Web)

Windows tags internet-downloaded zips with Mark-of-the-Web, which in some environments blocks shell DLL loading (symptoms: the bridge install keeps reporting `Deferred`, or the boot log stops before `① module loaded`).

```powershell
# Any output = the file is tagged
Get-Item .\shells\gcad26\gcad26.dll -Stream * -ErrorAction SilentlyContinue |
  Where-Object Stream -eq 'Zone.Identifier'

# Unblock the whole tree if tagged
Get-ChildItem . -Recurse -File | Unblock-File
```

Two more Windows-layer notes: always run PowerShell scripts with `-ExecutionPolicy Bypass` (Restricted by default); if SmartScreen prompts on the first `CadMcp.Server.exe` run, click "Run anyway".

> In any of these cases the manual installer script is a valid fallback — it fails loudly on missing files and prints each deploy/key step, see §6.

## 6. Appendix: manual installer script (troubleshooting fallback, optional)

> The default path (bridge auto-installs on the server's first start) **does not need this script**. Use cases:
>
> - Explicit diagnosis of `Skipped` / `Deferred` from §5.5 (the script fails loudly on missing files, never silently)
> - Explicit per-version control when multiple versions coexist (one `-Shell` per run)
> - When you want step-by-step "source locate → deploy → key write" output

```powershell
cd E:\cad-mcp-for-gstarsoft-win-x64
powershell -ExecutionPolicy Bypass -File .\installer\install-gstarsoft.ps1 -Shell gcad26 -SourceDir .
```

- Pick `-Shell` per version: `gcad23` / `gcad2425` / `gcad26`; one run per coexisting version
- Deploy targets and key writes are **identical** to the auto-install (same deploy dir, same registry key) — idempotent; re-running after an auto-install merely rewrites the same content
- The script only prints host wiring parameters; it does **not** configure the host for you (the §1.1 connector registration still happens in the host UI)

**Uninstall**:

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\uninstall-gstarsoft.ps1 -Shell all
# add -KeepDeploy to keep the deployed files
```

Remove the host connector manually in each host's UI.

## 7. Feedback

GitHub Issue or email `woody0123@126.com`.
