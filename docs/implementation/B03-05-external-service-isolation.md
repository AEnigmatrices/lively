# B3.5 — External service isolation

Status: updater slice implemented; initial CI failed compilation, corrective change pending verification; Gallery slice outstanding.

## Upstream updater

Source commit [b5bb297](https://github.com/AEnigmatrices/lively/commit/b5bb2977cbfeca1dc35fee974f29277f87d9bfad), [run 48986662217](https://github.com/AEnigmatrices/lively/actions/runs/48986662217) queued at first check.

- Existing GithubUpdaterService and AppUpdaterClient types now inert, preserving interfaces and historical enum values. No timer, release lookup, transport construction, background subscription, network, or download; operations reject with NotSupportedException, no release metadata or events. Core no longer starts scheduled checking or balloon notification. Tray update menu removed.
- AppUpdateServer no longer accepts updater/downloader or file/process dependencies. Check, release lookup, install and channel change reject with gRPC Unimplemented; status returns notchecked, UTC minimum timestamp and empty metadata; stream completes. No descriptor/schema changes.
- Update page replaced by local version display and explicit disabled-state explanation. No WebView2 changelog load, upstream Store action, update download or installation, or WebView2 prerequisite installation from this page. Settings channel switching command and controls removed. Other user-initiated browser links, wallpaper and unrelated downloads are not disabled by this slice. English placeholder copy pending final localization.
- Eight additional contract cases (134 expected) exercise inert service, rejection of both channels, disabled client without Core connection, fixed status, rejection of mutating RPC and completed stream. Direct production source linked into tests; no actual updater, network, installer or Core launch. Existing protobuf tests retained.
- Remaining: Gallery still active, must be isolated next; review residual updater references, actual UI navigation and no-egress runtime acceptance later. Generic GithubUtil and download services retained for other consumers, not used by these updater entry points. ADR-012 remains proposed long-term policy; initial disablement is implementation of current B3 scope, not a permanent feature removal decision. No installable output or release.

## Initial updater CI failure and correction

[Run 48986662217](https://github.com/AEnigmatrices/lively/actions/runs/48986662217), source commit b5bb2977cbfeca1dc35fee974f29277f87d9bfad, job 150671609375: inventory and SDK setup succeeded; compilation failed with two CS1061 errors in Lively.UI.WinUI/Views/MainWindow.xaml.cs (115,57: AppUpdateViewModel.IsUpdateDownloading; 127,33: AppUpdateViewModel.CancelCommand). Contract execution skipped. The window-close handler still depended on the removed update-download state and cancellation command. Correction removes that obsolete viewmodel field, constructor dependency and update-only cancellation; preserves the existing library operation confirmation and cancellation, first-run/update-notice handling and normal shutdown. No updater functionality reintroduced, no test or gate changes. Replacement CI pending, 134 cases expected; last independently verified contract checkpoint remains 126.
