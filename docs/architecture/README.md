# Architecture

Core (WPF, currently net9) owns wallpaper orchestration, display and desktop integration, playback policy, settings, process ownership and RPC. WinUI 3 is a separate on-demand client. CLI and ConsoleDemo use the same gRPC clients. Core hosts five Protobuf services over GrpcDotNetNamedPipes. Managed players use newline-delimited JSON over stdin/stdout; mpv uses JSON named pipes; Watchdog uses text commands over stdin. Browser/player native subprocesses complicate ownership.

Keep process boundaries and existing formats. Proposed supported modern .NET, Windows 11 x64 unpackaged, framework-dependent desktop runtime shared among managed apps; Windows App SDK self-contained initially. Default engines WebView2 and mpv. Optional CefSharp, LibVLC, WMF, external applications and screensaver remain separate. JSON directories remain suitable; no database. Native AOT only selectively after measurements.

The native desktop attachment uses Explorer Progman/WorkerW and newer layered desktop detection. Undocumented shell behavior is an inherent compatibility constraint. Retain existing detection until tested.

Internal dependency graph is acyclic (30 project-reference edges observed). Models and Common have broad reverse dependency impact; retain compatibility targets until legacy consumers migrate. See [A03](../audit/A03-dependency-graph.md) and [contracts](../compatibility/README.md).
