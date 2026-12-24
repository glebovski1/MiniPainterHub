# Product Roadmap

Purpose: own the prioritized product feature roadmap and the durable outcome, rationale, boundaries, and delivery status for each item.

When to read: feature prioritization, product planning, roadmap status review, or before starting work on one of the listed initiatives.

Update triggers: a roadmap item changes priority or status, implementation materially changes an item's boundaries, a new initiative is accepted, or an item is removed or superseded.

Related notes: [Design index](<README.md>), [Architecture](<../20 Engineering/ARCHITECTURE.md>), and [Decisions](<../30 Process/Decisions/README.md>).

## Status

| Priority | Feature | Status |
| --- | --- | --- |
| 1 | Support Center | Implemented |
| 2 | Google and Discord authentication | Implemented |
| 3 | Hobby Projects | Implemented |
| 4 | AI Newsletter | Planned |

The December review proposed 13 improvements. See the [release and tooling priorities](#release-and-tooling-priorities) for the status of three technical issues and [proposed improvements](#proposed-improvements) for the ten earlier recommendations.

## 1. Support Center

**Intended outcome:** signed-in users can open threaded support tickets, read Admin replies, and continue or reopen a conversation from MiniPainterHub.

**Rationale:** direct feedback and issue resolution are especially valuable while the user base is small, and they reveal where registration, publishing, and account workflows need improvement.

**V1 boundaries:** authenticated users only; Admin access only; ticket categories and statuses; in-app unread state; plain-text messages. Excludes Moderators, anonymous submissions, attachments, assignment, internal notes, email, real-time notifications, and deletion.

## 2. Google and Discord Authentication

**Intended outcome:** reduce registration and sign-in friction through Google and Discord while retaining MiniPainterHub's existing account and authorization model.

**Rationale:** easier account creation can improve activation before investing in features that require a larger active community.

**Status:** implemented. Both providers default to disabled. The 22 December 2026 Azure review found Google enabled and no explicit Discord enablement override. Live sign-in still needs [release verification](../20%20Engineering/DEPLOYMENT.md#post-deploy-checks).

**V1 delivered boundaries:** Google and Discord issue the same role-bearing application session used by password accounts. New users complete username onboarding; matching email never auto-merges; linking is explicit and same-email only. Account security supports local-password setup and safe provider disconnection. The delivery includes provider-bound short-lived exchanges, Development/Test fake providers, Azure activation and rollback guidance, and automated/visual coverage. Discord guild membership, bots, provider avatars, One Tap, live activation, account deletion UI, and password recovery remain outside this version.

## 3. Hobby Projects

**Intended outcome:** combine painting diaries and army showcases into one project system with chronological progress and a curated completed view.

**Rationale:** the feature is useful to a single painter, encourages repeat posting, and creates a distinctive reason to return without splitting activity across separate diary and showcase content types.

**Status:** implemented and verified.

**V1 delivered boundaries:** single-owner projects reuse existing posts as the source of truth for images, tags, reactions, comments, recipes, and rich viewing. Each linked post belongs to at most one project; milestone labels turn diary posts into checkpoints; showcase entries are an owner-curated, manually ordered subset of image-bearing diary posts. Delivery includes metadata and lifecycle management, archive/restore, covers and fallbacks, project-aware publishing and atomic moves, public discovery/profile/post/search integration, reporting and moderation, responsive owner/public pages, deterministic fixtures, and complete relational, service, component, smoke, and visual coverage. Painting guides remain separate. Collaboration, communities, project-level social features, private/unlisted visibility, direct project uploads, duplicated media, per-image showcase selection, standalone task milestones, rosters/costs/points, AI recaps, and hard deletion remain outside this version.

## 4. AI Newsletter

**Intended outcome:** publish a useful, source-linked hobby-news digest that keeps MiniPainterHub fresh before community publishing volume is high.

**Rationale:** a restrained autonomous newsletter can seed recurring value without depending on a large contributor base.

**Initial boundaries:** begin with a weekly digest; use trusted sources, deduplication, citations, visible AI-curation disclosure, audit history, publishing limits, and an emergency unpublish control. Increase frequency only when readership supports it. Autonomous moderation is a separate future capability.

## Proposed improvements

The 2026-12-21 review used the local build, sample data and code inspection. The suggested sequence reflects engineering risk and likely value to painters. Production usage and user interviews have yet to validate the product priorities.

### Suggested sequence

1. **Protect work and account access.** All five technical priorities are complete locally. Password recovery is the next proposed account feature.
2. **Help painters find and revisit techniques.** Prioritize recipe search and saved references ahead of the AI Newsletter so existing posts and guides remain useful between painting sessions.
3. **Make project diaries easier to maintain.** Reuse paint recipes and compare progress across milestones.

### Technical improvements

| Priority | Improvement | Review finding | First delivery and verification | Effort |
| --- | --- | --- | --- | --- |
| 1 | Publish photo posts only when complete | The original save exposed a post before its photos finished uploading. | [T1 complete locally](#t1-photo-publication). Images are stored first. One save publishes the post and related records. | Medium |
| 2 | Enforce project visibility in the API | Anonymous feed and detail responses included an archived project's ID, title and status. Search omitted the project. | [T2 complete locally](#t2-project-visibility). Public posts keep their photos and omit protected project references. Owners retain management access. | Small |
| 3 | Isolate drafts by account | Both composers restored drafts left by the previous account. | [T3 complete locally](#t3-draft-isolation). Each author keeps separate drafts. A stale form cannot submit as the next account. | Small |
| 4 | Align EF Core models | The migration tooling expected 450 characters for four Identity login and token columns. The application model expected 128. | [T4 complete locally](#t4-ef-core-models). Preserve the existing 450-character mapping and check both models in the server test suite. | Small–medium |
| 5 | Unify post summaries | A deleted comment still counted in feed and search results. The public thread showed zero. Project cards already excluded deleted comments. | [T5 complete locally](#t5-public-comment-counts). Feed and search cards share a query and count only visible comments. | Medium |

### T1 photo publication

**22 December 2026 · Local revision, unpublished.** The [publication rules](../20%20Engineering/ARCHITECTURE.md#photo-publication) cover storage compatibility, cleanup and retry limits. No schema change or historical data repair was made.

- **T1.1–T1.5.** A paused upload reproduced the early public row. The revised flow keeps the database free of pending posts, preserves text-only publishing and rejects empty multipart photos. Cancellation and storage failures trigger best-effort cleanup. The composer displays the selected photos and updates the cover on reorder.
- **T1.6.** A retry after interrupted storage produces one complete post. A lost response after commit can still cause a duplicate on resubmission. Check My posts first. Durable request deduplication and cleanup of abandoned uploads remain separate follow-ups.
- **T1.7–T1.8.** The Release build passed with zero warnings and errors. All 551 non-SQL server tests, 3 LocalDB cases, 346 WebApp tests and 39 browser smoke tests passed. Server line coverage reached 82.91%. [Upload regressions](../../MiniPainterHub.Server.Tests/Controllers/PostsUploadTests.cs) and [project tests](../../MiniPainterHub.Server.Tests/Services/HobbyProjectServiceTests.cs) cover interruptions and project state. [Browser checks](../../e2e/tests/smoke.spec.js) verified preview ordering and removal, failed submission, retry and published images. Desktop and mobile preview widths were 1440 and 390 pixels. The full UI review captured 101 screens. Azure and production remain untested.

### T2 project visibility

Completed locally on 2026-12-22. Production remains unchanged.

- **T2.1–T2.2.** Reproduced the disclosure in post data. Public post responses now omit the entire project reference while either visibility restriction applies. Owners can manage the project and staff can review it through their authorized endpoints.
- **T2.3–T2.4.** Reproduced stale anonymous detail data after fixing fresh responses. Updated the API and sitemap caches and rechecked visibility when loading search results, diary and showcase entries. Cache refresh is local to one process. Other instances could retain data until expiry. See [architecture](../20%20Engineering/ARCHITECTURE.md#hobby-project-invariants).
- **T2.5–T2.6.** [API regression](../../MiniPainterHub.Server.Tests/Controllers/HobbyProjectCrossCuttingControllerTests.cs) covers feeds, details, experience, search, project routes, the sitemap, overlapping restrictions, restoration, last-post removal and unlinking. [Browser regression](../../e2e/tests/smoke.spec.js) checks a moved post and the project link and uploaded image at desktop and mobile widths. The Release build passed without warnings or errors. All 552 non-SQL server tests, 3 LocalDB tests, 346 WebApp tests and the focused Chromium project lifecycle passed. Server line coverage reached 83.08%.

### T3 draft isolation

Completed locally on 2026-12-22. Production remains unchanged.

- **T3.1–T3.3.** Reproduced private titles appearing in both composers. [Account-specific drafts](../20%20Engineering/ARCHITECTURE.md#draft-isolation) now survive sign-out and restore only for the original painter. Photo files remain in the open form.
- **T3.4.** The updated client removes both unowned v1 keys on startup without importing them. This approved cleanup permanently loses those unfinished drafts. Existing v2 drafts and unrelated keys remain intact. A tab switch that changes the account closes the stale form. The client also checks the actual outgoing bearer. Local drafts remain readable through direct browser profile access.
- **T3.5–T3.6.** The Release build passed with zero warnings or errors. All 353 WebApp tests, 552 non-SQL server tests and 3 LocalDB tests passed. Server coverage reached 83.08%. Three [Chromium scenarios](../../e2e/tests/smoke.spec.js) passed for account isolation, image preview and retry, and the project lifecycle. The two-account check covered sign-out, switching back, discard, a second tab and blocked submission after a same-tab token change. [Component tests](../../MiniPainterHub.WebApp.Tests/Pages/Posts/CreateTests.cs) cover delayed authentication and blocked draft storage. [Request tests](../../MiniPainterHub.WebApp.Tests/Services/AuthenticationTests.cs) verify mismatched or expired credentials send no create request.

### T4 EF Core models

Completed locally on 2026-12-23. The [runtime model check](../../MiniPainterHub.Server.Tests/ProgramStartupTests.cs) reproduced the mismatch while the design-time check passed. [Identity configuration](../../MiniPainterHub.Server/Infrastructure/Startup/ServiceRegistration.cs) now follows the existing SQL Server mapping for all four fields. No column was narrowed. Existing migrations and the snapshot are unchanged.

The Release build passed with zero warnings or errors. All 553 non-SQL server tests, 3 LocalDB tests and 353 WebApp tests passed. The server-local EF CLI 10.0.14 reported no pending model changes. The existing CI server suite includes the new regression. Hosted CI and the live schema were not checked.

### T5 public comment counts

Completed locally on 2026-12-23. Production remains unchanged.

- Reproduced a feed total of two after deleting one of two comments. [Public cards](../20%20Engineering/ARCHITECTURE.md#public-comment-counts) now match the visible thread total. Feed and search queries select card fields and the lead image. Comment visibility changes refresh cached responses on the writing server.
- The [API regression](../../MiniPainterHub.Server.Tests/Controllers/HobbyProjectCrossCuttingControllerTests.cs) covers author deletion, moderator hide and restore, and new comments across latest, author, following, top, search, overview, diary and showcase. Four [Chromium scenarios](../../e2e/tests/smoke.spec.js) passed on disposable LocalDB databases, covering comments and likes, search, moderation and the project lifecycle.
- The Release build passed with no warnings or errors. All 554 non-SQL server tests, 3 LocalDB tests and 353 WebApp tests passed. The pinned EF tool reported no pending model changes. Open pages need a fresh read and other instances can lag until cache expiry.

### Features and experience

| Priority | Improvement | First useful version | Example of success |
| --- | --- | --- | --- |
| 1 | Search recipes and guides | Search paint, miniature and technique fields alongside guide titles, materials and steps. Show matching excerpts and offer difficulty, technique and content filters. | Searching for “Sybarite Green” finds both the sample post that names it only in its recipe and the guide that names it in its title. The review search missed both. |
| 2 | Recover a forgotten password | Add a reset link to Login using the existing Identity and email services. | A password-only user regains access without needing to sign in to the Support Center. |
| 3 | Personal painting workbench | Save posts and guides in private collections, add personal notes and remember the last completed guide step. | A painter returns after a glaze dries and resumes at the next step from their saved guide. |
| 4 | Reuse project paint recipes | Offer **Use previous recipe** when publishing a project update. Copy paints and techniques from a chosen diary entry into editable fields. | A painter starts another squad with the same palette while preserving the original recipe and any existing draft. |
| 5 | Compare project milestones | Select two existing diary photos and show dates and milestone labels. Display them side by side on desktop and allow switching between them on mobile. | A painter can compare an early attempt at non-metallic metal with their latest work without uploading either photo again. |

## Release and tooling priorities

The [23 December merge](https://github.com/glebovski1/MiniPainterHub/pull/86) passed CI but production startup failed. The last verified production release was restored to `0cc015b`. Keep the product ranking unchanged and hold redeployment until the new Linux release checks pass.

### P0 · Linux release integrity after the EF incident

**24 December 2026 UTC · Local implementation only.** See [incident evidence and operating limits](../20%20Engineering/DEPLOYMENT.md#linux-package-integrity). This priority is separate from the earlier backup work below.

| Step | Local result | Outstanding verification |
| --- | --- | --- |
| P0.1 ZIP timestamps | Commit time with two-second precision and collision checks | Verify the next sealed CI artifact |
| P0.2 Boot the sealed ZIP | Isolated SQL, readiness, API and Chromium gate implemented. Windows control passed | Boot the actual Linux ZIP on Linux |
| P0.3 Incremental upgrade and rollback | Windows model passed for the recovered ZIP and synthetic expiry case | Run native rsync on Linux |
| P0.4 Deployed file integrity | Both offline archives and stale-file rejection tested | Confirm SCM access, format and transfer allowance |
| P0.5 Hosted verification | Three consecutive healthy results and hosted checks required in both directions | Exercise the approved workflow with a confirmed recovery path |
| P0.6 Documentation | Deployment and recovery procedures updated. 47 local packaging, integrity, recovery, retention and download tests passed | Record Linux and live evidence separately |
| P0.7 Rehearsal and release | **On hold** | Confirm costs and permissions, pass CI, verify recovery and obtain production approval |

### P0 · Restore a verified rollback package before the next deployment

**Historical backup work, 22–23 December 2026.** The original GitHub artifact expired. The revised recovery workflow reached master. Check [release readiness](../20%20Engineering/DEPLOYMENT.md#rollback) before deploying. Use the [recovery runbook](<../20 Engineering/Recovery Runbook.md>) during an incident.

- **P0.1 complete.** The original ZIP and manifest were recovered, stored privately in Azure and verified by download, including all 599 file hashes.
- **P0.2 and P0.3 superseded.** The local Blob download and upload workflow was never published. Keep the [existing archive](../20%20Engineering/DEPLOYMENT.md#release-archive) and its protection. No new storage grant is required.
- **P0.4 complete.** Azure confirmed the [reversible `releaseprotection` hold](../20%20Engineering/DEPLOYMENT.md#release-retention) on the release container alone. It protects all archived packages, including failed candidates. The local workflow records the two most recent distinct healthy Linux releases.
- **P0.5 complete.** The [live Azure rehearsal](../20%20Engineering/DEPLOYMENT.md#isolated-rollback-rehearsal) on December 22, 2026 restored the pinned binary and readiness HTTP 200 after an induced HTTP 503 without downloading GitHub artifacts. Both negative verification checks passed. Temporary Azure grants and test resources were removed.
- **P0.6 published.** [Deploy](../../.github/workflows/deploy.yml) uses the verified GitHub rollback package when available. After expiry, manual dispatch requires acknowledgement, the existing production approval and a recent App Service backup. The 23 December run exercised the manual fallback checks.
- **P0.7 complete.** The [recovery runbook](<../20 Engineering/Recovery Runbook.md>) covers application rollback, SQL point-in-time recovery, deleted or overwritten images, recovery costs and limits.
- **P0.8 complete locally.** The [validation record](../20%20Engineering/DEPLOYMENT.md#local-recovery-validation) covers the Release build, automated tests, simulated failure paths and recovered ZIP. The [remaining risks](../20%20Engineering/Recovery%20Runbook.md#remaining-risks) include untested SCM verification and snapshot restore, downtime, data loss and possible recovery charges.

### P1 · Verify Linux production settings before the next release

**Closed locally on 22 December 2026.** Azure already had the Linux host list and shared key configuration. No production deployment, Azure setting change or permission grant was needed for the local work.

- **P1.1–P1.2 complete.** [Production defaults](../../MiniPainterHub.Server/appsettings.Production.json) now match the Linux hosts and omit the Windows key path. Linux Production requires shared Azure Blob keys with Key Vault protection and stops on missing configuration.
- **P1.3 complete.** Direct and forwarded hosts share the allowlist. The one-hop proxy trust policy remains unchanged.
- **P1.4 complete locally.** The Release build passed. All 541 non-SQL Server and 345 WebApp tests passed with 82.97% server coverage. The isolated Linux rehearsal passed 30 focused cases, including cookie continuity across a test host restart.
- **P1.5 complete.** The [Linux release checks](../20%20Engineering/DEPLOYMENT.md#linux-release-checks) record the evidence and remaining risks. Verify the real proxy path, key access, protected cookies and external sign-in during the next approved release.

### P2 · Align EF tooling before the next migration

**Closed locally on 22 December 2026.** The [server tool manifest](../../MiniPainterHub.Server/.config/dotnet-tools.json) and [EF Core packages](../../Directory.Packages.props) now agree on 10.0.14.

- **P2.1–P2.3 complete locally.** The [developer and CI check](../30%20Process/CONTRIBUTING.md#ef-tooling-check) restores the server-local tool, verifies its version and checks for pending design-time changes.
- **P2.4 validated locally.** The check passed without a global tool and rejected a stale manifest. All 886 regression tests passed. SQL generation covered 22 migrations without applying them. See [validation results and limits](../20%20Engineering/DOTNET_10_UPGRADE.md#p2-local-validation).
- **P2.5 complete.** The [upgrade procedure](../20%20Engineering/DOTNET_10_UPGRADE.md#ef-tooling-upgrades) records the remaining hosted CI and SQL Server checks. The [Identity column-length mismatch](#technical-improvements) remains a separate technical improvement.
