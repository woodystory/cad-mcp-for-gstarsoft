# Testing (TESTING)

> CAD-MCP for GStarCAD ships with **375 xUnit automated tests** covering the
> full pipeline: envelope contracts, the four dispatch gates, batch
> orchestration with delete-style rollback, host-discriminator filtering, and
> end-to-end flows (against a simulated thin bridge).
> Chinese version (structural baseline): [docs/zh-CN/TESTING.md](../zh-CN/TESTING.md)

## Running the tests

**No GStarCAD install is needed** — the suite simulates the thin bridge, so
the full suite runs on any machine with the .NET SDK:

```bash
dotnet test tests/CadMcp.Tests/CadMcp.Tests.csproj
```

## Prerequisites

- .NET SDK 8.0+ (test project targets net8.0)
- Building the three shells additionally requires the GStarCAD SDK
  (2023/2024/2026), configured via the `GCAD_SDK_2023/2024/2026` environment
  variables or a gitignored `Directory.Build.props.user`. The SDK is **not
  required** to build/run the test suite.

## Test projects

| Project | Content |
|---|---|
| `tests/CadMcp.Tests/` | Full suite: contract/envelope validation, dispatch gates, batch rollback, transport, bootstrap, discovery safety, platform probes |

## Fixtures

Drawing fixtures (`.dwg`/`.dxf` test drawings) are **not distributed** with
the repository — see `tests/fixtures/README.md`. Tests that need real
drawings skip automatically when the fixture is absent
(`EnvelopeRoundTripTests`), so the suite stays green on a clean clone.

## Known gaps (not covered by the automated suite)

- **Real-machine behaviors**: command completion timing on real GStarCAD
  message-pump dispatch, actual UNDO stack semantics, registry-load
  trust/screenshot flows — these are covered by the manual machine-verify
  checklists, not xUnit
- **VM matrix installation runs**: per-host install throughput is recorded in
  the release notes, not asserted in CI
- **Memory profiling under long batch sessions**: spot-checked manually

## Conventions

- Every bug fix lands with a regression test in the same commit
- Wire-protocol changes must keep both sides green (server + simulated
  bridge) before merge — see `docs/SHARED-PROVENANCE.md` for the
  cross-repo contract discipline
