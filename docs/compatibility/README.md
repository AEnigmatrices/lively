# Compatibility contracts

Freeze existing Protobuf field numbers, service/method names, enum values and streaming directions; reserve removed identifiers. Five services, 37 methods (31 unary, 6 streaming), principal Settings 74 fields. Whole-snapshot settings updates require consistency. Core and UI should ship from same verified build.

Managed JSON IPC uses 20 numeric Type discriminators (currently implicit enum values 0–19). Preserve numeric values and fields, explicit UTF-8, malformed/unknown handling and readiness/shutdown. mpv uses its own JSON named pipe, Watchdog text ADD/RMV/CLR. Preserve JavaScript livelyPropertyListener, livelyAudioListener, livelySystemInformation, livelyCurrentTrack, livelyWallpaperPlaybackChanged.

Wallpaper metadata, relative/explicit external paths, LivelyProperties and historical localizations must remain compatible. Nine runtime controls vs eight schema controls; bundled mpv properties include legacy tick and scalerDropdown. Update schema without rejecting supported historical content. Preserve existing user data by copy/rebase, not relocation; do not migrate tokens or browser profiles by default.

B2.3 adds [normalized descriptor fixtures](../../tests/Lively.Tests.Contracts/Fixtures/Protobuf/README.md) and [generated descriptor tests](../../tests/Lively.Tests.Contracts/ProtobufContractTests.cs), capturing 33 messages, 175 fields, 26 enums, 122 enum values, 5 deprecated fields and 1 deprecated RPC at the original baseline. 41/41 expanded suite passed; descriptor tests do not establish transport behavior or binary compatibility in every runtime scenario.

B2.4: [settings fixtures](../../tests/Lively.Tests.Contracts/Fixtures/Settings/README.md) and [settings tests](../../tests/Lively.Tests.Contracts/SettingsContractTests.cs) protect existing JSON property names, selected persisted enum numbers, defaults, synthetic settings and app-rule roundtrips and storage read failures. 61/61 expanded suite passed after Rectangle fixture correction; service recovery/atomic writes and RPC mapping not covered.

B2.5: [wallpaper fixtures](../../tests/Lively.Tests.Contracts/Fixtures/Wallpaper/README.md) and [metadata tests](../../tests/Lively.Tests.Contracts/WallpaperMetadataContractTests.cs) cover category IDs, metadata keys, safe portable/external/online references and legacy LivelyScreen and screensaver layouts. 81/81 expanded suite passed in run 48973197831. No path containment, launch or real desktop behavior claim.
