# Linux migration closeout

**Completed November 11, 2026.** Use [Deployment](DEPLOYMENT.md) for releases, rollback and configuration. This note preserves the outcome and links to the evidence. Update it only to correct the historical record.

## What changed

- On November 8 the public site moved to Linux App Service `rollandpaint-prod-ca` in Canada Central. Cloudflare continued to serve `rollandpaint.com`. The move retained the existing SQL and media resources and shared Data Protection keys.
- The team verified cross-host session continuity, a Linux restart, password login, two SignalR connections, email delivery and the Google redirect. The redirect check stopped before interactive Google login. The team did not redeem the confirmation link or perform a fresh production SQL restore during cutover.
- After the 72-hour observation window, the team retired the Windows app and its paid plan and enabled the protected Linux deployment workflow. Windows remains supported for development. The former Windows DNS and rollback steps are obsolete.

## Evidence

- [Full plan, rehearsals, incident recovery, cutover and retirement](<../_archive/2026-12-21/Linux migration plan and execution.md>)
- [Closeout log](<../_logs/vault-changes/2026-11-11-linux-migration-closeout.md>) and [review](<../_logs/reflections/2026-11-11-linux-migration-closeout.md>)
- [Linux release workflow change](https://github.com/glebovski1/MiniPainterHub/pull/85)

Past approvals, budgets, ZIP availability and access grants applied to this migration only.
