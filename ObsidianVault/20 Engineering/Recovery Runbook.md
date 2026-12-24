# Roll & Paint recovery runbook

Use this note during a failed release, data loss or missing upload. For a planned release, start with [Deployment](DEPLOYMENT.md#deploy-a-release). The production baseline below was checked on 22 December 2026. Recheck the target and available restore points during each incident.

| Symptom | Start here | Recovery window |
| --- | --- | --- |
| A release broke the site | [Application](#application) | GitHub packages for 30 days from upload. App Service backups for 30 days. |
| Posts, accounts or relationships are missing or wrong | [Azure SQL](#azure-sql) | Seven days of point-in-time recovery, subject to the available UTC range. |
| A saved image URL fails or shows the wrong photo | [Uploaded images](#uploaded-images) | Seven days from blob deletion or overwrite. A deleted container has its own seven-day window. |

## Before recovery

1. Hold further releases. Record the first bad event and last known good time in UTC, the affected IDs, CI run, deployment time and current `production-last-good` tag. Check whether an automatic rollback is already running.
2. Confirm the Azure subscription and **Canada Central** resource. Compare the app version, SQL records and image URLs. For a mixed incident, identify a compatible app and database point, then match image keys against the recovered records. Restoring the application alone leaves SQL and uploads unchanged.
3. Preserve the current data and evidence. Coordinate a pause in affected writes before a data repair or cutover. Keep credentials, signed URLs and personal data out of the incident log.
4. **Stop before a manual restore, overwrite, production switch or billable operation.** Obtain approval for the target, expected loss, downtime and [cost](#costs-and-limits). If the cost must remain zero and a charge is possible, record the recovery deadline and escalate. This runbook grants no permission to make changes.

## Application

Use **App Services > rollandpaint-prod-ca** in `mphp-rg` (Linux Basic B1). Check the failed run, deployment logs and [public readiness](https://rollandpaint.com/healthz/ready). If the workflow stopped before uploading anything, investigate the failed check before considering a restore.

### GitHub package available

1. Open **Actions > Deploy** and inspect the recovery step. The [local integrity revision](DEPLOYMENT.md#linux-package-integrity) treats failed upload, hash mismatch, unstable readiness and hosted smoke failures as recovery triggers. It requires the same post-upload checks on the pinned rollback. A successful rollback still leaves the release run failed. Confirm the workflow revision and recovery result before acting again.
2. For a later regression, the top-level tag may already identify the bad release. Inspect the annotated tag's `previous` record if present and compare it with deployment history. Require a trusted commit, CI run ID and ZIP SHA-256 for the intended healthy release. Stop if the identity or schema compatibility is uncertain.
3. For an authorized manual recovery, [download](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/download-workflow-artifacts) `migration-<commit>-linux-x64` from that exact CI run. Unpack the outer artifact into a fresh directory. Keep `minipainterhub-linux-x64.zip` and its manifest together. Follow [verified emergency publish](DEPLOYMENT.md#local-emergency-publish). Stop on a checksum mismatch, missing manifest or failed download. Never rebuild the old commit as a substitute.

### App Service backup

During the 23 December incident, manual recovery used the independently verified original `0cc015b` ZIP after explicit authorization. The failed workflow was canceled before restoring to prevent a false healthy tag. The restored server and EF hashes matched, readiness recovered and all three hosted tests passed. A snapshot restore remains untested. If an approved original ZIP is available, validate the full package against its trusted pin and reconcile any active deployment before using it. Preserve the protected archive.

1. If the package expired, open **Backups** on the existing app. Find the automatic backup recorded in the deployment summary, or identify a healthy pre-incident UTC point using deployment history. Confirm it followed the intended healthy release and preceded the bad change. A timestamp alone cannot verify the contents.
2. Check the [hosted settings](DEPLOYMENT.md#hosted-configuration), shared key ring and SQL migration history against the intended code. If the old app cannot run against the current schema, stop and plan a compatible repair.
3. With explicit authorization, choose **Restore** for that point. Select the existing production app and restore **content only**, preserving current configuration. If the portal cannot confirm that scope, stop and review the [CLI procedure](https://learn.microsoft.com/en-us/cli/azure/webapp/config/snapshot#az-webapp-config-snapshot-restore) with `--restore-content-only` and the exact source timestamp. B1 has no staging slot. The restore stops the app and overwrites its files.
4. Check the restore result and [verify the service](#verify-and-close). Reconcile any difference between the running release and the tag before the next deployment. A manual Azure restore does not update GitHub.

The [local P0.6 workflow](DEPLOYMENT.md#rollback) checks backup availability before an acknowledged release. It never restores a snapshot automatically. Check the workflow revision in the actual run. The earlier published revision stops when the required artifact is gone.

## Azure SQL

Use **SQL databases > MiniPainter-database** on `mph-sqlsrv-eastus2` in `mphp-rg`. Despite the server name, the database is in Canada Central. The baseline is Basic, 5 DTUs, local backup redundancy and no long-term retention.

1. For data loss, open **Overview > Restore** and inspect the available range. Choose a UTC point just before the first bad write. Record which subsequent legitimate writes need reconciliation. For a deleted database, start from **SQL servers > mph-sqlsrv-eastus2 > Deleted databases**. If the logical server was deleted, its point-in-time backups are lost.
2. [Point-in-time restore](https://learn.microsoft.com/en-us/azure/azure-sql/database/recovery-using-backups?view=azuresql-db) creates a **separately billed database**. After cost approval, use the same server, a distinct recovery name and Basic capacity. Check the estimate before creating it. Stop if the selected time or approved tier is unavailable.
3. Keep the app on the original database during inspection when possible. Validate the recovered copy privately. Check migration history, affected accounts and access rights, posts, comments, image references and recent writes. Check that a restore would not revive revoked access or intentionally deleted content.
4. For isolated damage, prefer a reviewed repair of the affected rows and related records. For widespread loss, approve the cutover separately. Pause writes, reconcile later changes, preserve the current connection securely and switch `ConnectionStrings__DefaultConnection` to the validated database. Keep startup migrations disabled. Confirm the app reconnected to the intended target.
5. Verify before reopening writes. If validation fails, keep writes paused and coordinate a return to the original connection only if safe. Account for writes on either copy. Preserve both until cleanup is separately approved. Assign an owner and review time for ongoing charges.

## Uploaded images

Use **Storage accounts > minipainterstorage > Data storage > Containers > images**. This is the Hot LRS media account with versioning off. The release archive and key ring are in a different account. The container allowed public blob reads at the last check. Confirm that restoring the files is appropriate for the owner and visibility of the content before making them accessible again.

### Identify the files

- For a post, match the affected [PostImages record](../../MiniPainterHub.Server/Entities/PostImage.cs) by post and image ID. Use the exact `ImageStorageKey` and `ThumbnailStorageKey` when present. Otherwise use the paths in `ImageUrl`, `PreviewUrl` and `ThumbnailUrl`. Remove the host, container and query string. Preserve case.
- The [variant uploader](../../MiniPainterHub.Server/Services/AzureBlobImageService.cs) can store `images/<post-guid>/<image-guid>_max.<ext>` inside the `images` container, alongside `preview`, `thumb` and sometimes `original`. Keep the second `images/` prefix. [Other post uploads](../../MiniPainterHub.Server/Features/Media/PostImageStorageKeys.cs) use flat names. Check the recorded keys instead of guessing from a numeric post ID.
- For guide photos use `PaintingGuideSteps.ImageStorageKey` or `ImageUrl`. For avatars use `Profiles.AvatarUrl` without the cache query. If the database reference is gone, investigate [SQL recovery](#azure-sql) too. Undeleting a file cannot recreate the row.

### Recover only the affected data

| Failure | Authorized action in Azure Portal |
| --- | --- |
| Deleted container | In **Containers**, enable **Show deleted containers**. Match the name and deletion time, then [undelete the container](https://learn.microsoft.com/en-us/azure/storage/blobs/soft-delete-container-enable). Check its access settings. If the original name is occupied, stop. Never delete the replacement to free the name. |
| Deleted blob | Inside `images`, enable **Show deleted blobs**. Open each exact object and choose **Overview > Undelete**. Check each required variant, including the thumbnail. |
| Overwritten blob | Open the blob, then **Snapshots > Show deleted snapshots**. Use **Undelete** on the base blob to recover retained snapshots. Verify the pre-overwrite copy. **Promote snapshot** replaces the live contents and requires explicit overwrite approval. See [blob recovery](https://learn.microsoft.com/en-us/azure/storage/blobs/soft-delete-blob-manage). |

Check the origin and the displayed post, guide or avatar. A cached image can conceal missing or stale origin data. If the retention window elapsed or no prior snapshot exists, stop and seek an authorized original. A thumbnail cannot reproduce a lost original.

## Costs and limits

Keeping the existing configuration adds no new backup service or retention charge. **Recovery can cost money.** The examples use Canada Central USD [retail prices](https://learn.microsoft.com/en-us/rest/api/cost-management/retail-prices/azure-retail-prices) checked on 22 December 2026. Recheck the subscription estimate before spending.

| Protection | Cost and remaining exposure |
| --- | --- |
| GitHub | Keep the [30-day artifact setting](../../.github/workflows/ci.yml) and [standard public-repository runners](https://docs.github.com/en/billing/concepts/product-billing/github-actions). A tag retains identifiers only. Deleting a run can remove its artifacts early. |
| App Service | Existing [B1 automatic backups](https://learn.microsoft.com/en-us/azure/app-service/manage-backup) need no additional storage account. Restore points thin from hourly on days 1–3 to every three hours on days 4–14 and every six hours on days 15–30. The 30 GB limit, same-datacenter storage and production downtime constrain recovery. Run-from-ZIP contents, external mounts, identities, custom domains and TLS need separate handling. |
| SQL | [DTU pricing includes short-term backup storage](https://learn.microsoft.com/en-us/azure/azure-sql/database/automated-backups-overview?view=azuresql-db). A completed Basic restore adds about **US$0.177/day** while the extra database exists. A full switch can lose changes since the selected point. |
| Media | [Deleted blobs](https://learn.microsoft.com/en-us/azure/storage/blobs/soft-delete-blob-overview#pricing-and-billing) and [deleted containers](https://learn.microsoft.com/en-us/azure/storage/blobs/soft-delete-container-overview) retain billable data at the active rate, about **US$0.02/GB-month** for Hot LRS. Keep both windows at seven days. Extending to 30 days could add 23 days of storage charges. Listing, reads and writes can cost money. Blob undelete is billed as a write. |
| Historical release | Preserve the [cutover ZIP, manifest and legal hold](DEPLOYMENT.md#release-archive). The [hold](https://learn.microsoft.com/en-us/azure/storage/blobs/immutable-storage-overview) adds no capacity premium. The known 70 MB pair costs roughly **US$0.0014/month** for one copy, excluding other versions and transactions. It cannot recover newer releases or user data. |

## Verify and close

- Require HTTP 200 from [readiness](https://rollandpaint.com/healthz/ready). Check the intended app build and database, sign in with an authorized account, and verify representative existing posts and images. Confirm affected records, permissions and recent writes against the incident timeline.
- If any check fails, hold further releases and escalate. Record the selected UTC points, actions, validation evidence, outstanding data gaps, charges and cleanup owner before resuming normal operation.

## Remaining risks

- **Release availability.** The 23 December run passed GitHub approval, Azure sign-in and snapshot lookup. The new SCM and hosted verification gates are local and await live validation. If the artifact is missing and the lookup fails, stop the release.
- **Manual recovery.** A recent timestamp cannot prove the backup contains the expected working version. The [isolated rehearsal](DEPLOYMENT.md#isolated-rollback-rehearsal) proved recovery of a historical ZIP. It did not test a production snapshot restore. After artifact expiry an operator must be available, and restoring B1 interrupts service.
- **Data loss and cost.** SQL point-in-time restore and image undelete have not been exercised against production. Their seven-day windows can close before damage is discovered. Neither the 30-day app backups nor the held ZIP extend those windows. Keep the [cost approval](#costs-and-limits) and reconciliation steps in the incident plan.
- **Regional failure.** There is no coordinated restore point across the three services or guaranteed recovery time for a regional outage. Confirm the app, SQL and media are mutually consistent before resuming writes.

Update this note when recovery controls, targets, retention, media naming, costs or rehearsal evidence change.
