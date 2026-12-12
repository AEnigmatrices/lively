# B3.2 — Runtime paths and startup (first slice)

Status: implemented and CI verified. [Run 48976705988](https://github.com/AEnigmatrices/lively/actions/runs/48976705988), commit 69316d21bdb0bc2cfea49aae1e842ef95111dccb, job 150639734022; full Release x64 build and 87/87 tests passed, zero failed/skipped. Downloaded artifact 16617723717 (1,648,712 bytes), SHA-256 `c3d392d5875eecbcc807377664a346586f4f4c3d259d3f09da03e8ab30d14165` matches GitHub; all 87 individual TRX outcomes inspected. Based on B3.1 checkpoint 2ec4aa1.

- Models/ForkIdentity.cs defines the stable prefix, fork data and temp roots, default library, token entropy and startup default. No new dependency or target change.
- Common paths and ML paths derive from this identity; Core fallback library, CEF log deletion/cache/log path, Gallery cache and packaged-path leaf use fork identity. The packaged deployment remains unsupported.
- Both NLog configs have a literal fork root so even pre-initialization logging does not use the official root. A contract test checks both XML targets against the shared prefix; this is an intentional duplication rather than a late logger configuration change.
- Startup defaults off. Unpackaged HKCU Run operations use the explicit fork value and actual process executable path. Packaged startup returns disabled without modifying Store tasks.
- DPAPI entropy is independent of the old mutex name. No upstream token migration.
- Six new contract cases; minimum raised to 87. Existing fixtures unchanged. Tests do not write registry values, launch Core, or touch real application data.

Subsequent IPC implementation is tracked in [B3.2 IPC record](B03-02-ipc.md). Not complete: real desktop cross-session/ACL verification, legacy utilities, installer, updater/Gallery disablement, arbitrary configured library paths and destructive cleanup/reparse checks. NLog tests inspect configuration, not actual desktop log writes. Registry behavior and real Windows startup remain unverified. Do not run or install this intermediate build. No final branding or release version assigned.
