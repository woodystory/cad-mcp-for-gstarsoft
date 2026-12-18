# CAD-MCP for GStarCAD (浩辰CAD)

[![Listed on mcpservers.org](https://mcpservers.org/badge.svg)](https://mcpservers.org/servers/woodystory/cad-mcp-for-gstarsoft)


**[📖 中文文档 / Chinese README](README.zh-CN.md)** ｜ **English（当前 / current）** ｜ [安装指南 / Install Guide](docs/en/MANUAL-INSTALL.md)

## Demo

**Chat-to-draw** — one sentence, cartoon characters drawn in GStarCAD:

![Chat-to-draw demo](docs/figures/demo/draw-cartoons.gif)

**Chat-to-count** — extract 94 devices from a real fire-protection drawing into
a list, with the results highlighted on the drawing:

![Device extraction demo](docs/figures/demo/extract-devices.gif)

Drive desktop GStarCAD from any MCP host (WorkBuddy, Claude, Codex, VS Code, and
other MCP clients) — check connection status, query drawings, create and modify
entities, run batch edits with per-handle rollback, and extract device lists
from layouts.

> **Official sources**: this GitHub repository is the upstream. The
> [Gitee repository](https://gitee.com/woodystory/cad-mcp-for-gstarsoft) is the official
> mirror (code and release assets synced). Any same-named repository or installer
> found elsewhere is not published by the maintainer.

**Status**: v1.0.0 — Read path (C-family, 20 tools) and write path (B-family
batch editing with per-handle rollback, 36 tools) are both complete and verified:
380 automated tests, real-machine acceptance on GStarCAD 2023/2024/2025/2026,
6000-op batch in 16.71 s with zero failures, 95-device list extraction verified
on a real production drawing.

## Architecture

Three stages, one direction of dependency (the server layer is platform-shared;
only the shell is GStarCAD-specific):

```text
┌──────────────────────────┐
│ MCP host (LLM)           │  WorkBuddy / Claude / any MCP client
└────────────┬─────────────┘
             │ MCP protocol (stdio)
┌────────────▼─────────────┐
│ CadMcp.Server            │  56-tool catalog + validation gates
│  (this repo, net8.0)     │
└────────────┬─────────────┘
             │ Named Pipes, JSON envelope per command
┌────────────▼─────────────┐
│ gcad23/gcad2425/gcad26   │  thin plug-in shells (single-file merge:
│  (loaded by GStarCAD)    │  Bridge/Shared compiled in)
└────────────┬─────────────┘
             │ GStarCAD .NET API (grx SDK, main-thread only)
┌────────────▼─────────────┐
│ GStarCAD 2023–2026       │  user's licensed installation
└──────────────────────────┘
```

> **Why a WinForms.Timer, not an Idle handler?** GStarCAD has no continuous
> Idle consumption point comparable to AutoCAD's — the shell polls on the main
> thread with a 300 ms WinForms.Timer (real-machine profiling shows zero queued
> completion events; the timer is an accelerator, not the transport).
> AI agents: do not propose script-injection channels (`run_lisp` / `send_code`
> are hard-denied by policy) or cross-thread API calls; see AGENTS.md.

Platform notes (GStarCAD vs AutoCAD specifics):

- **Main-thread scheduling**: WinForms.Timer 300 ms polling inside the shell — GStarCAD lacks an Idle consumption point
- **Deletion-based rollback**: batch undo erases precisely by handle (GStarCAD UNDO semantics verified entity-level zero-residue)
- **Family isolation**: discovery lives in its own directory — the GStarCAD connector and an AutoCAD connector can coexist on one machine
- **Per-shell isolated deploy**: net48 and net8 same-named assemblies (System.Text.Json et al.) never share a directory

## Supported GStarCAD versions

| GStarCAD | Shell | Runtime | Registry legs |
|---|---|---|---|
| 2023 | `gcad23.dll` | .NET Framework 4.8 | `R23\zh-CN\Applications` |
| 2024 / 2025 | `gcad2425.dll` (one shell, two years) | .NET Framework 4.8 | `R24` + `R25\zh-CN\Applications` |
| 2026 | `gcad26.dll` | .NET 8 | `R26\zh-CN\Applications` |

Multiple versions may be installed side by side (independent keys, no overwriting).

## Installation

> **Just want to use it? No code needed.**
> Follow **[docs/en/MANUAL-INSTALL.md](docs/en/MANUAL-INSTALL.md)** — per-host guides with
> screenshots for WorkBuddy, Doubao Work, Qwen Work, and Trae, ~2 min each.

**Requirements**: the **.NET 8 runtime** (`Runtime 8.0+`; the Desktop Runtime or an SDK also satisfies it) and a **space-free** unzip path. Check with `dotnet --list-runtimes`. Without the runtime the server never starts — see [manual §5.1](docs/en/MANUAL-INSTALL.md#51-the-one-authoritative-log).

Details for contributors below. In short:

1. Download the release zip (checksum sidecar provided) and unzip to a space-free path
2. Add a custom MCP connector in your host pointing at the bundled `server\CadMcp.Server.exe`
3. Start the host — on first server start the bridge installs itself: detects the
   GStarCAD version, deploys the shell + dependencies (per-shell isolated), and
   writes the registry auto-load key (GStarCAD has no SECURELOAD equivalent;
   `MANAGED=1` is the trust credential, no prompt)

> The manual installer `installer\install-gstarsoft.ps1` is a troubleshooting
> fallback only (loud failure on missing files, explicit per-shell control) —
> its actions are identical to the auto-install (idempotent).

**Uninstall**: `powershell -ExecutionPolicy Bypass -File installer\uninstall-gstarsoft.ps1 -Shell all` (removes keys + deploy cleanup; host connector entries must be removed manually).

## Building from source

```bash
dotnet build shells/gcad26/gcad26.csproj -c Release   # 2026 shell (net8.0-windows)
dotnet build shells/gcad23/gcad23.csproj -c Release   # 2023 shell (net48)
dotnet test tests/CadMcp.Tests/CadMcp.Tests.csproj     # 380 tests, no GStarCAD needed

# the GStarCAD SDK path is centralized in Directory.Build.props
# packaging (payload assertions — any missing shell or stray files under shells/ aborts):
powershell -ExecutionPolicy Bypass -File scripts\pack-gstarsoft.ps1
```

See [docs/en/ARCHITECTURE.md](docs/en/ARCHITECTURE.md) (中文版: [docs/zh-CN/ARCHITECTURE.md](docs/zh-CN/ARCHITECTURE.md)) for the module map.

## Repository layout

| Path | Content |
|---|---|
| `shells/` | Plug-in shells, one per version family (gcad23 / gcad2425 / gcad26) |
| `shells/gcad-shared/` | Shell-shared layer (App / CadOps / CadOpProxy / TransactionFactory) |
| `src/CadMcp.Bridge/` | Thin-bridge pipeline (platform adaptation: NsMapper) |
| `src/CadMcp.Server/` | MCP server (tool catalog / validation gates / transport) |
| `tests/` | xUnit suite (380 tests) |
| `skills/cad-mcp-for-gstarsoft/` | Skill notes (when the LLM should use it, how to call it) |
| `contract/` | Wire-protocol schema (JSON envelope) |
| `installer/` | Registry installer + uninstaller (troubleshooting fallback) |
| `scripts/` | Packaging script with payload assertions |
| `docs/` | Architecture, installation guide, testing, changelog, trademark notes |

Release artifacts (zip + sha256) live on the
[Releases](https://github.com/woodystory/cad-mcp-for-gstarsoft/releases) page, not in the repository tree.

## Trademark notice

GStarCAD / 浩辰CAD is a trademark of Gstarsoft Co., Ltd. (厦门浩辰软件股份有限公司).
This project is an independent third-party MCP bridge, not affiliated with,
endorsed, or sponsored by Gstarsoft. See [docs/en/TRADEMARK-NOTES.md](docs/en/TRADEMARK-NOTES.md).

## License

Apache-2.0 — see [LICENSE](LICENSE).

## Feedback

GitHub Issues, or email `woody0123@126.com`.

## Related articles

Chinese write-ups with install walkthroughs and real-machine screenshots:

- Zhihu: <https://zhuanlan.zhihu.com/p/2113662887357174523>
- CSDN: <https://blog.csdn.net/weixin_44122235/article/details/172054948>
