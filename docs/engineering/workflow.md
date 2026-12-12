# Engineering workflow

Read current branch, status, handover, relevant findings and ADRs. Plan a focused change, preserve baseline behavior, use atomic direct commits with expected HEAD and no force. Inspect CI evidence before advancing dependent work. Record actual tool errors and unresolved checks, not invented success.

Separate source changes from broad formatting, dependency changes and release policy changes. Add tests before or alongside bug fixes. Pin tooling and input versions, preserve licenses. Keep generated files out of source except intentional locks/fixtures. No private data or secrets in public logs/artifacts. Use separate commits for documentation evidence when needed. Avoid publishing vulnerable baseline artifacts.

Status is current; roadmap is plan; handover is immediate next action; audit is historical. Each milestone record should list commit/run URLs, commands, results, limitations and next action.
