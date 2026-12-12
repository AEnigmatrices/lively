# Stage A — static investigation

Completed 2026-12-12. Baseline unchanged during investigation. These are condensed historical reports, not verbatim conversation transcripts. Findings have mixed evidence levels; no builds/tests were run. See [baseline](BASELINE.md), [full finding ID register](FINDINGS.md) and [roadmap](../ROADMAP.md).

| Pass | Report | Findings |
| --- | --- | --- |
| A1 | [Repository structure and baseline](A01-repository-structure.md) | F001–F016 |
| A2 | [Project configuration and build targets](A02-project-configuration.md) | F017–F024 |
| A3 | [Internal dependency graph](A03-dependency-graph.md) | F025–F034 |
| A4 | [Legacy-exclusive .NET APIs](A04-legacy-apis.md) | F035–F046 |
| A5 | [NuGet compatibility and dependency health](A05-package-dependencies.md) | F047–F060 |
| A6 | [Native binaries and external assets](A06-native-binaries.md) | F061–F075 |
| A7 | [P/Invoke, COM and Windows integration](A07-windows-interop.md) | F076–F093 |
| A8 | [IPC and serialization](A08-ipc-contracts.md) | F094–F111 |
| A9 | [Process lifecycle and concurrency](A09-process-lifecycle.md) | F112–F134 |
| A10 | [Application identity and updater](A10-application-identity.md) | F135–F154 |
| A11 | [Configuration and persistent data](A11-persistent-data.md) | F155–F175 |
| A12 | [Error handling and resource management](A12-resource-management.md) | F176–F200 |
| A13 | [Build, CI, publishing and packaging](A13-build-engineering.md) | F201–F220 |
| A14 | [External services and network dependencies](A14-external-services.md) | F221–F243 |
| A15 | [Testing infrastructure](A15-testing.md) | F244–F264 |
| A16 | [Consolidated assessment](A16-consolidated-assessment.md) | Roadmap |

Public documentation deliberately records high-level defensive findings and avoids exploit reproduction details. Recheck source, upstream documentation and current support data during implementation.
