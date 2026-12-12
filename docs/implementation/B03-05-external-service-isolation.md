# B3.5 — External service isolation

Status: B3.5 source/contract checkpoint complete; runtime acceptance remains open.

## Upstream updater

Source commit [b5bb297](https://github.com/AEnigmatrices/lively/commit/b5bb2977cbfeca1dc35fee974f29277f87d9bfad), [run 48986662217](https://github.com/AEnigmatrices/lively/actions/runs/48986662217) queued at first check.

- Existing GithubUpdaterService and AppUpdaterClient types now inert, preserving interfaces and historical enum values. No timer, release lookup, transport construction, background subscription, network, or download; operations reject with NotSupportedException, no release metadata or events. Core no longer starts scheduled checking or balloon notification. Tray update menu removed.
- AppUpdateServer no longer accepts updater/downloader or file/process dependencies. Check, release lookup, install and channel change reject with gRPC Unimplemented; status returns notchecked, UTC minimum timestamp and empty metadata; stream completes. No descriptor/schema changes.
- Update page replaced by local version display and explicit disabled-state explanation. No WebView2 changelog load, upstream Store action, update download or installation, or WebView2 prerequisite installation from this page. Settings channel switching command and controls removed. Other user-initiated browser links, wallpaper and unrelated downloads are not disabled by this slice. English placeholder copy pending final localization.
- Eight additional contract cases (134 expected) exercise inert service, rejection of both channels, disabled client without Core connection, fixed status, rejection of mutating RPC and completed stream. Direct production source linked into tests; no actual updater, network, installer or Core launch. Existing protobuf tests retained.
- Remaining: Gallery still active, must be isolated next; review residual updater references, actual UI navigation and no-egress runtime acceptance later. Generic GithubUtil and download services retained for other consumers, not used by these updater entry points. ADR-012 remains proposed long-term policy; initial disablement is implementation of current B3 scope, not a permanent feature removal decision. No installable output or release.

## Initial updater CI failure and correction

[Run 48986662217](https://github.com/AEnigmatrices/lively/actions/runs/48986662217), source commit b5bb2977cbfeca1dc35fee974f29277f87d9bfad, job 150671609375: inventory and SDK setup succeeded; compilation failed with two CS1061 errors in Lively.UI.WinUI/Views/MainWindow.xaml.cs (115,57: AppUpdateViewModel.IsUpdateDownloading; 127,33: AppUpdateViewModel.CancelCommand). Contract execution skipped. The window-close handler still depended on the removed update-download state and cancellation command. Correction removes that obsolete viewmodel field, constructor dependency and update-only cancellation; preserves the existing library operation confirmation and cancellation, first-run/update-notice handling and normal shutdown. No updater functionality reintroduced, no test or gate changes. Replacement CI pending, 134 cases expected; last independently verified contract checkpoint remains 126.

## Replacement updater CI evidence

[Run 48987288293](https://github.com/AEnigmatrices/lively/actions/runs/48987288293), commit 81e1fa6dd4c311432e62dd3d604f01b37f4c8fa9, job 150673585296: full Release x64 build and 134/134 individual TRX Passed, zero failed/skipped, all eight updater cases passed. Artifact 16622431521, 1,725,257 bytes, SHA-256 `1092c8df944d3c748847a52a9e791994233470f257ad6dcc5dc14bb49d5cfea1` independently matched GitHub, run.txt commit matched.

## Gallery isolation slice

Source commit [4a5be27](https://github.com/AEnigmatrices/lively/commit/4a5be27c7ed9c4d7261854ca3bcad4907f036ff2), [run 48988018690](https://github.com/AEnigmatrices/lively/actions/runs/48988018690) in progress at first check.

- GalleryClient remains API-compatible with inert constructor and compatibility overload that never accesses injected HTTP factory/token store. No transport, backend address, token access, OAuth callback server, token refresh or browser launch. Initialize completes without work; no logged-in state, release of credentials or events. Every remote operation (OAuth, profile, logout/delete, health, search, subscriptions, download/upload) rejects with NotSupportedException before accessing its arguments or resources.
- WinUI DI uses the parameterless constructor explicitly, removing backend endpoint and OAuth configuration from active composition. MainViewModel no longer initializes Gallery or subscribes to login/logout, main account controls removed. Gallery navigation retained as static unavailable-state page, with no login/subpage navigation. Library Gallery import and share upload reject before filesystem operations; local wallpaper import/export retained. No historical token file migrated, modified or deleted.
- Seven added contract cases (141 expected) reference actual Gallery project and use throwing HTTP/token dependencies. Verify inert initialization, both OAuth code requests, all account/query/subscription operations, preservation of existing/nonexistent download files, no progress/event callbacks and upload stream unchanged. No actual networking, listener or desktop launch.
- Remaining: review dormant Gallery viewmodels/dialog registrations and cache/token utilities, direct links outside the service boundary and residual updater UI; actual UI and no-egress acceptance later. Legacy dependencies retained for now, package convergence later. No final localization or permanent Gallery removal decision. No installer or release.

## Gallery CI evidence

[Run 48988018690](https://github.com/AEnigmatrices/lively/actions/runs/48988018690), commit 4a5be27c7ed9c4d7261854ca3bcad4907f036ff2, job 150675887296: full Release x64 build and 141/141 individual TRX Passed, zero failed/skipped; ten executable sets and twenty installer checks. Artifact 16621974345, 1,676,399 bytes, SHA-256 `2a0409e2c6f0b27e156704038d15c6f6938054d999b371a18d4d23de3c5e4bee` independently matched GitHub, run.txt commit matched.

## Residual Gallery UI and credential storage

Source commit [8f06d82](https://github.com/AEnigmatrices/lively/commit/8f06d82ad04e71028022d7f4075fbdece16f42d6), [run 48988775017](https://github.com/AEnigmatrices/lively/actions/runs/48988775017) in progress at first check.

- Four dormant Gallery login/library/subscription/account pages now contain only local disabled-state notices, no viewmodel resolution or child navigation. Remove five dormant Gallery viewmodel registrations and Gallery-specific disk-cache registration. Profile and report dialogs show local unavailable message; restore returns an empty selection without enumerating the input. Remove upload/link buttons from share dialog, preserve local ZIP export.
- JsonTokenStore is inert even if called directly: Get returns a new empty model, Set/Clear reject without accessing disk. Historical files remain untouched. Remove unused Watson 5.1.3 and CSharp.OperationResult 0.1.6 direct dependencies from Gallery project. Existing Common reference retains Microsoft.Extensions.Http for compatibility signature. No general package upgrades; review actual resolved inventory after CI.
- Two additional tests (143 expected) verify isolated empty token state and rejection of write/clear. No production token file read or mutation. Historical viewmodels, DTOs and generic cache helpers remain compiled for now; no registration or navigation path for retired pages, disabled client remains the service boundary. Review remaining references at B3.6. User-initiated About/Help links are not automatic backend requests; retain attribution. User-initiated depth model release acquisition is distinct from application updates and remains subject to later verified artifact/download hardening. This is not an app-wide no-network guarantee. No installer, desktop execution or package release.

## Residual Gallery CI evidence and B3.5 source closure

[Run 48988775017](https://github.com/AEnigmatrices/lively/actions/runs/48988775017), commit 8f06d82ad04e71028022d7f4075fbdece16f42d6, job 150678254947: full Release x64 build, 143/143 individual TRX Passed, 10/10 executable output sets, 20/20 static installer checks, four explicit MSBuild guard rejections. Artifact 16622563639, 1,721,789 bytes, SHA-256 `8051a4a25926566f3de131e651e2cd0b86e6a473e47ce6df623980532041dae2` matched GitHub, run.txt matched. Both token store cases passed. Compared to run 48988018690, eight resolved package-version pairs and identities removed, none added: Watson/5.1.3, CSharp.OperationResult/0.1.6, IpMatcher/1.0.4.4, RegexMatcher/1.0.8, Timestamps/1.0.2, UrlMatcher/2.0.1, System.Text.Encodings.Web/7.0.0, System.Text.Json/7.0.2. 17 projects retained; 157 to 149 distinct identities, 180 to 172 distinct pairs. Other versions of JSON dependencies remain. All 81 baseline test names including parameterized cases retained among 143. B3.5 source/contract complete; later runtime UI/no-egress and secure model acquisition remain open.
