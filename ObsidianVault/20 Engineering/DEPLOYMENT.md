# Deployment

Use this note for releases, rollback checks and hosted configuration. For an incident, start with the [recovery runbook](<Recovery Runbook.md>). Update this note when [CI](../../.github/workflows/ci.yml), [Deploy](../../.github/workflows/deploy.yml), the target host, deployment identity or startup requirements change.

The deployment target is `rollandpaint-prod-ca` on Linux App Service in Canada Central. The November closeout recorded tier B1 and origin `rollandpaint-prod-ca.azurewebsites.net`. Cloudflare fronts [rollandpaint.com](https://rollandpaint.com/). Check [public readiness](https://rollandpaint.com/healthz/ready) through that host. The [November 2026 cutover](<Linux Migration Preplan.md>) retired Windows hosting.

**Release hold, 24 December 2026 UTC.** The 23 December deployment of `75938e0` failed at EF initialization. The operator restored `0cc015b` and all three hosted checks passed. The integrity changes below are local. Do not retry the failed ZIP. Confirm the workflow revision, Linux rehearsal, cost limits and [rollback](#rollback) before another approval.

## Production CI/CD path

The [release resolver](../../tools/cloud/resolve_release_run.py) accepts a successful push CI run for the current `master` revision. The workflow runs when the repository variable `LINUX_PRODUCTION_ENABLED=true` and uses the protected GitHub `production` environment. Keep the required production reviewer.

CI retains the sealed Linux ZIP and manifest for 30 days from upload. Deploy verifies the candidate and prepares a [recovery path](#rollback) before changing App Service. The local workflow advances `production-last-good` only after upload, file verification, three consecutive healthy responses and hosted smoke tests. Schema changes require separate review.

## Linux package integrity

The [failed deployment](https://github.com/glebovski1/MiniPainterHub/actions/runs/51432958535) could not load EF Core Abstractions 10.0.16. Both 10.0.14 and 10.0.16 DLLs were 34,616 bytes with the same 1980 ZIP timestamp. The candidate matched NuGet. A size and time comparison predicted 241 transfers and 16 missed changes, exactly matching the logged transfer count. A mixed installation is likely. The failed server copy was unavailable after rollback. Keep the dependency fixes and never rely on `--clean true` alone.

1. [Seal](../../tools/cloud/package_migration.py) using the commit time in UTC rounded down to ZIP's two-second precision. Keep immutable archives and independent file hashes. A timestamp collision on changed same-size files stops rehearsal. Investigate and produce a fresh reviewed revision instead of editing a signed-off ZIP.
2. The Linux packaging job verifies the archive and each extracted file before upload. [Startup](../../tools/cloud/smoke_sealed_package.py) runs the extracted DLL with loopback SQL Server, a random disposable database, local media and the Lighthouse environment. Require relational migrations, readiness, public APIs and [Blazor startup](../../e2e/scripts/smoke-package.js). This does not exercise production identity, keys or Cloudflare.
3. [Rehearsal](../../tools/cloud/rehearse_linux_package.py) copies a synthetic predecessor with a same-size EF change, runs incremental upgrade and rollback, and checks both complete inventories. Before Azure login, Deploy repeats this with the verified pinned ZIP when available. Expiry uses the fixture and a previous commit time check. The fixture cannot restore production or waive snapshot approval.
4. [Deployment checks](../../tools/cloud/check_deployed_release.py) require the existing identity to read the App Service SCM ZIP before upload. With a pinned artifact, verify the installed files against that manifest first. After expiry this preflight proves access only. The operator must confirm the running release. After deployment and after automatic rollback, check every expected SHA-256 in memory, reject stale runtime files and require three consecutive healthy responses ten seconds apart within 18 attempts. Run the [read-only hosted suite](../../e2e/hosted-tests/smoke.spec.js). Failure after upload enters recovery. Never advance the tag on failure.

**Local evidence, 24 December UTC.** Offline Linux and Windows publishes succeeded. Windows simulated both transitions with a 601-file local Linux ZIP against the 599-file recovered release and the expiry fixture. Both ZIPs passed the offline SCM reader. The Windows control ZIP passed LocalDB migrations, API and Chromium startup. The Linux ZIP could not boot on Windows because Magick requires Linux native libraries. No cached Linux runtime or SQL container was available. Real Linux startup, rsync, GitHub jobs and SCM access remain unverified. Local packages are ineligible for release.

**Before enabling these jobs**, confirm the included CI minutes, storage and outbound transfer allowance cover the run. Extra browser and SQL work consumes runner time. SCM ZIP reads can incur egress and are capped at 256 MiB each. If zero additional cost or existing read access is uncertain, stop. Never add a role or loosen the verification gate to proceed.

## Required GitHub environment configuration

Set the following GitHub variables on the `production` environment:

```text
AZURE_CLIENT_ID=<production deploy identity client ID>
AZURE_TENANT_ID=<Azure tenant ID>
AZURE_SUBSCRIPTION_ID=<Azure subscription ID>
```

Verify that the Azure identity `mph-github-production` trusts `repo:glebovski1/MiniPainterHub:environment:production` and has Website Contributor on the Linux app. The Linux workflow uses OIDC in place of a publish profile.

### Rollback container access

Deploy needs no Blob Storage grant. It downloads GitHub artifacts and, only for an acknowledged manual fallback, lists [App Service snapshots](https://learn.microsoft.com/en-us/rest/api/appservice/web-apps/list-snapshots?view=rest-appservice-2024-11-01) using the existing app identity. A failed lookup stops the release. Keep the [historical archive](#release-archive) private and separate from the application's key ring.

## Hosted configuration

Compare the effective App Service settings with [hosted startup validation](../../MiniPainterHub.Server/Options/HostedStartupConfigurationValidator.cs) and [production defaults](../../MiniPainterHub.Server/appsettings.Production.json). The workflow deploys the package and leaves application settings to operators.

| Concern | Verify before deployment |
| --- | --- |
| Persistence | `ConnectionStrings__DefaultConnection` points at the intended SQL database. Keep `Database__AutoMigrateOnStartup=false`. Apply approved schema changes separately. |
| JWT | Supply `Jwt__Key`, `Jwt__Issuer` and `Jwt__Audience` through hosted configuration. |
| Media | Configure `ImageStorage__AzureConnectionString` and `ImageStorage__AzureContainer`. Check container access through readiness and an authorized upload test. |
| Email and OAuth | Check the sections below. Each enabled provider must agree with the HTTPS `Site__PublicOrigin`. Only set `SeedAdmin__Email` and `SeedAdmin__Password` for an intended `SeedAdmin__Enabled` bootstrap. |
| Host and forwarding | Compare the effective `AllowedHosts` with `rollandpaint.com;www.rollandpaint.com;rollandpaint-prod-ca.azurewebsites.net`. Keep the Linux origin for App Service health checks. See [Linux release checks](#linux-release-checks). |

### Shared Data Protection keys

The local P1 revision removes the Windows key path from production defaults and the [configuration example](../../MiniPainterHub.Server/appsettings.Local.Production.example.json). On Linux in `Production`, [startup](../../MiniPainterHub.Server/Infrastructure/Startup/ServiceRegistration.cs) requires the [AzureBlob provider](../../MiniPainterHub.Server/Infrastructure/Security/DataProtectionConfiguration.cs). Omitting the provider, selecting `FileSystem` or supplying missing or malformed resource URIs stops startup. Development can still run without Azure. Verify the existing App Service settings against the ring used at cutover.

```text
DataProtection__Provider=AzureBlob
DataProtection__BlobUri=https://<private-account>.blob.core.windows.net/<private-container>/keys.xml
DataProtection__KeyVaultKeyIdentifier=https://<vault>.vault.azure.net/keys/<wrapping-key>
```

Use the system-assigned identity or set `DataProtection__ManagedIdentityClientId` for a user-assigned identity. Keep the wrapping key URI versionless, retain old key versions and preserve the `MiniPainterHub` application name. Scope Blob Data Contributor to the private key container and Key Vault Crypto Service Encryption User to the wrapping key. Enabling the provider does not import old filesystem keys. Recovery must preserve the same ring and access to its key history.

### Custom domain and canonical host

The canonical origin is `https://rollandpaint.com`. Keep the apex and www App Service bindings, shared Cloudflare origin certificate, `asuid` ownership records, proxied DNS and Full (strict) configuration. The [production site settings](../../MiniPainterHub.Server/appsettings.Production.json) own branding and canonical redirect defaults.

Verify the www redirect on page requests and check health, API, SignalR and static assets through the public host. For Search Console, verify the DNS property and submit `https://rollandpaint.com/sitemap.xml` after checking the sitemap and robots response.

### Linux release checks

**22 December 2026 · P1 validated locally, unpublished.** The earlier read-only Azure review found the three hosts above, both environment variables set to `Production`, HTTPS Only, .NET 10 and the readiness path `/healthz/ready`. The app's system-assigned identity had the expected roles scoped to the key container and wrapping key. The main site allowed 22 Cloudflare ranges and denied other sources. The SCM deployment endpoint had separate, unrestricted network rules. Review SCM separately before tightening access so GitHub deployment and recovery remain available.

The local revision uses the same host list for direct requests and `X-Forwarded-Host`. With forwarding enabled, Production requires explicit DNS names. Empty lists and wildcards stop startup. An unexpected direct host returns 400. An unapproved forwarded host cannot replace the accepted host. Forwarding still trusts one hop from any proxy, so keep the main origin restricted and recheck the Cloudflare ranges before release.

**Local evidence.** The Release build had zero warnings and errors. All 541 non-SQL Server tests and 345 WebApp tests passed. Server line coverage reached 82.97% against the 80% gate. The separate network-isolated Debian run repeated 30 cases from [Linux production tests](../../MiniPainterHub.Server.Tests/Infrastructure/LinuxProductionTests.cs) and [key configuration tests](../../MiniPainterHub.Server.Tests/Infrastructure/DataProtectionConfigurationTests.cs), including 11 new cases. All passed. Include both test files when publishing.

The rehearsal used an in-memory database, simulated image storage and temporary filesystem keys. It checked the apex page, www redirect, origin readiness, direct and forwarded hosts, client IP selection, Google callback URL, startup failures and decryption of an external authentication cookie ticket after restarting the test host. It did not exercise real SQL Server, Cloudflare, Azure key access or a complete Google sign-in.

**At the next approved release**

1. Before approval, compare the effective host, proxy and shared-key settings with this section. Confirm the package excludes local overrides. Stop if the ring, identity or wrapping key differs unexpectedly. A valid but different ring can invalidate existing cookies.
2. Follow the [post-deploy checks](#post-deploy-checks). Confirm App Service reports healthy instances and the public site has no redirect loop. Check the expected HTTPS callback and client IP handling through the real proxy path.
3. Check startup logs for key access or decryption failures. Where an authorized test session is available, verify a still-valid protected cookie across the release restart. A readiness response alone cannot establish key continuity. If these checks fail, pause the rollout and use [rollback](#rollback). Preserve the existing keys and permissions.

## Google authentication pilot activation

Google authentication defaults to disabled. The 22 December Azure review found Google enabled with the apex public origin and no explicit Discord enablement override. Confirm actual provider availability and sign-in during the approved release. Preserve the configured credentials for any enabled provider.

Before enabling the provider, create a Google OAuth web application in Testing mode and register these exact callback URIs:

```text
https://localhost:7295/signin-google
https://rollandpaint.com/signin-google
```

Configure these Azure App Service application settings directly (the deploy workflow does not create or rotate App Service settings):

```text
Authentication__Google__Enabled=true
Authentication__Google__ClientId=<Google web client id>
Authentication__Google__ClientSecret=<Google web client secret or Key Vault reference>
Authentication__Google__CallbackPath=/signin-google
Authentication__Google__PublicOrigin=https://rollandpaint.com
Authentication__Google__UseFakeProvider=false
Site__SupportEmail=<monitored public support address>
```

Check forwarding and key persistence under [hosted configuration](#hosted-configuration) before testing callback or link-intent cookies.

`Authentication__Google__UseFakeProvider=true` is reserved for Development/Test automation. Startup rejects it in other environments. Real provider tokens, exchange handles, application JWTs, and client secrets must never be written to logs or committed settings.

Pilot activation sequence:

1. On first setup, apply `AddGoogleAuthentication` through the reviewed schema process before deploying code that depends on it.
2. Confirm the migration did not report duplicate normalized emails. It intentionally fails rather than merging duplicate accounts.
3. Configure the Google Testing audience, consent-screen support information, callback URIs, App Service settings, and named test users.
4. Restart the App Service and confirm `/api/auth/providers` reports Google enabled and the configured support address.
5. Test new-user onboarding, returning Google login, same-email conflict, authenticated linking, local-password setup, guarded disconnect, cancellation, and suspended/registration-disabled behavior.
6. Keep password login available throughout the pilot.

To roll back provider access without reverting code or schema, set `Authentication__Google__Enabled=false` and restart. Existing users and password login remain available; stored Google login links are inert while disabled. Google availability is intentionally not part of `/healthz/ready`.

To rotate the Google client secret, create a second secret for the existing OAuth client, update `Authentication__Google__ClientSecret` (or its Key Vault reference), restart the App Service, and complete the returning-user smoke check. Revoke the old Google secret only after the new value is confirmed. If the smoke check fails, restore the prior App Service value while it is still valid; client ID and callback registrations do not change during ordinary secret rotation.

Use only the `rollandpaint.com` callback for the hosted pilot. Keep the public Privacy and Terms content owner-reviewed before expanding the consent-screen audience.

## Discord authentication pilot activation

Discord ships disabled and reuses the external authentication schema. It needs no additional migration or Discord bot. Create an application in the Discord Developer Portal, keep bot installation and guild permissions disabled, and register these OAuth2 redirects:

```text
https://localhost:7295/signin-discord
https://rollandpaint.com/signin-discord
```

Store the Discord application credentials in Azure App Service settings:

```text
Authentication__Discord__Enabled=true
Authentication__Discord__ClientId=<Discord Application ID>
Authentication__Discord__ClientSecret=<Discord client secret or Key Vault reference>
Authentication__Discord__CallbackPath=/signin-discord
Authentication__Discord__PublicOrigin=https://rollandpaint.com
Authentication__Discord__UseFakeProvider=false
Site__SupportEmail=<monitored public support address>
```

MiniPainterHub requests only Discord's `identify` and `email` scopes. It requires a verified email, stores the Discord user ID through `AspNetUserLogins`, and does not retain Discord access or refresh tokens. `Authentication__Discord__UseFakeProvider=true` is reserved for Development/Test and startup rejects it elsewhere.

Activation sequence:

1. Deploy with Discord disabled and create the Discord application plus client secret.
2. Register both exact redirects and configure the Azure settings above.
3. Restart App Service and confirm `/api/auth/providers` reports Discord enabled.
4. Smoke-test new-user onboarding, returning login, unverified-email rejection, same-email conflict, explicit linking, dual Google/Discord methods, guarded disconnection, cancellation, suspension, and registration controls.
5. Keep password and Google sign-in available throughout the pilot.

To roll back without code or schema changes, set `Authentication__Discord__Enabled=false` and restart. Existing password and Google methods remain available; Discord-only users require Discord to be re-enabled or an already-configured alternate sign-in method. Discord availability is intentionally not part of `/healthz/ready`.

To rotate the client secret, create a replacement secret in the Discord Developer Portal, update `Authentication__Discord__ClientSecret` or its Key Vault reference, restart, and complete a returning-user smoke test before revoking the previous secret. Never store or configure a Discord bot token for authentication.

## Password email confirmation activation

Password registration requires Azure Communication Services Email in hosted environments. The pilot uses the Azure-managed sender domain. Its default MailFrom address has the form `donotreply@<resource-id>.azurecomm.net`.

Provision the Azure resources before deploying the confirmation code:

1. Create an Email Communication Services resource and add its one-click Azure-managed domain.
2. Create or select an Azure Communication Services resource and connect the managed email domain under **Email > Domains**.
3. Enable the system-assigned managed identity on the `rollandpaint-prod-ca` App Service.
4. On the Communication Services resource, assign that managed identity the built-in **Communication and Email Service Owner** role.
5. Copy the Communication Services endpoint and the managed domain's default MailFrom address into these App Service settings:

```text
EmailConfirmation__Enabled=true
EmailConfirmation__Provider=AzureCommunicationServices
EmailConfirmation__PublicOrigin=https://rollandpaint.com
EmailConfirmation__Endpoint=https://<resource-name>.communication.azure.com
EmailConfirmation__SenderAddress=donotreply@<resource-id>.azurecomm.net
EmailConfirmation__SenderDisplayName=Roll & Paint
```

The application uses `DefaultAzureCredential`, so there is no ACS connection string or API key to store. Hosted startup rejects missing settings and rejects the local `DevelopmentLog` provider. Local Development/Lighthouse runs log confirmation links for manual testing; production must never log those links.

Check the configured sender quota before increasing registration volume. [Traffic shaping](../../MiniPainterHub.Server/Options/TrafficShapingOptions.cs) defaults to a shared registration and resend limit of five requests per hour per source IP.

For a first rollout to an existing database, verify delivery to a controlled mailbox, then pause **Registrations** while applying the separately reviewed `GrandfatherExistingEmailConfirmations` migration. It marks existing accounts confirmed and is intentionally one-way. Check migration history first. Deploy the compatible code and verify existing sign-in. Re-enable registrations before testing a new signup. Confirm login is blocked until confirmation succeeds, then test login and the generic resend response.

## Blazor startup and Cloudflare

The [static asset policy](../../MiniPainterHub.Server/Infrastructure/Startup/StaticAssetPipeline.cs) keeps the loader and styles in sync with the deployed files. In .NET 10, `/_framework/dotnet.js` lists runtime files by their build-specific names. A stale copy can request files already removed by the next release.

| Asset | Cache-Control |
| --- | --- |
| `/_framework/` filenames ending in the case-sensitive pattern `\.[a-z0-9]{10}\.[a-z0-9]+$` | `public, max-age=31536000, immutable` |
| Other framework files, including `dotnet.js` and `blazor.webassembly.js` | `private, no-cache` |
| `/`, `/index.html`, `/css/`, `/JSHelpers/`, `MiniPainterHub.WebApp.styles.css`, `manifest.webmanifest`, `service-worker.js` and `service-worker-assets.js` | `private, no-cache` |
| Managed images (including the favicon), fonts, uploads and `/_content/` | Fingerprinted names retain one year with `immutable`. Other images retain one week and remaining files one day, all public. Rename changed images and fonts. |
| Managed asset errors (4xx and 5xx) | `no-store`. A 304 keeps the normal policy. |

Keep the **Don't store the app's start files** Cloudflare Cache Rule for `rollandpaint.com` set to **Bypass cache**. The owner must confirm it is deployed before the first release of this fix. Use the following expression, then custom-purge just the two matching HTTPS URLs on the apex host once.

```text
(http.request.uri.path in {"/_framework/dotnet.js" "/_framework/blazor.webassembly.js"})
```

### Check the startup cache

Before and after a release, request the home page to get a cookie, then request the loader twice with that cookie. A response that sets a cookie can hide a cached copy. Inspect the second loader response.

**PowerShell**

```powershell
$cookie = New-TemporaryFile
try {
    curl.exe -fsS -c $cookie.FullName -o NUL https://rollandpaint.com/
    curl.exe -fsS -b $cookie.FullName -o NUL https://rollandpaint.com/_framework/dotnet.js
    curl.exe -fsS -b $cookie.FullName -o NUL -D - https://rollandpaint.com/_framework/dotnet.js |
        Select-String '^(HTTP/|cache-control:|cf-cache-status:|age:)'
} finally {
    Remove-Item -LiteralPath $cookie.FullName
}
```

**Bash**

```bash
(
  cookie=$(mktemp) || exit 1
  trap 'rm -f "$cookie"' EXIT
  curl -fsS -c "$cookie" -o /dev/null https://rollandpaint.com/ &&
  curl -fsS -b "$cookie" -o /dev/null https://rollandpaint.com/_framework/dotnet.js &&
  curl -fsS -b "$cookie" -o /dev/null -D - https://rollandpaint.com/_framework/dotnet.js |
    grep -iE '^(HTTP/|cache-control:|cf-cache-status:|age:)'
)
```

Expect HTTP 200 and `cf-cache-status: BYPASS` or `DYNAMIC`. **Stop on HIT** and ask the owner to verify the rule and purge before release. A stale loader can fail the hosted smoke check and trigger a rollback. After release also require `Cache-Control: private, no-cache` and confirm the feed opens in a private window. Browsers that cached the previous loader may keep it for up to a week. A hard reload refreshes it.

## Deploy a release

1. [Check the startup cache](#check-the-startup-cache), schema compatibility, the current healthy release and the [rollback options](#rollback). Keep the production reviewer and the existing `LINUX_PRODUCTION_ENABLED` gate.
2. Use the successful push CI run for the current `master`. For a manual run select Actions > Deploy > Run workflow, choose `master` and enter `ci_run_id`. Leave `allow_manual_recovery` off for ordinary deployments.
3. Review the run and recovery plan before approving the protected `production` job. Decline if the release or recovery point is uncertain. Review the job summary for the verified rollback package or the pre-deployment backup time.
4. After all [integrity and health checks](#linux-package-integrity) succeed, verify the new tag and perform [post-deploy checks](#post-deploy-checks).

### Release archive

The private [cutover package](https://github.com/glebovski1/MiniPainterHub/actions/runs/42300949444) remains protected for historical recovery. Deploy neither reads nor expands this archive. The original ZIP and manifest were verified on December 21, 2026. Keep the existing backup and hold intact.

For a separately authorized historical recovery, the [archive downloader](../../tools/cloud/download_rollback.py) reads the ZIP and manifest under `linux-x64/<commit>/<ciRunId>/<sha256>/`. Use an authorized operator login and a fresh local directory. The fixed cutover record below remains valid when the production tag moves. Blob reads can incur usage charges. Never substitute this historical package for a newer release without checking compatibility.

```powershell
python tools/cloud/download_rollback.py artifacts/cutover-check `
    --account-name mphkeys23df46cc --container-name minipainterhub-production-releases `
    --commit 0cc015ba0462903743549ec7097a3133d01ae7fb --run-id 42300949444 `
    --sha256 8e9b41c0e892baf9c65407533ce91c940a61036a243efbfff0e66258c089dc0a
```

### Release retention

GitHub's 30-day retention starts at upload. Recording a healthy release does not extend it. App Service separately retains [automatic backups for 30 days](https://learn.microsoft.com/en-us/azure/app-service/manage-backup). A release tag stores identifiers and hashes, not package bytes.

After readiness passes, the [release recorder](../../tools/cloud/record_release.py) updates both pins in one annotated `production-last-good` tag. Its top-level fields identify the current release. The optional `previous` object carries the same three fields for the prior distinct package. An identical redeploy preserves that object. The original cutover tag has only the current Linux pin. The archived Windows tag is outside this sequence. If the remote tag changes during deployment, the push fails. Reconcile the live package and both records before another deployment.

**Read-only operator check.** Run the [retention check](../../tools/cloud/check_release_retention.py) with management read access when reviewing protection of the historical archive or lifecycle rules. It requires a private container with the active `releaseprotection` hold and flags lifecycle deletion of matching blobs, versions or snapshots, including tag-filtered deletion. Resolve lookup errors before proceeding. This check runs separately from the deployment identity and does not read blob contents.

```powershell
python tools/cloud/check_release_retention.py --account-name mphkeys23df46cc --resource-group rg-mph-production-security --container-name minipainterhub-production-releases
if ($LASTEXITCODE -ne 0) { throw 'Release retention check failed' }
```

**Active protection.** Azure recorded the [reversible legal hold](https://learn.microsoft.com/en-us/azure/storage/blobs/immutable-storage-overview#legal-holds) `releaseprotection` at `2026-12-22T03:58:04Z` on `mphkeys23df46cc/minipainterhub-production-releases` only. The private `keyring` container remains outside the hold. No time-based lock was set.

The hold prevents [lifecycle deletion](https://learn.microsoft.com/en-us/azure/storage/blobs/lifecycle-management-overview) and [manual deletion or overwrite](https://learn.microsoft.com/en-us/azure/storage/blobs/immutable-container-level-worm-policies) of all existing and future blobs in the release container. New paths and reads remain possible. Failed and partial candidates also accumulate until the hold is explicitly cleared.

Before any separately authorized removal, inventory the protected files, check for pending lifecycle rules and arrange replacement protection. Clear only the `releaseprotection` tag on this container and verify the result. Versioning and 30-day soft delete are recovery measures and allow deletion.

## Local validation before changing the pipeline

Run `python -B tools/cloud/test_release_integrity.py` and the packaging and recovery tests in CI. For an offline rehearsal, seal the publish output to a fresh directory with `--allow-dirty` for local use only. Run `python -B tools/cloud/rehearse_linux_package.py <sealed-folder>` with and without `--previous <verified-prior-folder>`. Windows models the copy rule. Linux requires rsync. Only use `--startup` in an isolated Linux job with the disposable service and browser setup defined in CI. Never supply a hosted database.

Run the [contributor checks](<../30 Process/CONTRIBUTING.md>) and the packaging checks from [CI](../../.github/workflows/ci.yml). A local publish checks build output only.

```powershell
dotnet publish MiniPainterHub.Server/MiniPainterHub.Server.csproj -c Release -r linux-x64 --self-contained false -p:UseAppHost=false -o output/publish
```

## Local emergency publish

Use an authorized Azure CLI session and the verified sealed Linux ZIP. Retain the previous ZIP and verify its digest before changing production.

```powershell
python tools/cloud/verify_release_package.py '<artifact-directory>' --commit '<commit>' --run-id '<CI run ID>' --sha256 '<recorded ZIP SHA-256>'
if ($LASTEXITCODE -ne 0) { throw 'Release package verification failed' }
az webapp deploy --resource-group mphp-rg --name rollandpaint-prod-ca --src-path '<artifact-directory>/minipainterhub-linux-x64.zip' --type zip --clean true
if ($LASTEXITCODE -ne 0) { throw 'ZIP deployment failed' }
curl.exe --fail --show-error https://rollandpaint.com/healthz/ready
```

## Post-deploy checks

After deployment:

1. Repeat the [startup cache check](#check-the-startup-cache) and confirm the feed loads at `https://rollandpaint.com` in a private window.
2. Confirm `/healthz` returns `200 OK`.
3. Confirm `/healthz/ready` returns `200 OK`.
4. Confirm a new password registration receives email, remains blocked before confirmation, and can log in after following the link.
5. Confirm confirmation resend shows the same response for known and unknown addresses.
6. Confirm an existing password account still works after the grandfather migration.
7. For each enabled external provider, verify a returning-user login and HTTPS callback without exposing an application token in the URL.
8. Confirm image upload works.
9. If the release required a separate schema change, confirm the expected migration history.
10. Confirm SignalR chat endpoints connect if chat is enabled.
11. Confirm `www.rollandpaint.com` redirects to `https://rollandpaint.com/` and public `/healthz/ready` returns `200`.
12. Confirm `/robots.txt` references the apex sitemap and `/sitemap.xml` includes only apex-domain public URLs.
13. View the raw HTML source for the home page and a public detail page; confirm the title, description, canonical, Open Graph tags, JSON-LD, and semantic snapshot are present before Blazor runs.

## Rollback

For a failed release, use the [application recovery procedure](Recovery%20Runbook.md#application). Apply these safeguards before approving a release.

1. Keep the required `production` reviewer. The [resolver](../../tools/cloud/resolve_release_run.py) requires the annotated tag to match its commit. When the pinned artifact exists, [verification](../../tools/cloud/verify_release_package.py) checks the manifest, run, commit, ZIP digest, paths, inventory and file hashes. Automatic rollback takes precedence even on a manual run.
2. Only explicit GitHub expiry or a complete successful lookup with no matching artifact at least 30 days after the healthy tag allows manual recovery. Early disappearance, ambiguous metadata, failed lookups, download errors or failed integrity checks stop deployment.
3. Before accepting manual recovery, confirm the app is healthy, its version matches the tag and a recent App Service snapshot covers that version. Resolve any out-of-band changes first. With an operator available, dispatch Deploy on `master` with the intended CI run and `allow_manual_recovery` checked. Approval to deploy does not authorize a restore.
4. The [snapshot check](../../tools/cloud/check_recovery_snapshot.py) requires a point after the healthy tag and no more than three hours old. The summary records the selected UTC time. This is a release safeguard, separate from Azure's retention window. If the check fails, investigate or wait for a new backup.

### Local recovery validation

**P0.8 passed locally on 22 December 2026.** This historical comparison used the working copy on `codex/linux-migration` and the locally cached `origin/master` at `354a109`. No workflow was dispatched and no cloud settings, backups or release tags were changed during that check.

| Check | Result |
| --- | --- |
| Offline Release build | Passed with warnings treated as errors, using cached packages. |
| Application suites | 530 server tests excluding `Category=SqlServer` and 345 WebApp tests passed. The sandbox denied local Data Protection key access during the first server run. The same suite passed outside the sandbox. |
| [Cloud tools](../../tools/cloud/) | 66 tests passed, including 11 [recovery tests](../../tools/cloud/test_release_recovery.py). The 29 release checks from CI also passed separately without the former Blob upload and download helpers. These counts overlap. |
| [Workflow](../../.github/workflows/deploy.yml) | YAML and Bash syntax checked. 26 local shell scenarios used simulated Azure, HTTP and Git commands. They covered verified rollback, deployment and rollback failures, readiness redirects and errors, unavailable backups and manual escalation without automatic snapshot restore. |
| [Cutover package](#release-archive) | The original local ZIP matched the tag digest and all 599 file hashes. Incorrect commit, CI run and digest were rejected. Simulated expiry and backup checks passed at the 30-day and three-hour limits. The two-release record preserved the previous pin on retry. |

The production environment, deployment gate, workflow permissions and concurrency matched the cached workflow. The local job requires readiness HTTP 200 to advance the tag and retains the check against a concurrent tag change. No Blob access grant is needed. Review the [remaining risks](Recovery%20Runbook.md#remaining-risks) before any release.

**Publication check.** At validation, five required files under `tools/cloud/` were untracked. Include `check_recovery_snapshot.py` and `record_release.py` for Deploy, plus `check_release_retention.py`, `test_release_retention.py` and `test_release_recovery.py` for CI. Review them alongside both workflows and `resolve_release_run.py` before publishing. The separate archive-validation worktree is outside this release path.

### Isolated rollback rehearsal

**P0.5 passed on December 22, 2026.** The operator restored the pinned Linux release from live Azure Blob Storage in a fresh, network-isolated Docker container. The drill used the two original sealed packages. It required no GitHub artifact download, rebuild or production deployment.

| Stage | Evidence |
| --- | --- |
| Baseline | [Cutover CI 42300949444](https://github.com/glebovski1/MiniPainterHub/actions/runs/42300949444) from the held release container. All 599 files verified, readiness HTTP 200. |
| Candidate | [CI 41924053094](https://github.com/glebovski1/MiniPainterHub/actions/runs/41924053094) from a temporary private container. All 596 files verified, readiness HTTP 200. This historical PR package was for the drill only. |
| Fault | Moving the isolated image directory offline made `/healthz/ready` return HTTP 503 with `imageStorage` unhealthy. |
| Restore | The [archive downloader](../../tools/cloud/download_rollback.py) fetched the baseline again from Azure. The new app returned HTTP 200 and its server DLL SHA-256 matched the baseline. |
| Negative checks | A missing ZIP and a mismatched expected digest each failed verification before startup. |

The drill used a signed-in operator, an in-memory database and local image storage. It did not exercise App Service snapshot recovery, hosted SQL or the [GitHub deployment identity](#rollback-container-access).

For a repeat drill, pin the two ZIP digests independently. Stage the candidate outside the held archive with temporary create-only access, revoke the upload grant and restrict readers to the exact ZIP and manifest paths. Verify downloads in fresh directories before booting isolated hosts. Record the induced fault, restored binary hash and readiness response. Remove the temporary roles, container and local test resources. Verify that the operator's temporary access is gone and the production tag and hold remain intact.

## Package contents and hosted verification

[CI](../../.github/workflows/ci.yml) seals framework-dependent `linux-x64` and `win-x64` packages from the tested checkout. Only the Linux artifact is deployed. [Packaging](../../tools/cloud/package_migration.py) records the revision, CI run, runtime, migration inventory and file and ZIP hashes. Keep the original verified ZIP and manifest together. Dirty local builds are ineligible for release.

- Publish the matching Magick.NET native library, managed assemblies, `Imaging/policy.xml` and license notices. The server requires writable temporary storage for policy configuration and bounded cache spill. Verify image processing on Linux as well as package completeness.
- For an authorized hosted smoke test, follow [browser setup](../../e2e/README.md#hosted-checks). Use isolated dependencies and a cleanup plan for rehearsals. Keep them separate from production and its release tag.
- The candidate-specific `infra/linux-migration.bicep` and greenfield `infra/main.bicep` are outside the release workflow. Historical what-if results and approvals are recorded in the [migration evidence](<Linux Migration Preplan.md>).
