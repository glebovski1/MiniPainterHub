# Vault Specification

The Obsidian vault is the durable MiniPainterHub knowledge base. Root markdown files stay small because local tools may expect them, but long-lived project knowledge belongs here.

## Goals

- Make project knowledge discoverable without forcing agents to scan the repository.
- Separate source-of-truth rules from task-local notes, screenshots, and planning artifacts.
- Keep documentation easy to refactor as the project grows.
- Preserve Obsidian-friendly links while staying readable in GitHub and local editors.

## When to use this note

Read this before changing vault structure or documentation ownership. Update the rules here first, then adjust [Knowledge Map](<Knowledge Map.md>), [Agent Navigation](<Agent Navigation.md>) and [Project Index](<Project Index.md>) where their routes change.

## Source-Of-Truth Rules

- Running code wins over stale documentation.
- Root `AGENT.md` and `AGENTS.md` are compatibility pointers into the vault.
- [Agent Navigation.md](<Agent Navigation.md>) owns task-to-note routing.
- [Knowledge Map.md](<Knowledge Map.md>) owns folder purpose and retrieval rules.
- This file owns vault structure and refactoring policy.
- Folder `README.md` files own local routing inside each major vault area.
- [Decision Index](<../30 Process/Decisions/README.md>) owns accepted ADR discovery.

## Note Contract

When creating or substantially refactoring a durable vault note, include enough of this contract to make the note self-routing:

- Purpose: what decision or workflow the note owns.
- When to read: task types that should start here.
- Update triggers: code, process, or design changes that require edits.
- Related notes: only the nearest source-of-truth links.

Existing notes do not need churn-only rewrites, but add these fields when the note is already being edited for substance.

## Refactoring Policy

- Add new knowledge to the smallest existing folder that owns it.
- Split a note only when it has multiple owners, repeated update conflicts, or unrelated audiences.
- Merge notes when they duplicate rules and one is not a clear source of truth.
- Add a new top-level folder only after updating this specification and [Project Index.md](<Project Index.md>).
- Prefer hub notes over duplicate summaries. Link to the source rather than copying policy text.
- Archive stale or superseded notes before removing active links to them.
- Use `_logs/vault-changes/` for meaningful vault edits and `_logs/reflections/` for post-edit self-reflection.
- Use `_templates/` for reusable note templates.

## Verification

Run `python tools/docs/check-doc-references.py --repo .` from the repository root. Check moved archives, screenshot links and section anchors separately. The checker skips archived files and embedded images and does not validate heading names. For links with both spaces and a heading, encode spaces as `%20` and omit angle brackets.
