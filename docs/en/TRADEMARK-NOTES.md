# Trademark Compliance Notes (2026-12-06)

> Chinese version (structural baseline): [docs/zh-CN/TRADEMARK-NOTES.md](../zh-CN/TRADEMARK-NOTES.md)

## Conclusion

**No Gstarsoft logo or product icon is used — `icon.png` is an original geometric design (MCP plug + drawing grid) containing no GStarCAD brand elements.**

## GStarCAD trademark and naming

1. **Logo / product icon**: not used, no visual imitation ✓
2. **Textual references**: referential-phrase form (`for` / `compatible with`) — the name is `CAD-MCP for GStarCAD`, with the own product name `CAD-MCP` first and the referential phrase after ✓
3. **Naming rule**: the trademark must not be folded into the product name (`GStarCAD-MCP` is not acceptable) ✓
4. **Trademark footnote (already in the SKILL.md safety-boundary section)**:
   > "GStarCAD / 浩辰 CAD is a trademark of Gstarsoft Co., Ltd. CAD-MCP is not affiliated with, endorsed, or sponsored by Gstarsoft."
5. **DWG references**: DWG may be referenced as a file format ("works with DWG files"); DWG is the AutoCAD-native format and an Autodesk trademark — this package claims no rights to the DWG format

## Development and distribution conduct

### GStarCAD SDK licensing basis (verified via official channels, 2026-12-07)

1. **Development authorization**: the Gstarsoft developer page (gstarcad.com/developer) explicitly states "build a sustainable, open and win-win ecosystem together" — the SDK is freely and publicly downloadable (gstarcad.com/developer, with .NET samples); individual developers are recognized via the official support channel (support_dev@gstarcad.com).
2. **Distribution authorization**: the international developer page (gstarcad.net/developer) explicitly invites third-party applications to be distributed through official channels — "Add your applications to our website and application store" plus "Promote via global network of authorized distributors".
3. **Compliance boundary**: what the GStarCAD EULA forbids redistributing is the **software itself and its documentation**, not self-developed plug-ins; this package ships zero GStarCAD DLLs (SDK references use `Private=false`, compile-time only, not bundled) — at runtime it depends on the user's locally licensed GStarCAD install and bypasses no license.

| Conduct | Basis | Verdict |
|------|------|------|
| Developing a plug-in with the public GStarCAD .NET SDK (GRX SDK) | Free public SDK download + explicit invitation on the official ecosystem page (basis 1) | ✅ |
| Ship artifacts **containing no GStarCAD DLLs** | All three shells reference `Private=false`; the package holds only self-developed shells + generic NuGet dependencies (basis 3) | ✅ |
| Distributing to users holding a licensed GStarCAD | Plug-in runtime depends on the user's locally installed licensed GStarCAD | ✅ |
| Distributing via any MCP host channel | Official app-store / distributor-network invitation comes first; independent distribution is compliant (basis 2) | ✅ |

### Key deltas (vs the acad version)

- One acad-side compliance point is "never redistribute Autodesk API libraries (acmgd/acdbmgd/accoremgd)" — the GStarCAD side is the same: the `gmdb/gmap/Gc*Mgd` SDK assemblies **stay out of the package** and are referenced at compile time only (`Private=false`)
- GStarCAD **lacks** AutoCAD's `SECURELOAD` trusted-location mechanism; plug-in loading goes through the registry `Applications` key (`MANAGED=1`), so the "unsigned DLL silently rejected" class of problem does not exist — the corresponding risk becomes "key written wrong / LOADER pointing at a missing file"

### Remaining cautions

- The plug-in **runtime** depends on the user's locally installed licensed GStarCAD — no "bypassing the GStarCAD license" question arises ✓
- If a **paid / commercial license** model appears later, re-review the GStarCAD developer terms in force at that time (terms update with versions)
