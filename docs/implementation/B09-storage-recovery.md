# B9 — Storage and recovery

Status: B9.1a characterization candidate pending CI; B8 verified implementation checkpoint 019c882da179eb3fec2101fc40b4d3a8687e2654, [run #161](https://github.com/AEnigmatrices/lively/actions/runs/49476211103), artifact 16849597272, 595 contracts passed. Documentation closure verified as docs-only and intentionally excluded by push path filters; #161 implementation evidence revalidated. No storage code changed in this entry commit. See [B8 closure](B08-process-reliability.md), [ADR-008](../decisions/ADR-008.md) (proposed), [roadmap](../ROADMAP.md), and historical A11 findings F155–F175.

## Entry observations (source at 019c882)

- `src/Lively/Lively.Common/Helpers/Storage/JsonStorage.cs`: generic LoadData uses Newtonsoft.Json, rejects null deserialization; StoreData opens the destination directly with StreamWriter and indented JSON including nulls. Failed serialization or interrupted write can damage existing content. No atomic commit or backup in this helper.
- `src/Lively/Lively/Services/UserSettingsService.cs`: loads settings, application rules and wallpaper layouts through LoadOrInitialize; catches load failures and executes default action that saves defaults. Revalidate caller behavior, mutation and concurrency before changing; distinguish missing file from corrupt file and inaccessible file.
- No assumption that all persistence uses this helper. Inventory all call sites and other direct JSON writes, wallpaper library/customization and import/relocation code; examine existing fixtures and B4 archive controls first.

## Proposed sequence

| Slice | Work | Exit evidence |
| --- | --- | --- |
| B9.1 | Characterization and persistence inventory | Production helper behavior, legacy input, encoding, fields/enums/nulls/casing, current callers, failure cases; no migration yet |
| B9.2 | Atomic JSON writer | Same-directory unique temp, serialize before publish, flush, replace/move on same volume; retain previous valid data on serialization/commit failure; cleanup temp safely; concurrent writer policy and deterministic injected failures |
| B9.3 | Backup and non-destructive recovery | Missing vs corrupt vs unavailable distinguished; preserve damaged original, validate backup before restore, no silent default overwrite; settings/rules/layout recovery contracts |
| B9.4 | Mutation ownership and caller migration | Audit snapshots and locks, serialize appropriate saves, avoid deadlocks and partial model publication; preserve paths and external references |
| B9.5 | Content staging and relocation | Revalidate B4 extraction constraints; stage metadata and assets, validate containment, rollback on failure; non-destructive import and layout path rebasing; no deletion of upstream/external data |
| B9.6 | Serializer evaluation | Compare Newtonsoft and built-in System.Text.Json using actual models/fixtures/converters; isolated low-risk pilot/source generation only if compatibility demonstrated. Preserve Newtonsoft where required. Conditional compression evaluation only if no security/format regression |
| B9.7 | Consolidated closure | Full CI, artifact hashes, all previous gates and new failure/compatibility tests; limitations and B10 entry |

Sequence may change based on source evidence; atomic persistence is independent of serializer selection. Keep JSON/directories, no database or schema rewrite. Preserve existing on-disk identifiers, numeric enum values, casing, null/default semantics and legacy formats. Do not change public IPC/JavaScript contracts. Keep original files safe, including in simulated corrupt/permission/read-only/path/commit failures; use synthetic temp directories only, never real owner data. Atomic replacement is not a guarantee against all power-loss or filesystem faults; record Windows filesystem evidence and remaining recovery limitations. No blanket deletion of abandoned temp files or arbitrary symlink/reparse traversal. Preserve all B3/B4 security restrictions and 595 baseline contracts, 18 locks, production fingerprint; deliberate package changes require separate review. Release denied.

First implementation: B9.1 characterization and actual caller inventory; no new dependency or serializer migration until verified.

### B9.1a — initial caller and boundary review

| Reviewed path | Observation / next action |
| --- | --- |
| Common/Helpers/Storage/JsonStorage.cs | Direct destination StreamWriter; generic serializer defaults, indented, include nulls; read via File.OpenText with BOM detection. B9.2 changes publication mechanics independently of JSON semantics. |
| Core Services/UserSettingsService.cs | Settings, rules and layouts share helper; missing and failed reads converge on default action that saves. Constructor version-update writes follow loading. B9.3 must protect original across subsequent saves, not just the initial fallback. |
| Core RPC/UserSettingsServer.cs | Separate rules/settings write locks protect Save calls only; rules list clear/add and settings assignments precede lock. B9.4 audit in-memory ownership and other writers. Library root already constrained by StartupStoragePolicy. |
| Common/Helpers/Storage/JsonUtil.cs | Separate JObject direct File.WriteAllText and JToken/JObject reads; not automatically fixed by generic writer changes. Inventory actual property writers before migration. |
| Common/Factories/WallpaperLibraryFactory.cs | Metadata read delegates to WallpaperMetadataPolicy and validates portable/type/source paths. Preserve B4 protections; review installation/metadata writes separately. |
| Core Factories/LivelyPropertyFactory.cs | Copies customization properties to a separate path; preserve source and customization separation. |
| Common/Helpers/LivelyPropertyUtil.cs | Custom converter for control model dictionary; localization deserialization separate. Do not replace serializer without characterization. |
| Gallery.Client/JsonTokenStore.cs | Stub: disabled Gallery cannot read/write/clear credentials. Do not reactivate. |
| Grpc.Client/UserSettingsClient.cs | Settings load/save wrappers invoke existing RPC; not a direct storage writer. |
 
This is a selected, revision-pinned source review, not an exhaustive call-site inventory. Connector code search returned no matches for known JsonStorage symbol, so no claim of complete search. Next B9.1b: inventory remaining direct writes, content staging/relocation, layout saves, customization, import and path boundaries by inspecting actual callers; then start atomic writer. No failure test asserts that destroying an existing valid file is acceptable behavior. Unknown fields currently ignored on load; whether to retain them across future writes is a separate compatibility decision.

B9.1a candidate at entry HEAD 21ea56c89dd81949c829c84bd6afa059462d8530: documentation-only B8.7 commit changed eight Markdown files only, and .github/workflows/ci.yml push path filters intentionally exclude those files; no run expected. Revalidated #161 artifact locally: archive SHA-256 20c9a7ca894ed2f6a6ee0b3d8c576f7d0e0b5bbbfa9ffa1a6666fdc0c5a4bcf3, all 595 individual Passed, ten evidence hashes, 18 lock hashes/lengths/bytes identical to #160, five positive lock/restore flags, all 19 isolation/15 acquisition/11 B4/4 central/7 native checks, zero observed advisories, 832 distribution denied. No redundant manual workflow dispatch necessary; this test commit triggers ordinary CI. Eight new characterization contracts exercise production JsonStorage and JsonUtil via existing Common project reference: UTF-8 without BOM, public fields/nulls, UTF-16 BOM, casing/defaults/unknown field input, inert type metadata, legacy LivelyScreen layout/path roundtrip, missing parent, exclusive-read sharing violation and nested token persistence. Expected 603 total. Existing settings/metadata/B4 tests retained; no production changes, package/lock/schema/workflow changes. CI pending.
