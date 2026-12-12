# B3.3 — Process and utility identity

Status: first slice implemented, Windows CI pending. Previous B3.2 checkpoint d5064ee, run 48978448056, 95/95 verified.

## Screensaver standalone launcher

- Linked Models/ForkIdentity.cs into the legacy screensaver project (no project/package dependency). Output assembly name AEnigmatrices.Lively.Screensaver; RootNamespace unchanged.
- Uses fork Core mutex, new GUID's exact x64 Inno registry key (one closing brace), expected fork Core filename. Removes Store activation and x86 registry fallback; historical COM source is retained uncompiled. Reads registry only.
- Conservative launch policy: only the standard fork root under LocalAppData/Programs (HKCU) or Program Files (HKLM), absolute local drive path, existing directory chain without reparse points, exact expected executable filename and no executable reparse point. Invalid HKCU registration does not fall through to machine registration. Launch without shell or PATH lookup; malformed preview arguments rejected.
- Custom install locations deliberately unsupported at this checkpoint; reconcile with B3.4 installer policy before release. File identity/signature and TOCTOU resistance are not established by path checks. No elevation or install security claim.
- Current Core still uses its historical executable name and installer still has historical AppId. Launcher intentionally fails closed rather than run either historical application. Never run an intermediate build.
- Seven new tests (102 expected) cover identifier contract, expected/missing executable, wrong roots, and invalid registrations. Synthetic placeholder files only; no real registry modifications or launches. Reparse/Windows path acceptance and actual screensaver behavior remain to be tested.

## Next

Watchdog currently retains numeric PIDs and globally kills UI by name; correct ownership and remove global scan, check UI cleanup and align executable names/launchers before closing B3.3. Verify all changes with Windows CI. Installer and upstream services remain release blockers.
