# B3 — Independent identity and installation isolation

Status: B3.1 complete; B3.2 source/contract checkpoint complete (95/95 verified); B3.3 source/contract checkpoint complete (121/121 and 10/10 output identities verified); B3.4 source/contract checkpoint complete (126/126, 20/20 static, 4/4 MSBuild guard cases); B3.5 source/contract checkpoint complete (143/143 verified); B3.6 source/contract checkpoint complete (143/143, 19/19). B3 source/contract complete; B4 in progress. [Verified inventory evidence](B03-identity-inventory-evidence.md) records CI artifact, counts, classifications and additional direct path consumers. No application changes. B2 baseline 73ae7674dbea6002aaf768ac09f0960ecd25961d, 81/81 tests passed. See [A10](../audit/A10-application-identity.md), [A14](../audit/A14-external-services.md), [ADR-011](../decisions/ADR-011.md), [ADR-012](../decisions/ADR-012.md) and [security requirements](../security/README.md). No installable output until applicable release gates.

| Step | Work package | Evidence required |
| --- | --- | --- |
| B3.1 | Identity inventory and stable internal identifier specification | Current source locations and consumers, separate upstream/fork matrix, proposed identifier decisions; final public branding not required |
| B3.2 | Centralized identity and runtime paths | Core/UI/CLI mutex and pipe consistency, independent data/cache/log/temp paths, startup default off, no upstream data access |
| B3.3 | Process and utility identity | Watchdog and UI cleanup scoped to owned processes; screensaver targets fork only; explicit assembly and runtime filename mappings |
| B3.4 | Installer and registry isolation | New stable AppId, unique installation/startup/uninstall paths; upstream deletion/uninstall/process targets absent from active fork path; no Store packaging |
| B3.5 | External service isolation | No upstream updater check/download/install execution; Gallery initialization/auth/network calls disabled at service boundary; safe UI state |
| B3.6 | Isolation tests and checkpoint | Existing 81 cases and new relevant tests pass; static installer checks and process/path/IPC behavior where feasible; interactive installation deferred to B11 |

Sequence may be adjusted for coherent commits. B3.1 rechecks actual source and proposes identifiers before changing them. Avoid gratuitous namespace renaming; runtime identity must not depend on final branding. Do not assign or reuse upstream installer GUID, mutex, startup entries or directories. Do not use name-only global termination. Side-by-side install is a goal; simultaneous desktop ownership is unsupported. No automatic upstream migration, no live user data or OAuth credentials. Preserve existing numeric contracts and content semantics. Later B4 hardens archives/dependencies, B8 expands process lifecycle, B9 storage and import, B11 interactive acceptance. Static checks are not proof of install/uninstall safety.

See [identity specification](../architecture/installation-identity.md) and [identifier contract](../architecture/installation-identity.json). Proposed stable internal prefix AEnigmatrices.Lively and deterministic new installer GUID recorded. Final public brand and release version remain undecided. B3.1 targeted source-consumer map and tracked-literal inventory reviewed via CI. No implementation or isolation verification implied.

B3.1 follow-up: verified deterministic installer GUID using Python standard library; added read-only [identity collector](../../eng/scripts/Collect-IdentityReferences.ps1) to Windows CI. Nine search categories and six known path positive controls; artifact contains matched tokens only. Result reviewed; see evidence above. No new source identity implementation or release.

B3.2: [runtime paths](B03-02-runtime-paths.md) and [IPC](B03-02-ipc.md). Earlier B3.1 statements describe that historical checkpoint only. No installer or release approved.

B3.3: [process and utility identity record](B03-03-process-identity.md). Standalone screensaver first, then watchdog/runner ownership and executable mapping. No runtime acceptance implied.

B3.4: [installer and registry isolation record](B03-04-installer-isolation.md). B3.5: [external service isolation record](B03-05-external-service-isolation.md). No installation or release approved.

B3.6: [consolidated isolation checkpoint](B03-06-isolation-checkpoint.md), CI verified at dce8834. B4: [security hardening](B04-security-hardening.md). Release-level gates remain open.
