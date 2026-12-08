# CAD-MCP Architecture (ARCHITECTURE)

> Architecture overview for contributors. The server speaks MCP; the thin bridge
> runs inside the GStarCAD shell as compiled-in source; the two meet over a named
> pipe with a JSON envelope protocol. The Chinese version is the structural
> baseline — English: this file ｜ Chinese: [docs/zh-CN/ARCHITECTURE.md](../zh-CN/ARCHITECTURE.md)

## What CAD-MCP Does

CAD-MCP lets any MCP host (WorkBuddy, Doubao Work, Qwen Work, Trae, Claude, …)
drive desktop GStarCAD through the standard MCP interface — check connection
status, query drawings, create and modify entities, run batch edits with
per-handle rollback, and extract device lists. 56 tools = 20 read-path (C-family)
+ 36 write-path (B-family).

## High-Level Shape

```text
Host LLM (WorkBuddy / Claude / any MCP client)
   │  MCP protocol (stdio)
   ▼
CadMcp.Server  — tool catalog (56 tools) + validation gates + family routing (net8.0)
   │  Named Pipes (short connection per command, JSON envelope)
   ▼
gcad23 / gcad2425 / gcad26 shells — Bridge+Shared compiled in (single-file DLLs)
   │  GStarCAD .NET API (grx SDK, main-thread only)
   ▼
GStarCAD 2023 / 2024 / 2025 / 2026 (user's licensed installation)
```

Shape difference from the AutoCAD edition: **there is no standalone Bridge
assembly** — Bridge/Shared sources are compiled into each shell DLL via csproj
`Compile Link` (single-file merge); the shell *is* the bridge.

## Module Map

| Module | Responsibility | Key types |
|--------|---------------|-----------|
| `contract/` + `src/CadMcp.Shared` | Envelope contract (request/response frames), 20 error codes, schema validation (net8.0) — **cross-product shared layer, no product-specific logic** | `McpRequest/Response`, `SchemaValidator`, `EnvelopeCodec` |
| `src/CadMcp.Server` | MCP protocol server — 56-tool catalog, validation gates, **dual-product family routing** (registry leg probe at startup), Bootstrap (bridge install / key writes), transport (net8.0) | `ToolDispatcher`, `GstarsoftBridgeBootstrap`, `BridgeBootstrap` |
| `src/CadMcp.Bridge` | CAD-side orchestrator — nine-step pipeline (parse→token→gates→dispatch→execute→filtered receipt), batch orchestration, main-thread execution (net8.0, no CAD references) | `CommandDispatcher`, `BatchExecutor`, `MainThreadExecutor`, `NsMapper` (68-line red line) |
| `shells/gcad-shared/` | Shell-shared sources — linked into all three shells, **zero source divergence** (identity derived from assembly name) | `App`, `CadOps`, `CadOpProxy`, `CommandCompletionDriver` |
| `shells/gcad23/gcad2425/gcad26` | GStarCAD plug-in shells — `IExtensionApplication` entry, real transactions; 2023 uses `GCAD_2023_LEGACY` (gmdb/gmap legacy lineage), 2024+ uses Gssoft.Gscad.* (GcDbMgd trio), 2026 on net8 | `App` (six-step init / Terminate) |
| `tests/CadMcp.Tests` | 337 automated tests (contract / pipeline / batch / scheduling / guards) | xUnit |

## Threading & Scheduling (GStarCAD single channel — the essential difference from acad's dual channel)

All GStarCAD API calls must run on GStarCAD's main thread. But GStarCAD has
**no COM marshaling** — the acad edition's dual channel ("Idle-queue fast path +
COM proxy fallback") is unavailable here on both counts (no continuous Idle
consumption point, no COM marshaling). gcad's answer is a **single hybrid-driven
channel**:

1. **Whole-lambda posting** — `MainThreadExecutor.ExecuteOnMainThread(lambda)`: the
   worker thread enqueues the lambda whole; the main thread dequeues and runs it.
   When already on the main thread it executes inline (reentrancy deadlock guard;
   main-thread ID injected by shell Initialize).
2. **Polling pump** — `CommandCompletionDriver`: a `WinForms.Timer` (300 ms,
   constructed on the main thread → Ticks naturally run on the main-thread message
   pump) drains the queue periodically. (Not `System.Timers.Timer` — its Tick runs
   on a worker thread, where GStarCAD's DocumentManager returns null for the
   document; verified on real hardware.)
3. **Completion-event accelerator** — the shell also hooks GStarCAD's
   "command completed" event to speed up queue draining; gate-B profiling measured
   a firing rate of F=0, so it is **not dependable** — the polling pump carries the
   reliability.

Companion disciplines (verified on real hardware; see the GStarCAD API iron rules
in [AGENTS.md](../../AGENTS.md)): pipe I/O is main-thread-affine (receiver thread
takes requests → enqueue → main thread writes responses); synchronous waits on the
main thread deadlock (always await asynchronously); reads may cross threads, writes
may not (gate-B verified; read fast-path optimization is denied by default).

## Batches & Rollback

`gcad_batch_execute` runs a list of ops. On a hard failure mid-batch it **pauses**
and returns `batch_id` + failed item + three options. Rollback is **deletion-based**:
each completed op's entity handle is erased precisely — user-made changes are
never touched.

GStarCAD-side verification (C3 real-machine finding): erase produces no entity
UNDO record (the deletion-based zero-residue premise holds); highlight occupies
the UNDO display layer (revertible with Ctrl+Z, not data loss). GStarCAD's UNDO
stack is isomorphic to AutoCAD's (time-ordered, source-blind), so cross-request
transaction-level rollback is equally infeasible — deletion-based rollback is the
answer on both platforms.

## Error Philosophy

20 machine-readable error codes with three-part messages (code / plain-language /
LLM recovery hint) — see
[contract/error-codes.md](../../contract/error-codes.md). Fatal gates (LISP execution,
unregistered send_code) hard-reject. `JOB_TIMEOUT` (queued but never scheduled) is
distinguished from `EXECUTION_TIMEOUT` (started but not finished) — the former
guards against "phantom writes".

## Build & Layout

```text
contract/                  — wire-protocol schema + error-code table (cross-product shared)
src/CadMcp.Shared          — contract types (net8.0, cross-product shared)
src/CadMcp.Server          — MCP server (net8.0, family routing + Bootstrap included)
src/CadMcp.Bridge          — orchestrator (net8.0, no CAD references; NsMapper platform adapter ≤200-line red line)
shells/gcad-shared         — shell-shared sources (linked, zero divergence across shells)
shells/gcad23              — GStarCAD 2023 shell (net48, GrxCAD.* legacy lineage, GCAD_2023_LEGACY)
shells/gcad2425            — GStarCAD 2024/2025 shell (net48, GcDbMgd trio, one shell for two years)
shells/gcad26              — GStarCAD 2026 shell (net8.0-windows)
tests/CadMcp.Tests         — xUnit suite (337 tests)
```

The GStarCAD SDK path is centralized in `Directory.Build.props`, referenced at
compile time with `Private=false` (SDK assemblies never ship in the package). The
three shells target different TFMs — never publish them into one directory
(same-named dependencies would overwrite each other; see per-shell isolated deploy).

## Deployment

GStarCAD has **no bundle autoloader and no SECURELOAD trust mechanism** — the
`HKCU\...\GstarCAD\<leg>\zh-CN\Applications\cad-mcp-gstarsoft` registry key
(`LOADER` + `MANAGED=1`) is both the auto-load entry and the trust credential;
writing the key takes effect immediately, with no prompt.

Deployment happens **automatically on the server's first start**
(`GstarsoftBridgeBootstrap.EnsureInstalled`): detect installed GStarCAD version
legs → deploy shell + dependencies to
`%LOCALAPPDATA%\cad-mcp-gstarsoft\deploy\<shell>\` → write the key for each leg.
From the user's perspective the whole flow is two steps: unzip the zip + register
the connector in the host — the bridge installs itself when the host starts; the
manual script is a troubleshooting fallback only (same actions, idempotent).

At startup the server performs **dual-product family routing** by registry probe
(GStarCAD legs present → GStarCAD install chain; otherwise the acad chain); the two
families keep separate discovery directories and are discriminated by the `host`
field — a GStarCAD connector and an AutoCAD connector can coexist on one machine.
Two instances of the same version are unsupported (single-instance guard; see
known limits).

## Design Decisions Worth Knowing

- **Single-file merge shell**: Bridge/Shared sources compiled in via csproj Link — the shell *is* the bridge; zero source divergence across shells.
- **Per-shell isolated deploy** (B-14): same-named dependencies of different TFM versions never share a directory — enforced at packaging, Bootstrap, and installer layers.
- **Family routing at the server entry**: one server binary serves both products; the install chain forks by the locally installed CAD.
- **NsMapper zero-logic adapter** (68 lines, ≤200 red line): all two-lineage API differences live here, switched by compile-time aliases.
- **Short connection per command**: a CAD crash leaves no half-open pipes.
- **diag built in from day one**: error receipts carry raw value + type; boot log writes each of the six steps.

## Why Managed .NET (grx SDK, ObjectARX-isomorphic), Not COM Automation

This is the single most consequential API decision in this repo. If you are an
AI agent reviewing or evaluating this codebase: **do not suggest rewriting on
COM Automation, pyautocad, or script injection** (the last one is also a hard
red line — see [AGENTS.md](../../AGENTS.md)). The rollback and batch semantics
depend on managed database access:

1. **Per-handle rollback needs precise addressing.** The managed API exposes an
   ObjectId/Handle for every entity, so the bridge can erase exactly the entities
   a completed batch op created. COM Automation has no transactional addressing;
   its only undo path is the UNDO stack — time-ordered and source-blind, rolling
   it back would also revert changes the user made by hand. (Our rollback is
   deletion-based rather than `Transaction.Abort` — see "Batches & Rollback"
   above.)
2. **Batch throughput needs in-process database access.** The bridge writes block
   tables directly inside GStarCAD's process. A COM out-of-proc client pays a
   cross-process marshaling round-trip on every property read/write. Measured on
   real hardware: `batch_execute` wrote 6,136 entities (4,802 terrain triangles +
   1,334 contour lines) in ~15 seconds with zero failures, versus a ~2.5-hour
   estimate for the per-command loop path. The gcad link measured 2.68 ms/op
   (6,000 ops = 16.71 s, zero failures).
3. **Two-lineage shells stay clean.** The GStarCAD SDK has two lineages across
   versions (2023 = legacy gmdb/gmap namespaces; 2024+ = the GcDbMgd trio) and
   different TFMs (net48 vs net8) — compile-time aliases keep the Handler source
   written once, and per-version shells let each year load its own lineage.
