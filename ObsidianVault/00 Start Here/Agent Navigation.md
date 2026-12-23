# Agent Navigation

Start here to select the smallest useful project note. Update this table when a route or owner changes. Use the [Project Index](<Project Index.md>) to browse instead.

## Fast Route

1. Use this note to choose one vault source of truth.
2. Read only the selected note and directly referenced supporting notes.
3. Keep repository and vault context focused on the current task.
4. If code and vault docs conflict, trust running code and update the affected vault note.

## Task Routes

| Task | Read first | Add only if needed |
| --- | --- | --- |
| Product, local run or demo data | [Project overview](<../10 Project/README.md>) | [Source map](<../10 Project/project_structure.txt>) |
| Feature status or prioritization | [Product roadmap](<../40 Design/Product Roadmap.md>) | [Design index](<../40 Design/README.md>) |
| Architecture, layering, persistence, contracts | [ARCHITECTURE.md](<../20 Engineering/ARCHITECTURE.md>) | [Engineering index](<../20 Engineering/README.md>) |
| Code style or local conventions | [CODE_STYLE.md](<../20 Engineering/CODE_STYLE.md>) | [ANTI_PATTERNS.md](<../30 Process/ANTI_PATTERNS.md>) |
| Workflow, verification, delivery format | [WORKFLOW_PLAYBOOK.md](<../30 Process/WORKFLOW_PLAYBOOK.md>) | [CONTRIBUTING.md](<../30 Process/CONTRIBUTING.md>) |
| UI, layout, visual review | [UI_QUALITY_PLAYBOOK.md](<../30 Process/UI_QUALITY_PLAYBOOK.md>) | [Workshop Gallery](<../40 Design/Workshop Gallery/>) |
| Tests and quality gates | [Contributor checks](<../30 Process/CONTRIBUTING.md>) | [Browser setup](../../e2e/README.md) |
| Performance, caching or WASM boot | [Performance guide](<../20 Engineering/Blazor WASM Performance Log.md>) | [.NET upgrade notes](<../20 Engineering/DOTNET_10_UPGRADE.md>) |
| Deployment or hosting | [DEPLOYMENT.md](<../20 Engineering/DEPLOYMENT.md>) | [CONTRIBUTING.md](<../30 Process/CONTRIBUTING.md>) |
| Failed release, lost SQL data or missing uploads | [Recovery runbook](<../20 Engineering/Recovery Runbook.md>) | [Release checks](../20%20Engineering/DEPLOYMENT.md#rollback) |
| Design artifacts and mockups | [Design index](<../40 Design/README.md>) | [Decisions](<../30 Process/Decisions/README.md>) |
| Documentation structure or vault refactor | [Vault Specification.md](<Vault Specification.md>) | [Knowledge Map.md](<Knowledge Map.md>) |
| Durable decisions or ADRs | [Decision index](<../30 Process/Decisions/README.md>) | [Architecture](<../20 Engineering/ARCHITECTURE.md>) |

## Update Rules

- Add durable knowledge to the smallest matching vault folder.
- Add or update a link in [Project Index.md](<Project Index.md>) when the note should be discoverable from the vault root.
- Update [Vault Specification.md](<Vault Specification.md>) before adding a new top-level vault category or changing the meaning of an existing category.
- Keep task-local notes out of the vault unless they are expected to guide future work.
- Archive stale or superseded notes instead of permanently deleting them.
- Log meaningful vault edits under `_logs/vault-changes/` and run a reflection pass afterward.
