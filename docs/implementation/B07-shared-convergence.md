# B7 — Shared convergence

Status: B7.1 independently verified; B7.2a Grpc.Client retargeted, CI pending. Entry checkpoint: [B6 final evidence](B06-legacy-executables.md), 82d6b13150dfe5e7ae9a8dd5665c1582a6b14de8, run 49087878943, artifact 16665163622.

## Baseline

17 production projects: ten maintained .NET 11 executables, three modern libraries (Common.Services still dual-targeted), four netstandard2.0 shared libraries; contract runner net11.0. 152 production/48 contract package-version pairs; 29 selected archives; 845 PE records; zero observed NuGet advisories. All release gates remain denied. Shared graph includes Grpc.Core 2.46.6, Grpc 2.46.6, Grpc.Core.Api 2.71.0, Grpc.Tools 2.76.0 and GrpcDotNetNamedPipes 3.1.0. No assumption of native transport removal until verified.

## Sequencing

| Slice | Objective | Evidence |
| --- | --- | --- |
| B7.1 | Retire Common.Services net472 | Evaluated single modern target, real DLL, all consumers build, no Framework graphs |
| B7.2 | Retarget Grpc.Client, Common and Models individually in reverse dependency order | Inspect project graph, preserve JSON/protocol types, compare resolved package graphs and all contracts |
| B7.3 | Retarget Grpc.Common and remove redundant full native Grpc.Core/Grpc package dependency | Inspect generated stubs and named pipe transport APIs, retain Grpc.Core.Api and generator as needed, require unchanged proto/schema and no native Grpc.Core runtime files |
| B7.4 | Review redundant compatibility packages and package version convergence | Remove only with evidence, retain patched versions wherever resolved, compare actual graph and warnings |
| B7.5 | Central version management and reproducible locks | Migrate existing versions without accidental upgrades, generate real locks in Windows CI, verify locked restore across supported graphs; no speculative fabricated locks |
| B7.6 | Consolidated closure | All maintained targets modern, 247+ passing contracts, unchanged schema, exact dependency inventory and no native gRPC, release denied |

Exact order within B7.2/3 depends on the real dependency graph. Do not introduce Windows-specific targets to shared libraries unless required. Preserve Newtonsoft.Json and generated Protobuf contracts. NAudio, NPSMLib, Magick.NET variant and further WinUI upgrades are separate reviewed changes, not prerequisites for retargeting. No application launches, publishing or release. All previous security checks remain in force.

## B7.1 — Common.Services

B7.1 candidate: retire Common.Services net472 by changing only TargetFrameworks=net11.0;net472 to TargetFramework=net11.0; retain C# 9.0, all package versions and source. At verified B6 closure every maintained executable has a modern runtimeconfig and no Framework executable remains. Common.Services modern copy was already verified for WebView2/CefSharp. Preserve B5 modern library output checks and require exactly three .NET 11 library records; remove only obsolete expectation of a net472 DLL. Add a full evaluated production target/restore graph gate for 17 projects: ten executable projects (Exe/WinExe), seven libraries, only net11.0 (including existing Windows versions) and the exact four netstandard2.0 libraries (Common, Models, Grpc.Common, Grpc.Client) are allowed, no multi-target projects or legacy Framework targets. Require assets for each and check all target graph TFMs against the evaluated target, without rejecting valid RID suffixes. Retain existing B3/B4/B5/B6 gates and dependency pin assertions; review graph differences before removing any compatibility packages. No changes to shared serialization, IPC, runtime policy, renderer or application code. CI pending.

## B7.1 final verified evidence

B7.1 independently verified at 8fa7dbe93c09a372ca18c856d4c47c9e4f447f19, [run 49088970318](https://github.com/AEnigmatrices/lively/actions/runs/49088970318), job 151000889808, artifact 16665866785 (1,991,981 bytes; SHA-256 `1cbd3304a43babe4d4bb850141057a492df34c120f1a94f664bfd9373372dceb`). Recomputed ZIP digest and all ten embedded B4 evidence hashes, 247 individual TRX outcomes Passed, eleven B4/seven native checks passed. Evaluated production convergence report SHA-256 `84ae5eab4cbea4f678ad49e6777367ed2ee85a9de86ea006ac79740d542350ec`: 17 projects, ten .NET 11 executables, three .NET 11 libraries, four netstandard2.0 libraries, no Framework target or restore graph. Common.Services sole net11.0 DLL SHA-256 `a9d535e9aa712d45d1189e45cf38ff820526181a63340119ef00b40372e221e8`. 148 production/48 contract package-version pairs (previously 152/48), zero observed advisory/audit/resolution warnings and zero PRI263. 29 selected package archives, 845 PE records (465 x64 review, 359 neutral IL, 20 alternate exclusions, one blocked), all unapproved. No application execution or release.

## B7.2a — Grpc.Client retargeting prerequisite

B7.2a candidate: reverse-dependency-safe order correction after inspecting all 17 production csproj and contract project references. Grpc.Client is the only remaining netstandard consumer of Common and Models other than Common itself referencing Models. A netstandard2.0 consumer cannot reference net11.0; migrate Grpc.Client first, then Common, then Models, with Grpc.Common independently migrated in B7.3. This is consumer-before-dependency retargeting, not changing dependency direction. Grpc.Client consumers CLI, ConsoleDemo and WinUI already target net11.0. Change only Grpc.Client TargetFramework netstandard2.0 to net11.0; retain C# 8.0, GrpcDotNetNamedPipes 3.1.0, all three project references and source, no native gRPC removal yet. Add actual compiled library output to existing identity/hash gate; require 14 modern and exactly three remaining standard libraries, retain all previous security/version/contract checks. Compare resolved dependencies after CI. No runtime or distribution claims. CI pending.
