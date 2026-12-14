# Lively Wallpaper — personal modernization fork

An independent engineering fork of [Lively Wallpaper](https://github.com/lively-community/lively), originally created by [rocksdanister](https://github.com/rocksdanister).

**Status: development only. No verified fork installer or stable release exists yet.** Do not install or run any intermediate fork build alongside official Lively: source-level isolation has been implemented, but security, installer and interactive acceptance gates remain open.

## Direction

- Preserve Lively's wallpaper compatibility, separate Core and UI, WPF Core, WinUI 3 frontend and independent rendering players.
- Keep application implementation in C#; retain existing native rendering engines such as mpv and WebView2.
- Target Windows 11 x64, supported modern .NET 11 and unpackaged desktop deployment.
- Build, test and package remotely through GitHub Actions; no local development environment is required of the owner.
- Prioritize independent identity, local-first operation, secure content handling and reliable process management.

## Development

The working branch is `core-separation`. Stage A is complete; Stage B is in progress. B1–B7 source/build/contract milestones are complete (7/12). The [B7 checkpoint](https://github.com/AEnigmatrices/lively/actions/runs/49101955663) compiled all 17 production projects on .NET 11, verified 18 tracked NuGet locks under locked restores, passed 247 contract tests, eliminated the redundant native gRPC runtime and retained all release blocks. B8 process and service reliability is in progress (B8.1 startup verified with 271 contracts; B8.2 shutdown complete at source/build/contract scope with 311 contracts; B8.3a awaited reset verified with 316 contracts; B8.3b staged attachment verified with 326 contracts; B8.3c activation callback verified with 333 contracts; B8.3d.1 staged rollback verified with 338 contracts; B8.3d.2 active removal verified with 343 contracts; B8.3d.3 display change/restoration verified (348 contracts); B8.3e.1 membership snapshot verified (353 contracts); B8.3e.2 shell recovery verified (357 contracts); B8.3e.3 final activation verified (361 contracts); B8.3e.4 exit coordination verified (366 contracts); B8.3e.5 asynchronous application shutdown verified (372 contracts); B8.4a bounded command RPC verified (377 contracts); B8.4b bounded settings RPC verified (380 contracts); B8.4c bounded display reads verified (384 contracts); B8.4d.1 bounded desktop unary RPC verified (387 contracts); B8.4d.2 bounded wallpaper enumeration verified (393 contracts); B8.4e.1 display subscription reconnection verified (398 contracts); B8.4e.2 display subscription stop verified (404 contracts); B8.4e.3 wallpaper subscription lifecycle verified (410 contracts); B8.4f.1 server change notification verified (415 contracts); B8.4f.2 bounded server error delivery verified (421 contracts); B8.4g.1 exclusive interactive wallpaper session verified (427 contracts); B8.4g.2 dispatcher-owned preview cancellation verified (434 contracts); B8.4g.3 client interactive RPC lifetime verified (440 contracts); B8.4h.1 server admission/drain verified (447 contracts); B8.4i.1 named-pipe transport failed (451/452); B8.4i.1a real pipe transport verified (452 contracts); B8.4i.2 transport replacement and cancellation verified (455 contracts); B8.4 complete at source/build/contract scope (457 contracts, ten real pipe tests); B8.5a.1 screensaver transition coordination verified (465 contracts); B8.5b.1 staged window ownership and rollback verified (471 contracts); B8.5b.2 fade-window closure verified (476 contracts); B8.5b.3 preview player lifetime verified (483 contracts); B8.5b.4 shutdown integration verified (491 contracts); B8.5b.5 verified (494 contracts); B8.5a/b complete at source/build/contract scope; B8.5c.1 UI command queue verified (498 contracts); B8.5c.2 UI window restoration verified (502 contracts); B8.5c.3 main UI transition reservation candidate pending CI). Actual desktop/runtime compatibility, payload/installer acceptance and performance have not been verified.

See [documentation](docs/README.md), [status](docs/STATUS.md), [roadmap](docs/ROADMAP.md), [agent instructions](AGENTS.md) and [handover](docs/HANDOVER.md).

## Attribution and license

This project is not an official Lively release or affiliated with its original maintainers. Original project information and credits are preserved in the [upstream README](docs/upstream/README.original.md) (its historical relative links may be viewed at the [original location](https://github.com/AEnigmatrices/lively/blob/bbffe033a85e5b4b6f65e127bd01efef72ffa703/README.md)). The official website is [livelywallpaper.net](https://livelywallpaper.net). For the original application, use its official distribution channels, not this fork.

The source is licensed under [GNU GPL v3](LICENSE). Preserve copyright notices and applicable third-party licenses; external assets may have separate terms.
