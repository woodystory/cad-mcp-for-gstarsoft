# THIRD PARTY NOTICES

This project (CAD-MCP for GStarCAD) includes and depends on the following third-party software:

## 1. .NET Runtime / SDK

- **Component**: Microsoft .NET Runtime and SDK (net8.0, net10.0)
- **Publisher**: Microsoft Corporation
- **License**: MIT License (https://github.com/dotnet/runtime/blob/main/LICENSE.TXT)
- **Usage**: Runtime and build toolchain for all managed components.

## 2. GstarCAD .NET SDK (gcad23: gmdb.dll + gmap.dll / gcad2425 & gcad26: GcDbMgd.dll + GcMgd.dll + GcCoreMgd.dll)

- **Component**: GstarCAD .NET Application Programming Interface (grx SDK)
- **Publisher**: Gstarsoft Co., Ltd. (浩辰软件)
- **License**: Proprietary — distributed under the GstarCAD Developer terms.
  This project does NOT redistribute any Gstarsoft binaries. Users must have a
  licensed copy of GStarCAD installed; the plug-in references the SDK assemblies
  at compile time only (`Private=false`).
- **Usage**: CAD object database access, transaction management, UI integration.

## 3. Model Context Protocol (MCP) Specification

- **Component**: MCP protocol definitions (schema, transport conventions) and
  the ModelContextProtocol C# SDK (v2.4.0)
- **Publisher**: Anthropic PBC and contributors (open standard)
- **License**: MIT (specification and reference implementations)
- **Usage**: Wire protocol compatibility for the stdio transport.

## 4. xUnit Testing Framework (dev-dependency)

- **Component**: xunit, xunit.runner.visualstudio
- **License**: Apache-2.0
- **Usage**: Automated test execution. Build/test-time only; not distributed in
  the runtime bundle.

## Notes

- No third-party code is copied or embedded. All integrations are via public
  APIs, protocols, or standard package references.
- Gstarsoft components are load-time dependencies only; end users must possess
  valid GStarCAD licenses per the Gstarsoft EULA.
- This file is generated for Apache-2.0 §4(d) compliance. Corrections and
  additions are welcome via pull request.
