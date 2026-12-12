# Project charter

Personal modernization fork of Lively Wallpaper. Owner chooses direction and performs final interactive acceptance; agent handles source work, CI, diagnostics, tests and packaging in GitHub. No local development requirement. Work directly on core-separation.

## Scope

C# and supported modern .NET; WPF Core, WinUI 3 frontend, independent WPF/WinForms players, native mpv and WebView2. Windows 11 x64 unpackaged installer. Preserve wallpaper formats and existing rendering behavior. Proposed .NET 11 target must be verified against current SDK and Windows App SDK. Prefer framework-dependent publishing; selective Native AOT experiments only after baseline evidence.

Prioritize safe independent installation, secure downloads and content, process lifecycle, reliable JSON storage and reproducible engineering. Local-first with Gallery and upstream updater disabled initially is recommended, not a final permanent feature-removal decision.

## Non-goals

No rewrite, Rust, new UI stack, cross-platform support, new database, Store release, backend operation, x86/ARM64 release, unconditional Native AOT, or support for two active engines simultaneously controlling one desktop. Branding and release numbering remain undecided.

## Done

Supported maintained projects; CI restore/build/test and packaging; documented input integrity; isolated identity and data; compatibility contracts preserved; bounded process lifecycle; interactive acceptance on Windows 11; no unsupported security claims. See [roadmap](ROADMAP.md).
