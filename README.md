# Lively Wallpaper — personal modernization fork

An independent engineering fork of [Lively Wallpaper](https://github.com/lively-community/lively), originally created by [rocksdanister](https://github.com/rocksdanister).

**Status: development only. No verified fork installer or stable release exists yet.** Do not install or run any intermediate fork build alongside official Lively: source-level isolation has been implemented, but security, installer and interactive acceptance gates remain open.

## Direction

- Preserve Lively's wallpaper compatibility, separate Core and UI, WPF Core, WinUI 3 frontend and independent rendering players.
- Keep application implementation in C#; retain existing native rendering engines such as mpv and WebView2.
- Target Windows 11 x64, supported modern .NET (currently proposed .NET 11) and unpackaged desktop deployment.
- Build, test and package remotely through GitHub Actions; no local development environment is required of the owner.
- Prioritize independent identity, local-first operation, secure content handling and reliable process management.

## Development

The working branch is `core-separation`. Stage A static investigation is complete; Stage B is in progress; engineering foundation, compatibility characterization and source/contract identity isolation are complete. Security hardening has started. The [B3 checkpoint](https://github.com/AEnigmatrices/lively/actions/runs/48989831795) passed 143 tests and 19 consolidated checks. The original Release x64 solution has successfully restored and compiled in [CI](https://github.com/AEnigmatrices/lively/actions/runs/48960467260), with all 17 projects represented in the build log. The initial [compatibility suite](https://github.com/AEnigmatrices/lively/actions/runs/48973197831) also passes all 81 tests. Security warnings and release gates remain open. No performance or compatibility claims about the fork have been verified.

See [documentation](docs/README.md), [status](docs/STATUS.md), [roadmap](docs/ROADMAP.md), [agent instructions](AGENTS.md) and [handover](docs/HANDOVER.md).

## Attribution and license

This project is not an official Lively release or affiliated with its original maintainers. Original project information and credits are preserved in the [upstream README](docs/upstream/README.original.md) (its historical relative links may be viewed at the [original location](https://github.com/AEnigmatrices/lively/blob/bbffe033a85e5b4b6f65e127bd01efef72ffa703/README.md)). The official website is [livelywallpaper.net](https://livelywallpaper.net). For the original application, use its official distribution channels, not this fork.

The source is licensed under [GNU GPL v3](LICENSE). Preserve copyright notices and applicable third-party licenses; external assets may have separate terms.
