# B6 — Legacy executables

Status: inventory complete; B6.1 Watchdog candidate implemented, CI pending. Baseline: B5 closure at ed4f4ef6778507b1f5aa2d4049fdbbcebe648862, run 49079709587, artifact 16661778357. See [B5 closure](B05-modern-runtime.md), [historical A4](../audit/A04-legacy-apis.md) and [roadmap](../ROADMAP.md).

## Evaluated Release x64 inventory and proposed order

| Slice | Project | Baseline platform | Dependencies and migration focus |
| --- | --- | --- | --- |
| B6.1 | Lively.Utility.Watchdog | x64 | No package/project references; preserve WinExe, handle/acknowledgement protocol and assembly metadata; framework-dependent SDK project; no AOT yet |
| B6.2 | Lively.Utility.Screensaver | x64 | No package/project references; preserve COM, arguments, startup and launch semantics |
| B6.3 | Lively.Player.Wmf | x64 | Common/Models, Newtonsoft.Json 13.0.4; WPF XAML/resources and MediaElement |
| B6.4 | Lively.Player.WebView2 | x64 | Common/Models/Services, WebView2 1.0.3595.46; WinForms/DPI, JS/IPC compatibility |
| B6.5 | Lively.Player.Vlc | AnyCPU (blocked I386 prefer-32-bit) | Common/Models, LibVLCSharp.WinForms 3.9.4, VideoLAN.LibVLC.Windows 3.0.21; explicit x64 mapping, native output review |
| B6.6 | Lively.Player.CefSharp | x64 | Common/Models/Services; coordinated CefSharp/Chromium 158.0.70/158.0.7 historical graph; verify modern counterpart before changing security gate |

Each baseline target is Framework 4.7.2. Migrate individually with existing source/contract gates, exact output identity checks and framework-dependent runtimeconfig; preserve protocol and manifests, resources, designer metadata and historical assembly version unless evidence warrants a focused change. Check process launch defaults and DPI implications; actual applications remain unexecuted until authorized acceptance. Preserve Common.Services net472 until the last consumer migrates; retire transitional shared targets in B7. No public installable artifacts, AOT, publishing or release. Update inventory and compare package/advisory/architecture evidence after every slice. Optional player distribution remains undecided. Do not change supported desktop frameworks or remove native players based solely on compile success.

## B6.1 — Watchdog

B6.1 Watchdog candidate: replace historical non-SDK project with SDK-style net11.0 WinExe, explicit x64 platform target and win-x64 RID, framework-dependent, no trimming/AOT, retaining assembly name, root namespace, original AssemblyInfo.cs metadata/version 1.0.0.0 and C# 7.3. Retire App.config containing only obsolete .NET Framework startup entry (history retained). No package/project references or application source changes; native Win32 handle APIs remain unchanged. SDK-style solution project type GUID updated with original instance GUID and existing solution mappings preserved. AppendRuntimeIdentifierToOutputPath=false makes Release x64 output bin/x64/Release/net11.0. Existing identity/runtime verifier now requires the new EXE/DLL/deps/runtimeconfig, exact assembly version and x64 Windows GUI apphost PE metadata; native output check requires both watchdog apphost and managed DLL machine 0x8664 with no distribution approval. No execution, no installer or release. All prior B3/B4/B5 regression gates retained. Full Windows CI pending; B8 must verify real redirected-stdio and duplicated-handle behavior under the new host.
