# B9 — Storage and recovery

Status: entry plan only; B8 verified implementation checkpoint 019c882da179eb3fec2101fc40b4d3a8687e2654, [run #161](https://github.com/AEnigmatrices/lively/actions/runs/49476211103), artifact 16849597272, 595 contracts passed. Verify documentation closure HEAD and its CI before implementing. No storage code changed in this entry commit. See [B8 closure](B08-process-reliability.md), [ADR-008](../decisions/ADR-008.md) (proposed), [roadmap](../ROADMAP.md), and historical A11 findings F155–F175.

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
