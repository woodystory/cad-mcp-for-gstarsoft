# Changelog

All notable changes to CAD-MCP for GStarCAD are documented here. Format follows
[Keep a Changelog](https://keepachangelog.com/) and [Semantic Versioning](https://semver.org/).
Chinese version (structural baseline): [docs/zh-CN/CHANGELOG.md](../zh-CN/CHANGELOG.md)

## [1.1.0] - 2026-12-30

### Added

- **Preset skills +3**: `cadx-tag-renumber` (tag renumbering, v0.1.0) +
  `cadx-drawing-audit` (pre-release drawing audit: block reference dual-counting +
  empty layers + custom-rule review) + `cadx-skill-smith` (meta-skill: turns your
  rules into a new skill file via a five-step draft-confirm-write flow) — shipped as
  whole directories (SKILL.md + scripts/) with the installer, ready out of the box and
  visible via `skill_list`. Tutorial series: "CAD × AI Workflow" articles. Put custom
  rules in `~/cad-mcp-skills/` (never overwritten by upgrades; user dir wins on name
  conflicts).

### Changed

- Connector `SKILL.md` trimmed to 200 lines (a <=200-line gate now lives in pack;
  over-limit packing is rejected)

## [1.0.0] - 2026-12-08

First public release.

### Added

- **56 MCP tools** driving desktop GStarCAD over a named-pipe thin bridge:
  health/connection, entity query & creation, two-phase batch editing,
  zoom/view control, layer & block management, device-list extraction, and more
- **Three shell plug-ins covering four GStarCAD versions** — `gcad23` (2023,
  net48), `gcad2425` (2024/2025, one shell serving two versions), `gcad26`
  (2026, net8); registry-based loading with per-version-family isolation
  (independent keys, coexistence without overwriting)
- **Registry self-loading bootstrap** — on first server start the thin bridge
  is installed automatically; manual script kept as a troubleshooting fallback
- **Two-phase batch protocol with delete-style rollback** — precise
  per-handle undo semantics on GStarCAD's transaction model
- **DXF alias normalization** (`NsMapper`) — compile-time alias table smooths
  GStarCAD's DXF-name differences from AutoCAD
- **Structured error codes** (20 codes, see `contract/error-codes.md`) with
  per-tool retry/semantic hints for the LLM
- Family isolation & single-instance guard; `extract_device_list` supports
  rectangular window selection
- Platform-delta documentation (vs AutoCAD): WinForms.Timer scheduling on the
  main-thread message pump, no COM marshaling, mixed read/write drivers

### Fixed

- The server no longer touches another CAD product's settings on machines where
  GStarCAD is absent: the shared AutoCAD-family bootstrap used to append the
  Autodesk `ApplicationPlugins` path to `TRUSTEDPATHS` even though this package
  ships no AutoCAD plug-in. Trust-path handling now runs only when the package
  actually carries an acad bundle, matching the existing guards in the install
  and auto-load steps (regression test added)

### Platform notes

- Works with GStarCAD 2023 / 2024 / 2025 / 2026 (Windows)
- Requires .NET 8 runtime for the server; net48 shells carry their own deps

### Links

- Upstream: https://github.com/woodystory/cad-mcp-for-gstarsoft
- Mirror: https://gitee.com/woodystory/cad-mcp-for-gstarsoft
- Sibling project (AutoCAD edition): https://github.com/woodystory/cad-mcp-for-autocad
