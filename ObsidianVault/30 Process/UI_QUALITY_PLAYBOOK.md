# UI Quality Playbook

Use this playbook for UI changes. Update it when review scope, required evidence or visual standards change. Follow [browser setup](../../e2e/README.md) before running Playwright.

## 1) What Counts as a UI Change

Treat the task as a `UI Change` when it edits any of these:
- `MiniPainterHub.WebApp/Pages/**/*.razor`
- `MiniPainterHub.WebApp/Layout/**/*`
- `MiniPainterHub.WebApp/Shared/**/*`
- `MiniPainterHub.WebApp/wwwroot/css/**/*`
- `MiniPainterHub.WebApp/wwwroot/index.html`
- any design token, spacing, typography, navigation, panel, form, or responsive behavior

UI changes are not complete when the page merely compiles or renders.

## 2) Required Workflow

For every UI change:
1. Identify the page goal, main actions, and primary visual hierarchy before editing.
2. Implement the change with layout discipline and existing product constraints.
3. Resolve the required review scope with `npm --prefix e2e run ui-review:scope`.
4. Run the correct Playwright UI review command:
   - localized review: `npm --prefix e2e run test:ui-review`
   - full app sweep: `npm --prefix e2e run test:ui-review:full`
5. Run behavioral verification with `npm --prefix e2e run test:smoke`.
6. Review generated screenshots and manifest in `output/playwright/ui-review/`.
7. Fix obvious visual problems immediately.
8. Rerun the same Playwright review scope.
9. Repeat the fix-and-rerun loop until no obvious problems remain in the reviewed scope or a real blocker is documented.

Optional diagnostics:
- `./.venv/Scripts/python tools/ui_snapshot_panel.py`
- `python tools/ui_audit_browser_use.py`

These diagnostics do not replace Playwright review.

## 3) Scope and coverage

[The review matrix](../../e2e/ui-review.matrix.json) defines impact patterns, groups and automatic full sweeps. [The resolver](../../e2e/scripts/resolve-ui-review-scope.js) selects groups from changed paths. Use [scenario definitions](../../e2e/tests/helpers/ui-review.js) for concrete screens, states and viewport sizes.

- Localized changes cover the affected routes, shared shell, desktop and at least one narrow viewport.
- Run a full sweep for global styles or theme, index shell, layout, shared UI primitives, authentication shell or navigation changes. Escalate manually if a broad change falls outside the automatic patterns.
- Review desktop with the personal panel open and collapsed, and mobile with the panel open. Include populated, empty, restricted, validation and failure states where relevant.
- For headers and hero alignment, measure the brand, content shell, title and first surface left edges at the requested viewport. Include 1365 × 768 at device scale factor 1.5 for a 2K display at 150%. Investigate unintended differences greater than 1–2 pixels.

## 4) Review Checklist

Check every reviewed screen for:
- layout balance and proportional shell sizing
- spacing rhythm and consistent grouping
- readable typography and clear hierarchy
- consistent button, card, form, and panel behavior
- no clipping, overlap, truncation, or accidental whitespace
- responsive behavior at the required viewports
- focus visibility and basic accessibility cues
- visual polish that looks intentional rather than incidental

Resolve visible in-scope issues and repeat the same review before delivery.

## 5) Required Output

Every UI review run must produce:
- screenshots in `output/playwright/ui-review/`
- `manifest.json`
- `report.md`

Every UI delivery summary must include:
- routes, states, and viewports reviewed
- commands run
- whether the review was localized or full-app
- confirmation that the fix-and-rerun loop was completed
- any remaining visual follow-up worth doing, but only for items intentionally deferred or blocked
