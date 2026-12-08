# Test fixtures

This directory is for **local test drawings only** (`.dwg` / `.dxf` files used
by `EnvelopeRoundTripTests` and related round-trip tests).

**Drawings are NOT distributed with this repository.** Do not commit drawings
here — the remote repo and release packages must stay free of drawing data.

## To run the full suite on your machine

1. Place your own test drawings in this directory (any `.dwg`/`.dxf` your
   GStarCAD can open; the tests only exercise generic entity round-trips —
   line / circle / polyline / text / block references)
2. Run `dotnet test tests/CadMcp.Tests/CadMcp.Tests.csproj`
3. `EnvelopeRoundTripTests` **skips automatically** when no fixture is
   present, so a clean clone stays green without any drawing

Naming convention: `drawing-<purpose>.dwg` (e.g. `drawing-roundtrip.dwg`).
