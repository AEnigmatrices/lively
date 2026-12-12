# B3.2 — Runtime paths and startup (first slice)

Status: implemented, Windows CI verification pending. Based on B3.1 checkpoint 2ec4aa1.

- Models/ForkIdentity.cs defines the stable prefix, fork data and temp roots, default library, token entropy and startup default. No new dependency or target change.
- Common paths and ML paths derive from this identity; Core fallback library, CEF log deletion/cache/log path, Gallery cache and packaged-path leaf use fork identity. The packaged deployment remains unsupported.
- Both NLog configs have a literal fork root so even pre-initialization logging does not use the official root. A contract test checks both XML targets against the shared prefix; this is an intentional duplication rather than a late logger configuration change.
- Startup defaults off. Unpackaged HKCU Run operations use the explicit fork value and actual process executable path. Packaged startup returns disabled without modifying Store tasks.
- DPAPI entropy is independent of the old mutex name. No upstream token migration.
- Six new contract cases; minimum raised to 87. Existing fixtures unchanged. Tests do not write registry values, launch Core, or touch real application data.

Not complete: same-session mutex/IPC identity, SID/session scoping, cross-session writer exclusion, ownership and ACLs, legacy utilities, installer, updater/Gallery disablement, arbitrary configured library paths and destructive cleanup/reparse checks. NLog tests inspect configuration, not actual desktop log writes. Registry behavior and real Windows startup remain unverified. Do not run or install this intermediate build. No final branding or release version assigned.
