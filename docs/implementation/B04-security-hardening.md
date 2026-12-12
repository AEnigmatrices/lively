# B4 — Security hardening

Status: B3 source/contract completed; B4.1/B4.2 verified, B4.3 staged import verified, shared metadata consumer follow-up pending CI.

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

## B4.1 CI evidence

[Run 48990609732](https://github.com/AEnigmatrices/lively/actions/runs/48990609732), commit d711740d65e3300e024953bfa803fc3d075d25fc, job 150684028217, artifact 16623866834, 1,717,494 bytes, SHA-256 `561ab46d38dafb9e4eab9e04d6d67fd1515f43a1ad382647470728802c1946c4` independently verified, run.txt commit matched. All 159 TRX outcomes Passed, including all sixteen new archive cases; 19 B3 consolidated checks true. No app/installer launch.

## B4.2 — Bounded archive extraction

- Immutable default per-archive ceilings: 2 GiB compressed input, 2 GiB per expanded file, 4 GiB aggregate expanded bytes, 10,000 entries, 16 MiB central directory, 4,096 encoded name bytes, 1,024 decoded path characters, at most 32 separators, 50,000 distinct explicit/implicit paths. Callers may lower limits, not raise them. No ratio heuristic; absolute size budgets are enforced before and during writing. Stored/deflated only, no encrypted entries.
- Before opening the pinned SharpZipLib 1.4.2 ZipFile, read a bounded tail, check the selected end record and single-disk classic central directory boundaries, inspect each central header and variable-length fields. Check count against library after opening. The pinned reader allocates its entry array from the end record; the initial policy excludes ZIP64 end/locator records, embedded/self-extracting and split archives, and unusual central directory layouts. ZIP64 local entry extras are not categorically blocked. This is a conservative compatibility restriction, not a complete ZIP format implementation. Source consulted: https://github.com/icsharpcode/SharpZipLib/blob/v1.4.2/src/ICSharpCode.SharpZipLib/Zip/ZipFile.cs and ZipFormat.cs in the same directory.
- Check declared entry size and aggregate before writes, then enforce actual bytes against declared and policy limits on each buffered read/write. CRC32 and actual length required to match metadata. CRC detects corruption, not authenticity. Cancellation before preflight and between reads/writes, no forced interruption of synchronous I/O or library parsing. Existing signature delegates to default policy; new overload accepts cancellation/lower ceilings. FileTypes package probe shares structural guard and requires root file metadata, but is not full extraction validation.
- Eleven added cases (170 expected) use small ordinary synthetic archives, lower budgets, exact bounds, excessive nesting, pre-cancellation, corrupt stored data, truncation, metadata probe, invalid limit configuration. No real decompression bomb or large data fixture. Remaining: partial outputs possible on stream failure/cancellation; no safe rollback or staging ownership yet, aggregate concurrent operations/disk free space and actual in-flight cancellation tests remain open, caller cancellation wiring deferred to B4.3/B4.4. Resource caps do not establish a wall-clock guarantee or exhaustive malformed ZIP safety. No release or installation.

## B4.2 initial compilation failure and correction

[Run 48991505255](https://github.com/AEnigmatrices/lively/actions/runs/48991505255), commit fb5d24c34394f2a0f0158b2aebc2df270a230e70, job 150686898653: identity inventory and SDK setup passed; production compilation failed with CS0122 in ArchiveDirectoryBudget.cs (90,25), 'ZipFile.Dispose(bool)' is inaccessible due to its protection level. Compatibility contract execution skipped. SharpZipLib 1.4.2 exposes parameterless disposal through IDisposable explicitly; correction calls ((IDisposable)archive).Dispose() before rejecting the mismatched entry count. All parsing, extraction, integrity and cancellation checks remain unchanged, with 170 expected cases. Last verified checkpoint remains 159/159; replacement CI pending.

## B4.2 replacement CI evidence

[Run 49012546039](https://github.com/AEnigmatrices/lively/actions/runs/49012546039), commit 8fffabd6bd3014ff340c0db4abdbfee96b9cd678, job 150755027165, artifact 16633367051, 1,711,597 bytes, SHA-256 `bd061566cbb55491b1126def31851cf89ebeb69db810d9d9c8beac44940c64a1` independently matched. run.txt matched; 170/170 individual TRX Passed, all eleven new budget cases passed, 19/19 B3 checks true. B4.2 source/contract checkpoint complete.

## B4.3 — Staged ZIP import and metadata (first slice)

- Local ZIP import now calls WallpaperArchiveInstaller instead of extracting directly into scanned library directories. Production configured root must match the isolated default library path; custom root ZIP installs reject until relocation and containment policy are verified. Helper accepts a trusted caller-provided root for synthetic tests. Same-library stage SaveData/archive-staging is outside both scanned wallpaper paths. Allocate a fresh GUID leaf exclusively via Windows CreateDirectoryW; no recursive deletion of a guessed or pre-existing destination. Validate ZIP with root metadata required, then validate portable metadata (1 MiB maximum, JSON, defined wallpaper type, no IsAbsolutePath; main local file and specified preview/thumbnail must be contained regular existing files; online types HTTP(S) only without URI credentials). Do not change schema or automatically activate ZIP wallpapers. This is path validation, not trust of executable or browser content.
- Commit by Directory.Move to new wallpapers GUID directory, no merge or overwrite. On precommit failure, delete only the allocated stage using non-reparse traversal; cleanup failures propagate alongside original exception. No cleanup after commit if UI registration fails; report failure, retain committed package for later scan. No claim of resistance to concurrent filesystem swaps or durable transaction across crashes. Orphan stage recovery and file-in-use behavior remain open. Remove unreachable private Gallery archive helper. Bulk ZIP import passes cancellation to semaphore and extraction, breaks on cancellation; ordinary single import uses None. Existing media and explicit link import unchanged.
- 13 new synthetic cases (183 expected): successful commit, invalid main references, absolute flag, optional asset refs, accepted HTTPS and rejected nonweb scheme, cancellation, existing library preservation, custom-root rejection. No app launch, real user data or actual networking. Remaining: existing library scan and Core playback metadata paths, installed bundle content and update policy, legacy migration/deletion, explicit native/web trust, staged model installation/download, crash recovery and concurrency. Provisional restriction on custom ZIP destinations and missing optional asset files may affect older packages; compatibility review later. No installable outputs.

## B4.3 staged import CI evidence

[Run 49013844215](https://github.com/AEnigmatrices/lively/actions/runs/49013844215), commit 2c1f2cf43abd80ed41b90332ff1c48538a8cfd59, job 150759199765, artifact 16633413894, 1,698,693 bytes, SHA-256 `9ab24da80ca591b2ec652417f808e123f48360d2c71868c9f836dab94f419eef` independently matched; run.txt matched, 183/183 individual TRX Passed and 19/19 B3 checks true.

## B4.3 — Shared metadata consumer follow-up

- Centralize portable metadata validation in WallpaperMetadataPolicy shared by staged import and WallpaperLibraryFactory. Bound metadata read to 1 MiB and JSON depth 32; no type-name deserialization, reject additional content, check metadata file and ancestors before read. Validate defined types, HTTP(S) online references without credentials, local main file and optional assets with canonical containment and regular-file attributes. Historical missing optional assets retain fallback in library reader; new package imports require specified assets. Preserve explicit local linked wallpaper behavior and legacy thumbnail leaf conversion, require canonical local external files and checked property files. No change to serialized fields or existing tests.
- Guard known UI library add/scan, Core RPC set/edit/preview/close, restore and screensaver directory consumers to direct children of default fork library wallpapers or SaveData/wptmp. Reject absolute-path metadata in installed wallpapers folder; explicit linked entries in wptmp are still trusted local references, not authenticated provenance. Generic factory remains usable for synthetic compatibility fixtures. Root validation is attribute-based, not race-free. Ten added tests (193 expected), including malformed references, optional missing fallback, invalid URL, metadata size, actual symbolic links, arbitrary entry root rejection. No actual wallpaper launch.
- Remaining: configured root setup, relocation, create/delete paths, legacy destructive migration, automatic unverified bundles and cache cleanup; do not treat these guards as complete storage isolation. Other consumers and media fallback paths need review. Native executable and browser content trust, in-flight modification, hard links and full runtime acceptance remain open. Custom library path playback currently restricted intentionally. No installable output.
