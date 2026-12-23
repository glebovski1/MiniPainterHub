# Knowledge Map

Use this map when choosing where project knowledge belongs. Update it with the [vault specification](<Vault Specification.md>) when a folder changes purpose.

## Folder Roles

| Folder | Owns | Does not own |
| --- | --- | --- |
| `00 Start Here` | Vault entry points, routing, structure rules, agent navigation | Product or implementation details |
| `10 Project` | Product overview, development data and source map | Process policy or source-level architecture rules |
| `20 Engineering` | Architecture, code style, deployment, performance and validation guidance | Task plans and design explorations |
| `30 Process` | Contribution workflow, best practices, anti-patterns, UI/process playbooks, decisions, change log | Long-lived product specs |
| `40 Design` | Roadmap, proposals, mockups, design exports and implementation plans | General engineering policy |
| `50 Visual Assets` | Screenshots and visual reference assets | Written specs unless tightly coupled to the asset folder |
| `_templates` | Reusable note templates | Project-specific decisions or source-of-truth content |
| `_logs` | Vault change logs and reflection logs | Canonical project knowledge |
| `_archive` | Preserved stale, merged, or superseded notes | Active guidance |

## Retrieval Pattern

- Start at [Agent Navigation](<Agent Navigation.md>). Use [Project Index](<Project Index.md>) for browsing.
- Outside the vault, the [repository README](../../README.md) owns quick start and the screenshot tour. [Browser setup](../../e2e/README.md) owns harness commands. [docs](../../docs/README.md) contains historical and task-local material.
- Prefer one source-of-truth note and one supporting note.
- Follow links only when the current note names them as relevant to the active task.
- Do not read the entire vault to answer a local code or docs question.

## Maintenance Pattern

- Keep stable rules in playbooks or engineering notes.
- Keep one-off investigation output out of source-of-truth notes unless it becomes reusable guidance.
- Move stale project commentary into an audit or changelog rather than leaving it in active workflow docs.
- Prefer relative markdown links so the vault works in Obsidian, GitHub, and local editor previews.
- Prefer folder `README.md` notes as local indexes.
- Add frontmatter to new ADRs and high-traffic routing notes when it improves retrieval.
- Archive first; permanent deletion requires an explicit user request.
