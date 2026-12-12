# B4 — Security hardening

Status: B3 source/contract completed; B4 first containment slice implemented, CI pending.

## Work packages (proposed engineering sequence)

| Step | Scope |
| --- | --- |
| B4.1 | Archive path validation, collision handling, no destructive overwrites |
| B4.2 | Resource limits, bounded streaming, corruption checks, cancellation |
| B4.3 | Portable metadata containment, safe destination selection and staging/cleanup |
| B4.4 | Download status, cancellation, verified model/bundle inputs and unsafe acquisition exclusion |
| B4.5 | Dependency advisory and native asset integrity gates, unsafe component exclusion |
| B4.6 | Consolidated security checkpoint and remaining release blockers |

See historical A11 F164–F168, A10 F149–F150, A06 F068–F072, A05 F048, and security/README. Preserve content schemas and legitimate external wallpaper references where safe. Work packages may overlap B9; no installation or desktop launch.

## First archive containment slice

Shared ZipExtract uses existing SharpZipLib API, validates all entry paths and destination attributes before output, refuses unsupported/encrypted/nonregular entries, absolute/ambiguous/Windows reserved paths, duplicate entries and file/directory conflicts. Implicit directories are included in collision detection. Inspect existing ancestor chains for reparse points and file conflicts; check again at creation; FileMode.CreateNew prevents overwriting an existing file even after preflight. Root-level LivelyInfo.json required if requested. Existing directory entries permitted. No writes before path preflight succeeds.

Conservative initial decision: no overwrite even for bundled updates. Historical bundle helper catches errors and stops advancing the bundle version, and partial outputs after stream failure are possible. Staged replacement/cleanup and numeric bundle ordering remain outstanding; do not assume bundle updates remain compatible. Library callers still require staging ownership and safe cleanup work (including configurable destination paths). Path attribute checks are not atomic or resistant to concurrent directory swaps; resource and archive size limits, CRC/length verification, cancellation and malformed archive behavior remain to be addressed next. No general archive security or runtime safety claim.

Sixteen new contract cases (159 expected) exercise ordinary nested extraction, root metadata, ten synthetic invalid names, case-insensitive duplicates, file/directory collisions, existing file preservation, and real synthetic directory link rejection. No live user data or network; no exploit archive committed. All tests create disposable temporary directories. No changes to existing dependency versions or schemas.
