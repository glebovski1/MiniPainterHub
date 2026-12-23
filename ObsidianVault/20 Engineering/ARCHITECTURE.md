# MiniPainterHub Architecture

Use this note to trace a request from the browser to storage and to check domain rules before changing a contract. Update it when startup, API boundaries, persistence or a major client workflow changes. Use the [source map](<../10 Project/project_structure.txt>) for folders, [Deployment](DEPLOYMENT.md) for hosted settings and [contributor checks](<../30 Process/CONTRIBUTING.md>) for validation.

## 1) Solution overview

[MiniPainterHub.sln](../../MiniPainterHub.sln) includes the ASP.NET Core host, Blazor WebAssembly client, shared contracts, two test projects and the NBomber load harness. All target .NET 10.

Interactive requests flow from the Blazor client through an HTTP controller and domain services to EF Core and SQL Server. SignalR delivers chat updates. Public page requests can receive HTML metadata and a content snapshot before Blazor starts.

Jump to [startup](#startup-and-request-order), [accounts](#authentication-and-authorization), [project rules](#hobby-project-invariants), [API map](#4-api-map), [media](#5-image-processing-and-storage), [client](#7-client-architecture) or [verification](#8-verification-boundaries).

## 2) Backend composition

### Startup and request order

[Program.cs](../../MiniPainterHub.Server/Program.cs) initializes the raster policy, creates the host and loads `appsettings.Local.json` followed by `appsettings.Local.{Environment}.json` after the default configuration sources. Those files can override environment variables. Publishing excludes local settings. Explicit development commands run before normal startup and then exit.

The [startup files](../../MiniPainterHub.Server/Infrastructure/Startup/) divide responsibility as follows.

| File | Responsibility |
| --- | --- |
| `ServiceRegistration.cs` | Hosted configuration validation, EF, Identity, authentication, traffic limits, media and domain services |
| `ApplicationStartup.cs` and `DatabaseStartup.cs` | Database target, migration checks, local schema recovery and seeding |
| `DevelopmentCommands.cs` | Development-only demo reset and avatar generation. Read the [reset warning](../10%20Project/README.md#demo-data) first. |
| `StaticAssetPipeline.cs` | Boot manifest, cache and response headers, production debug-symbol blocking |
| `HealthEndpoints.cs` | `/healthz` and `/healthz/live` for liveness. `/healthz/ready` checks database connectivity, migrations, image storage and hosted settings. |
| `PublicSeoEndpoints.cs` | Canonical redirect, robots, sitemap and GET/HEAD fallback using `PublicSeoDocumentService` and `PublicSeoShellRenderer` |

[HttpPipeline.cs](../../MiniPainterHub.Server/Infrastructure/Startup/HttpPipeline.cs) configures these stages in order.

1. Optional forwarded headers, then Development Swagger and WASM debugging or HSTS elsewhere.
2. Exception handling, HTTPS and canonical redirects, compression and static asset header policy.
3. Routing, database metrics, authentication, rate limiting, site activity and maintenance checks.
4. Boot manifest, Blazor assets, local images where applicable and static files.
5. Authorization and output caching, then controllers, `/hubs/chat`, health checks, the conditional test reset and public SEO endpoints.

### Environment boundaries

- Development and Lighthouse use local images and `DataSeeder.SeedAsync`. Relational startup applies migrations. A duplicate `AspNetRoles` schema error can trigger database recreation when `Database:RecreateOnSchemaConflict` is enabled (default). Linux local tooling uses EF InMemory when the connection targets LocalDB. This fallback provides neither persistence across restarts nor SQL migration coverage.
- Hosted environments validate required configuration and use Azure Blob Storage for media. Production startup blocks pending migrations by default, then runs `SeedAdminAsync` when schema checks succeed. Operators apply schema changes separately from the deploy workflow. `Database:AutoMigrateOnStartup` is an emergency single-instance override.

### Services and feature boundaries

[Services](../../MiniPainterHub.Server/Services/) own business rules, permissions and persistence. [Features](../../MiniPainterHub.Server/Features/) groups conversation keys, upload validation, pagination, post mapping and image attachment, SEO and tag normalization. See [service registration](../../MiniPainterHub.Server/Infrastructure/Startup/ServiceRegistration.cs) for actual lifetimes. Most domain services are scoped. The site activity tracker, maintenance bypass, chat notifier and upload limiter are singletons.

Hobby Project responsibilities stay behind two interfaces:
- `IHobbyProjectService` owns public and owner projections, metadata and status changes, archive/restore, existing-post linking and confirmed moves, milestone changes, showcase ordering, cover selection, and project limits.
- `IHobbyProjectPostLinker` checks the owner, project eligibility, entry limit and milestone before photo processing. Linking checks them again after storage. The entry and any reopening of a completed project are saved with the post.

`IImageProcessor` creates variants. `IImageService` and `IImageStore` resolve to the same local or Azure implementation. `IUploadConcurrencyLimiter` limits simultaneous processing by user/IP and globally.

Traffic shaping:
- `TrafficShapingOptions` configures fixed-window rate limits for auth, email registration/resend, search, write, upload, and realtime handshake traffic.
- Rate-limited endpoints return HTTP `429` with `ProblemDetails` and `Retry-After` when the runtime exposes a retry value.
- Auth uses both the auth rate-limit policy and Identity lockout (`5` failed attempts for `15` minutes by default).

Database load controls:
- `DatabasePerformanceOptions` configures command count and duration warnings. `DatabasePerformance:PublicCacheSeconds` defaults to 10 seconds and is clamped to 1–60 at registration.
- The EF command interceptor records counts and elapsed database time without logging SQL text or parameters; request middleware emits histograms and a structured warning only when configured thresholds are crossed.
- Explicit public search, post, project-list, guide, and news reads use a query-varying output-cache policy. The default ASP.NET output-cache policy excludes authenticated, non-GET/HEAD, non-200, and cookie-setting responses.
- Project list and project search queries page scalar fields in SQL before loading a bounded set of cover candidates. Search overview uses bounded result queries without pagination counts.

### Authentication and authorization

Authentication model:
- ASP.NET Core Identity (`ApplicationUser`) backed by `AppDbContext`.
- JWT bearer authentication (`AddAuthentication().AddJwtBearer(...)`).
- `IJwtTokenIssuer` issues the same kind of role-bearing JWT after password or external authentication.
- Google and Discord use explicit ASP.NET Core external-provider challenges while JWT bearer remains the default API authentication and challenge scheme. Discord uses the built-in generic OAuth handler with only `identify` and `email` scopes.
- Provider identities are stored through Identity's `AspNetUserLogins`; the provider subject is the durable key and verified email is used only for collision detection and explicit same-account linking.
- The OAuth callback creates a short-lived, hashed, single-use `ExternalAuthExchange`. Its raw handle is held only in an HttpOnly cookie and is exchanged by the SPA for the ordinary application JWT.
- New external-provider users choose a MiniPainterHub username before atomic user/profile/login creation. Matching email never auto-merges accounts; an authenticated user must explicitly connect each provider with the same verified email.
- Authenticated account security supports adding a password and disconnecting Google or Discord only when another sign-in method remains.
- With email confirmation enabled, new password registrations persist as unconfirmed Identity users and receive a 24-hour, URL-safe confirmation token. Password login remains generic and unavailable until Identity reports the email confirmed.
- `IEmailConfirmationService` owns token generation, safe return paths, confirmation, and privacy-safe resend behavior. `IAccountEmailSender` is implemented by Azure Communication Services Email in hosted environments, a link logger in local tooling, and an in-memory sender in integration tests.
- Google and Discord registrations and explicit same-email links set `EmailConfirmed`; the one-way `GrandfatherExistingEmailConfirmations` migration marks pre-feature accounts confirmed so rollout does not lock them out.

Authorization model:
- Read class and action attributes together. Domain writes require authorization and service-side permission checks. Public entry points include sign-in, registration, email confirmation and rate-limited client performance reporting.
- User identity is read from claims (`ClaimTypes.NameIdentifier` or helper methods in `Server/Identity`).

[DataProtectionConfiguration](../../MiniPainterHub.Server/Infrastructure/Security/DataProtectionConfiguration.cs) uses the `MiniPainterHub` application name. It defaults to filesystem keys. The shared Azure Blob provider requires a private key-ring blob and a versionless Key Vault wrapping key. Invalid shared configuration fails without fallback. See [Deployment](DEPLOYMENT.md) for key continuity and hosting overrides.

## 3) Data model and persistence

[AppDbContext](../../MiniPainterHub.Server/Data/AppDbContext.cs) extends `IdentityDbContext<ApplicationUser>` and defines the entity sets, foreign keys and indexes. Check [migrations](../../MiniPainterHub.Server/Migrations/) for schema history and [the design-time factory](../../MiniPainterHub.Server/Data/AppDbContextFactory.cs) when comparing EF tooling with runtime registration.

### Relationships and constraints

- `ImageAuthorMark` and `CommentImageMark` represent author and comment annotations for the viewer.
- `AdminSiteControl` persists site controls. `ModerationAuditLog` records moderation actions.

[Identity registration](../../MiniPainterHub.Server/Infrastructure/Startup/ServiceRegistration.cs) sets `Stores.MaxLengthForKeys = 0` to use the SQL Server convention for login and token keys. [AddAdminModeration](../../MiniPainterHub.Server/Migrations/20260304031712_AddAdminModeration.cs) widened `AspNetUserLogins.LoginProvider`, `ProviderKey` and `AspNetUserTokens.LoginProvider`, `Name` to `nvarchar(450)`. The [startup regression](../../MiniPainterHub.Server.Tests/ProgramStartupTests.cs) compares both the application-configured SQL Server model and the design-time model against the migration snapshot without connecting to SQL Server. This checks model consistency only. Verify deployed schema and stored values separately before considering narrower keys.

Entity relationships (configured in `OnModelCreating`):
- `Profile` one-to-one with `ApplicationUser` (shared PK/FK `UserId`).
- `Post` -> `ApplicationUser` (creator) with `DeleteBehavior.Restrict`.
- `Post` stores optional recipe metadata. Details include `MiniatureName`, `PaintsUsed`, `Techniques`, `Difficulty` and `TimeSpent`. Cards receive only miniature name, techniques and difficulty from that set.
- `PostImage` -> `Post` with cascade delete.
- `PaintingGuide` -> `ApplicationUser` (creator) with restrict delete; `PaintingGuideStep` -> `PaintingGuide` with cascade delete and a unique guide/order pair.
- `NewsAnnouncement` -> `ApplicationUser` (admin author) with restrict delete.
- `Tag` <-> `Post` through `PostTag` join table.
- `Comment` -> `Post` with cascade delete; `Comment` -> `Author` with restrict delete.
- `Like` -> `Post` with cascade delete; `Like` -> `User` with restrict delete.
- `ContentReport` stores moderation queue state for posts, comments, users and hobby projects.
- `Follow` models the social graph between `ApplicationUser` rows.
- `Conversation`/`ConversationParticipant`/`DirectMessage` model direct messaging.
- `SupportTicket` -> `ApplicationUser` (requester) with restrict delete; `SupportTicketMessage` -> `SupportTicket` with cascade delete and -> `ApplicationUser` (author) with restrict delete.
- Support tickets store category, workflow status, activity/resolution timestamps, last staff reply, and requester read time. Messages preserve whether the author was acting as support staff so historical presentation does not depend on current roles.
- `ExternalAuthExchange` stores only the hashed handoff handle plus provider identity metadata, purpose, safe return path, expiry, and consumption state. Exchanges expire after ten minutes and are consumed atomically to prevent replay.
- `HobbyProject` -> `ApplicationUser` (owner), optional moderation actor, and optional cover `Post`, all with restricted deletion. Project metadata stores kind, status, optional game/faction/goal/start date, activity/completion/archive timestamps, and moderation visibility.
- `HobbyProjectEntry` links one existing `Post` to one project with an optional milestone label and nullable showcase order. Project maintenance deletion may cascade entries, while post deletion is restricted; ordinary post removal remains soft deletion and disappears from project projections.
- Unique indexes enforce one project membership per post and one non-null showcase order per project. Owner/activity, public visibility/status/kind, diary, and reverse-post indexes support project dashboards and discovery.
- Normalized non-null user email is uniquely indexed. Migration fails on existing duplicates rather than merging or deleting accounts.
- `Like` has a database-level unique index on `(PostId, UserId)`; service code treats duplicate insert races as an already-liked outcome.
- Direct one-to-one conversations store a deterministic `DirectConversationKey` with a filtered unique index. The key is generated from the sorted participant IDs so reverse-order conversation creation resolves to the same thread.
- Stable pagination and lookup indexes cover post activity `(IsDeleted, CreatedUtc, Id)`, owner post activity, visible post comments, direct-message ID cursors, and direct-message timestamps. Ordering includes the row ID as a deterministic tie-breaker.
- Direct-message sends load only the tracked sender membership, conversation row, participant count, peer ID, and sender presentation fields; they never materialize message history and return the inserted DTO without a read-back query.

### Hobby project invariants

See [shared project contracts](../../MiniPainterHub.Common/DTOs/HobbyProjectContracts.cs) for limits and [HobbyProjectService](../../MiniPainterHub.Server/Services/HobbyProjectService.cs) for lifecycle rules.

- Project text is trimmed plain text. Titles are limited to 140 characters, descriptions to 4,000, game system and faction/theme to 120 each, goals to 240, and milestone labels to 140. The client renders these values as text rather than trusted markup.
- Project kinds are `Miniature`, `Unit`, `Army`, `Warband`, `Terrain`, `Diorama`, and `Other`; lifecycle statuses are `Planning`, `InProgress`, `OnHold`, and `Completed`.
- An owner may have at most 50 projects. A project may link at most 250 posts and curate at most 24 showcase entries. One post may belong to only one project.
- Public project endpoints require an unarchived, moderation-visible project with at least one visible linked post. Empty projects remain owner-only setup records. Owner reads include empty, archived, and moderation-hidden records.
- Public post responses omit the entire project reference when either archive or moderation protection applies, even for an owner reading a feed. The [post mapper](../../MiniPainterHub.Server/Features/Posts/PostDtoMapper.cs) uses the linked visible post as proof of progress. Search also checks eligibility when loading the final results. Owner management and staff preview retain protected metadata.
- [AppDbContext](../../MiniPainterHub.Server/Data/AppDbContext.cs) advances a [local revision](../../MiniPainterHub.Server/Data/ProjectVisibilityRevision.cs) after successful tracked project or membership writes and post deletion or restoration. [Cached post, project-list and search responses](../../MiniPainterHub.Server/Infrastructure/Startup/ServiceRegistration.cs) vary by that revision. The [sitemap](../../MiniPainterHub.Server/Features/Seo/PublicSeoDocumentService.cs) checks the revision saved with the XML. A late response from an older revision cannot satisfy a new read.
- This refresh applies within one server process. Other instances and direct database writes can leave cached responses until expiry (10 seconds by default for APIs, 15 minutes for sitemap XML). Before scaling out, coordinate invalidation or bypass these caches for visibility-sensitive data. Already delivered pages and in-flight requests can still show earlier information.
- Diary order is post creation time descending and then post ID descending. Showcase order is the owner's explicit ascending order. Showcase entries must be visible linked posts with at least one image; the leading existing post image is used without copying media.
- A cover must be an image-bearing linked post. Read projections fall back from the selected cover to the first visible showcase entry, then the newest visible diary image; the WebApp supplies the standard placeholder when no image remains.
- Completion requires a visible image-bearing showcase entry and records `CompletedUtc`. Linking or moving a diary post into a completed project reopens it as `InProgress`; milestone, showcase-order, and cover changes do not reopen it. Removing the final showcase entry from a completed project is rejected until the owner changes status.
- Confirmed moves are atomic between projects owned by the same user. They clear an old cover and showcase placement when applicable, update both projects' activity times, and never copy or delete the post.
- Archiving is reversible and never changes linked posts. Archived projects must be restored before metadata, status, milestone, showcase, cover, or link changes, while unlink remains available for cleanup. Hiding a project does not hide its posts; hiding a post excludes it from diary/showcase/cover projections without silently changing project status. Owners see a curation warning when moderation removes the final visible showcase item from a completed project.
- Suspended users cannot create, edit, restore, link, move, curate, change cover/status, or publish a project-aware post; archive and unlink remain available for cleanup. The `new-posts` site control pauses project creation, restore, linking, moves, and project-aware publishing while leaving metadata, milestone, status, showcase, and cover maintenance available. Every project mutation uses the existing write rate-limit policy.
- Anonymous project detail, diary and showcase reads require public eligibility. Owner mutations use ownership-isolated lookups so another user receives `404`; malformed data returns `400`, while duplicate membership, limits, and invalid lifecycle changes return `409`.
- Authenticated non-owners can report a public project through the existing report queue, with self-report and duplicate-open-report protection. Project preview/hide/restore endpoints remain limited to Moderator/Admin roles and write the same audit trail as other moderation targets.
- Projects reuse post comments, likes, images, tags, recipes, and rich viewing. They do not emit separate following-feed events, and there is no project-level engagement or duplicated publishing stack.

Soft-delete behavior:
- `Post.IsDeleted` and `Comment.IsDeleted` are used by services to hide deleted records.
- `DeleteAsync` in post/comment services marks records deleted instead of physical removal.
- Post deletion also best-effort removes image artifacts when the post image row contains local/blob storage metadata.
- Moderation adds `ModeratedByUserId`, `ModeratedUtc`, and `ModerationReason` to preserve audit context.

## 4) API map

Use [controller attributes](../../MiniPainterHub.Server/Controllers/) for HTTP verbs, concrete route templates, authorization and cache policies. Development exposes Swagger at `/swagger`. Shared requests and responses live in [Common DTOs](../../MiniPainterHub.Common/DTOs/). All paths in this table are relative to `/api`.

| Area | Routes and behavior |
| --- | --- |
| Accounts | `auth` covers registration, login, email confirmation/resend, maintenance bypass, provider discovery, external exchange, onboarding and linked sign-in methods. Middleware handles `/signin-google` and `/signin-discord` outside the API prefix. |
| Posts | `posts` lists and creates posts. `top` and `by-user/{userId}` provide filtered reads. `{id}/experience` combines details, rich viewer and initial like state. `{id}/viewer` is also available separately. `with-image` accepts multipart data. |
| Engagement and images | `posts/{postId}/comments`, `comments/{id}` and `posts/{postId}/likes` handle discussion and reactions. `comments/{commentId}/mark`, `posts/{postId}/images/{imageId}/author-marks` and `author-marks/{markId}` manage annotations. `images/preview` and `images/thumbnail` serve local image variants. |
| Projects | `projects` exposes public lists, detail, diary and showcase. Owner actions include `mine`, available posts, link/move/unlink, milestone, status, archive/restore, cover and full ordered showcase replacement. |
| Search | `search/overview`, `search/posts`, `search/projects`, `search/users` and `search/tags`. [SearchService](../../MiniPainterHub.Server/Services/SearchService.cs) matches post titles, text and tags. Recipe fields and guides remain outside global search. |
| Learning and news | `guides` supports public reads and signed-in creation including `with-step-photos`. `news` exposes public announcements and Admin creation. |
| Social | `profiles` includes current-user details and avatar upload/removal. `follows` and `feed/following` manage the social graph and feed. `conversations` supports direct threads, messages and read status. |
| Support | `support/tickets` provides requester history, replies and unread/read state. `admin/support/tickets` provides Admin inspection, replies and status changes. |
| Trust and operations | `reports` accepts reports and supports staff review. `moderation` covers previews, hide/restore, audit, user lookup and suspension. `admin/inbox`, `admin/dashboard` and `admin/controls` serve staff tools. `client-performance` accepts bounded metric batches. |

### Public comment counts

The [shared card query](../../MiniPainterHub.Server/Features/Posts/PostDtoMapper.cs) selects summary fields, tags and lead-image URLs for the latest, author, following and top lists and both post search views. It counts only comments where `IsDeleted` is false. [Project cards](../../MiniPainterHub.Server/Services/HobbyProjectService.cs) apply the same rule. Compare cards with the [public thread](../../MiniPainterHub.Server/Services/CommentService.cs) total across all pages. Staff filters can intentionally include hidden rows.

After a successful tracked comment insertion, deletion or visibility change, [AppDbContext](../../MiniPainterHub.Server/Data/AppDbContext.cs) advances the local comment revision used by [output caching](../../MiniPainterHub.Server/Infrastructure/Startup/ServiceRegistration.cs). This leaves the sitemap revision alone. Open pages need a fresh read. Other processes or writes outside EF can leave anonymous results stale until cache expiry (10 seconds by default).

## 5) Image processing and storage

[PostsController](../../MiniPainterHub.Server/Controllers/PostsController.cs) accepts multipart `CreateImagePostDto` at `/api/posts/with-image`. This path requires at least one photo and rejects zero-byte files. Intentional text posts use the JSON endpoint at `/api/posts`.

### Photo publication

1. The [composer](../../MiniPainterHub.WebApp/Pages/Posts/Create.razor) uses [browser object URLs](../../MiniPainterHub.WebApp/wwwroot/JSHelpers/domHelpers.js) for the queue, cover and image order. It releases them on removal, replacement or disposal. A failed submission retains selected files in the open composer. Restoring a browser draft after a reload requires reselecting photos.
2. [PostService](../../MiniPainterHub.Server/Services/PostService.cs) checks permission and project eligibility. [PostImageAttachmentService](../../MiniPainterHub.Server/Features/Posts/PostImageAttachmentService.cs) records storage targets before writes and stores all photos in selection order. There is no public post or diary entry while storage is in progress.
3. After storage, the service checks author and project eligibility again. One EF save publishes the post, ordered image references, tags and optional project changes together. Cancellation stops publication up to the final save. Once started, that save can finish even if the browser disconnects.

**Storage compatibility.** For new processed images, `PostImage.ImageStorageKey` holds the upload folder GUID and `StoredImageId` identifies the variants within it. Older processed rows use a folder derived from the numeric post ID. The legacy upload path records literal file and thumbnail keys. Preserve these distinctions when deleting images or restoring files. No existing files need to move.

**Failure and retry.** Cleanup attempts each staged target independently. After a publication error the service checks for a committed image key before deleting files. If that check fails, it keeps the files and logs the uncertainty. A crash or failed cleanup can leave unreferenced objects. Verify database references before any manual removal. Storage and SQL do not share a transaction.

A retry after a confirmed failed upload can publish one complete post. If a response was lost after commit, check **My posts** before resubmitting. The browser blocks concurrent submissions in one composer, but a new request can still create a duplicate. Durable deduplication would require a stable request ID scoped to the author, a uniqueness guarantee and a way to return the existing post. Review that schema change separately. Never infer that a historical post is broken solely because it has no images.

### Image formats and limits

- [PostImageUploadRules](../../MiniPainterHub.Common/DTOs/PostImageUploadRules.cs) and [server validation](../../MiniPainterHub.Server/Features/Media/PostImageUploadValidator.cs) bound file count, MIME types and total bytes. Request and form limits also apply. The processing path rejects legacy thumbnails. The legacy direct path rejects path-like names and generates storage keys.
- [ImageProcessor](../../MiniPainterHub.Server/Services/Images/ImageProcessor.cs) generates max, preview and thumbnail variants and an optional re-encoded original. `IImageStore` persists them. Images are auto-oriented and stripped of metadata. Animated GIF/WebP inputs retain animation in WebP output. JPEG uses the first displayed frame.
- [RasterImageDecoder](../../MiniPainterHub.Server/Imaging/RasterImageDecoder.cs) checks JPEG, PNG, WebP, GIF, BMP or TIFF signatures and dimensions before full decode. [Defaults](../../MiniPainterHub.Server/Options/ImagesOptions.cs) allow 8,000 pixels per side and 50 megapixels across frames. The required [native policy](../../MiniPainterHub.Server/Imaging/policy.xml) limits sequences to 128 frames, memory and map to 256 MiB each and disk to 512 MiB. It disables external delegates and filters. The `XC` generator supports seed images.
- [Guide photo rules](../../MiniPainterHub.Common/DTOs/GuidePhotoUploadRules.cs) apply to ordered steps with optional color notes, technique notes and photos. Multipart uploads pair photos with step indexes and enforce size, dimension and concurrency limits.
- [ProfileService](../../MiniPainterHub.Server/Services/ProfileService.cs) validates avatar size, content type and raster dimensions, then stores a metadata-stripped JPEG within 512 × 512 at quality 85 via `IImageService`.

See [package requirements](DEPLOYMENT.md#package-contents-and-hosted-verification) for Magick.NET native dependencies.

## 6) Error handling

[Service registration](../../MiniPainterHub.Server/Infrastructure/Startup/ServiceRegistration.cs) adds ProblemDetails and registers `ValidationExceptionHandler` before `GlobalExceptionHandler`. [Error handlers](../../MiniPainterHub.Server/ErrorHandling/) map exceptions such as `NotFoundException` and `DomainValidationException` to HTTP responses.

## 7) Client architecture

[Client startup](../../MiniPainterHub.WebApp/Program.cs) registers authentication state and typed services. [ApiClient](../../MiniPainterHub.WebApp/Services/Http/ApiClient.cs) handles errors, notifications and bearer tokens when the caller has supplied no authorization header. [LocalStorageTokenStore](../../MiniPainterHub.WebApp/Services/Auth/LocalStorageTokenStore.cs) uses `authToken`. Sign-out clears that key. Signing out leaves each author’s saved drafts in that browser profile.

### Draft isolation

- [DraftComposerBase](../../MiniPainterHub.WebApp/Shared/DraftComposerBase.cs) waits for the authenticated name identifier when a form opens. It keeps that author fixed and checks the current account before loading, saving, clearing or submitting. The [post](../../MiniPainterHub.WebApp/Pages/Posts/Create.razor) and [project](../../MiniPainterHub.WebApp/Pages/Projects/CreateProject.razor) keys are `minipainterhub.createPostDraft.v2.{userId}` and `minipainterhub.hobbyProjectDraft.v2.{userId}`. There is no anonymous fallback.
- On startup, [domHelpers.js](../../MiniPainterHub.WebApp/wwwroot/JSHelpers/domHelpers.js) removes only `minipainterhub.createPostDraft.v1` and `minipainterhub.hobbyProjectDraft.v1`. Both lack ownership. Their contents are permanently discarded without import when removal succeeds. If storage is blocked, legacy data remains unread by the composers.
- An authentication change closes the old form. Other tabs respond to a token change or storage clear. Returning from the browser back/forward cache also closes the form. Before sending text, photos or a project, the API client checks the actual bearer against the original author via [JwtAuthenticationStateProvider](../../MiniPainterHub.WebApp/Services/JwtAuthenticationStateProvider.cs). The server still validates the token. An already sent request can finish under its original author.
- Successful publication or discard clears the active author’s corresponding draft. Failed requests preserve the open form. Draft storage is best effort. Quota or access errors can prevent saving or clearing. Sign-in itself requires access to the token. Photos must be selected again after leaving the form.
- Browser storage is readable to anyone with direct access to the profile or same-origin scripts. Use separate browser profiles on shared devices. There is no synchronization or recovery after clearing site data. Two tabs editing the same author’s draft can overwrite each other.

### Account and content routes

See [Pages](../../MiniPainterHub.WebApp/Pages/) for route templates and access attributes.

- Login and registration display external providers enabled by the server. Password registration supports confirmation and delivery recovery via `/confirm-email` and `/resend-confirmation`. The external callback exchanges the cookie, handles cancellation and errors, and keeps pending onboarding in scoped WASM memory. Successful flows share token acceptance and validate local return paths.
- `/account/sign-in-methods` manages linking, password setup and guarded disconnection. Public privacy and terms pages use the configured support address.
- `/guides` lists illustrated walkthroughs. Signed-in painters can publish at `/guides/new`. `/news` lists announcements written by Admin users at `/admin/news/new`.
- `/support` provides signed-in ticket history, creation, unread acknowledgement, replies and reopening. `/admin/support` provides filtering, inspection, replies and resolution.

### Hobby projects

- `/projects` (`ProjectList.razor`) provides public search/filter discovery, while `/projects/mine` (`MyProjects.razor`) separates the owner's setup, active, completed, on-hold, archived, and moderation-hidden records.
- `/projects/new` (`CreateProject.razor`) persists its draft locally until successful creation or explicit discard. `/projects/{id}?view=diary|showcase` (`ProjectDetails.razor`) keeps the accessible view selection in the URL; non-completed projects default to Diary, while completed projects default to Showcase when a visible showcase remains.
- `/projects/{id}/edit` (`EditProject.razor`) covers metadata/status lifecycle, existing-post linking and confirmed moves, milestone editing, cover selection, explicit move-up/move-down showcase ordering, completion requirements, and archive/restore.
- Existing post cards/details expose a compact public project reference, while the post composer can publish directly into an owned project and persist project/milestone draft state.
- `/posts/new?projectId={id}` overrides an older draft project selection, requires an explicit replacement or `No project` choice if the requested project is unavailable, and returns a successful project-aware publish to the new diary entry.
- Public profiles show up to three recent projects, global search includes overview and dedicated project results, and project reports/moderation reuse the existing safety workflows.

### Administration

Admin navigation is defined by [UserPanelContent](../../MiniPainterHub.WebApp/Shared/UserPanelContent.razor). Check the [Admin pages](../../MiniPainterHub.WebApp/Pages/Admin/) and server authorization together.

- Moderator and Admin can use the inbox (`/admin` or `/admin/inbox`), dashboard and audit log. Separate moderation and reports pages remain routable.
- Admin alone can use support, controls, news creation and the suspensions page.

### Search, post details and reporting

- Global nav search routes into `Pages/Search.razor`.
- [Post details](../../MiniPainterHub.WebApp/Pages/Posts/PostDetails.razor.cs) prefer the consolidated experience endpoint and retain the legacy post/viewer calls only as a compatibility fallback. The initial like state is passed into `LikeButton`, avoiding its former third bootstrap request.
- Composer tag suggestions wait 300 ms and cancel superseded HTTP/EF work, so fast typing does not leave obsolete searches running on the server.
- Post cards/details render technique tags through `Shared/TagBadgeList.razor`.
- Posts, comments, public profiles, and hobby projects expose inline reporting through `Shared/ReportAction.razor`.

## 8) Verification boundaries

- [Contributor checks](<../30 Process/CONTRIBUTING.md>) cover build, server, component, SQL, load and coverage commands. Keep EF InMemory fixtures relationally plausible. Use SQL Server for migrations, indexes and provider-specific queries.
- [Browser setup](../../e2e/README.md) explains local reset isolation and hosted checks. [UI quality](<../30 Process/UI_QUALITY_PLAYBOOK.md>) owns screenshot scope and review.
- [CI](../../.github/workflows/ci.yml) separates SQL Server tests from other server tests. PR browser smoke uses a loopback SQL Server. A default local Linux run with InMemory cannot prove SQL behavior.
- [Deployment](DEPLOYMENT.md) owns package validation, readiness and recovery. A successful hosted read check does not exercise OAuth callbacks, uploads, email delivery or cross-host key continuity.
