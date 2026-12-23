# AI workflow playbook

Use this playbook to scope work, choose validation and report the result. Update it when the workflow changes. [Contributing](CONTRIBUTING.md) owns commands and [UI quality](UI_QUALITY_PLAYBOOK.md) owns browser review.

## Before editing

Start with [Agent Navigation](<../00 Start Here/Agent Navigation.md>). Read the closest matching note, then inspect the implementation. Correct conflicting documentation alongside the change. Prefer a small compatible change. Explain any necessary breaking change and its migration path.

## Validation by scope

Apply the [contributor checks](CONTRIBUTING.md#choose-the-checks) for all affected areas.

- **Documentation only** — verify references and examples. Record meaningful vault edits and complete the reflection in the [vault specification](<../00 Start Here/Vault Specification.md>).
- **Quick patch** — for isolated code fixes, build and run the relevant automated tests.
- **Standard** — for changes within a domain, cover the affected services, contracts and UI. Keep test fixtures realistic.
- **High risk** — for authentication, persistence rules, API contracts, uploads or cross-domain refactors, run a full build and server tests, affected client tests and targeted endpoint or manual checks. Report residual risks.

For multi-phase work, build and run relevant tests after each code phase. Resolve failures before continuing. Start with focused checks and run broader gates at the end. For UI changes, inspect the required Playwright screenshots and rerun after fixes until clean or blocked.

## Delivery

Summarize changed files, behavior, verification results and any remaining work. For UI tasks include the reviewed routes, states, viewports, scope and output location as required by [UI quality](UI_QUALITY_PLAYBOOK.md).
