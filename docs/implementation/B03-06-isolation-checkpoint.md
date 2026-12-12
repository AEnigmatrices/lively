# B3.6 — Consolidated isolation checkpoint

Status: B3.1–B3.6 source/contract checkpoints complete; consolidated CI verified. No installer/desktop or release acceptance claimed.

## Verified predecessor

Run 48988775017, job 150678254947, commit 8f06d82ad04e71028022d7f4075fbdece16f42d6; artifact 16622563639, 1,721,789 bytes, SHA-256 `8051a4a25926566f3de131e651e2cd0b86e6a473e47ce6df623980532041dae2`. 143/143 TRX Passed, 0 failed/skipped; 10/10 executable identities, 20/20 static installer checks, four explicit Store guard rejections. All 81 original baseline case names from verified B3.1 artifact retained, 62 added. All 17 projects; 149 package identities and 172 package-version pairs (8 fewer than baseline).

## Residual inventory review

Latest inventory: 799 tracked source/assets/resources/schema files; 667 searchable nonempty text files, 265 matched files, 1,745 distinct path/line matches, 1,946 records. Historical B3.1: 786 tracked, 654 searchable, 261 matched files, 1,871 distinct lines, 2,123 records. Match counts are not security metrics or defects. Old specific mutex/GUID/package identity tokens only in explicitly blocked x86 installer and historical Store manifest; original naming, translations and attribution retained. Generic Process.GetProcessesByName matches AppLifeCycleUtil and TranslucentTBService (presence detection, not termination), plus historical blocked x86 taskkill. Upstream service tokens remain in compatibility interfaces, inert implementations, dormant viewmodels, schema, resources, user-initiated documentation and model lookup. Settings retain compatibility fields and demo URL; no automatic updater/Gallery initiation. User-initiated model acquisition and browser content remain B4/B10 security work. The legacy migration path and user-configurable WallpaperDir still need containment and non-destructive migration work at B4/B9; no automatic migration from upstream is authorized. Do not claim absence of all upstream references, all networking, or safety of arbitrary configured paths.

## Persistent gate

Test-B3Isolation.ps1 runs after existing CI tests; 19 targeted checks require 6 exact historical Git schema blobs (verified against baseline bbffe033a85e5b4b6f65e127bd01efef72ffa703 via GitHub tree), policy flags, old identity allowlist, no old Gallery backend/callback literals, scoped Core session/startup/screensaver/watchdog paths, disabled updater/Gallery composition and boundaries, local-only disabled pages, absent retired packages, production and output evidence, installer/Store guards, all individual outcomes and required named regression cases. Outputs b3-isolation-checkpoint.json. No added test count, no dependency changes, no new publishing path. Static source checks are intentionally scoped and cannot prove dynamic call graph or runtime security. Shallow checkout works because baseline blob IDs are recorded and the gate compares current tracked blobs.

## Closure and deferred gates

After successful CI and artifact verification, close B3 at source/contract level only. B4: archive containment and budgets, dependency/advisory and verified acquisition gates, unsafe components excluded. B8: complete lifecycle/descendant ownership, watchdog fault injection/aggregate bounds, multi-session/ACL/authentication behavior. B9: path/data recovery and safe non-destructive migration. B10/B11: native/Windows integration, pinned installer, explicit verified payload, path/reparse/TOCTOU/uninstall checks, resource loading and desktop acceptance, runtime egress testing. No side-by-side runtime safety proven; no simultaneous desktop engines supported. G4–G8 remain open; release-level G3 not closed. Historical .NET baseline and known dependency advisories remain release blockers. Do not run or distribute intermediate binaries.

## Final B3 checkpoint evidence

[Run 48989831795](https://github.com/AEnigmatrices/lively/actions/runs/48989831795), commit dce883405dbee1ef3544f40e3f612737fa54ff49, job 150681582520, artifact 16623686463, 1,716,317 bytes, SHA-256 `b7bca6e63934eeb4e5a683c9cc35a288783c116c5fe0cf4e855da8f4f41c3aca` independently matched GitHub. run.txt commit matches. All 143 individual TRX outcomes Passed, all 19 consolidated checks true, all six historical blobs identical, no unexpected upstream identity or Gallery endpoint paths, no missing regression cases, 17 production projects / 172 distinct resolved package-version pairs. B3 source/contract scope closed; deferred release gates above remain open. Next B4.
