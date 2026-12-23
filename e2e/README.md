# Browser tests

Use this guide for Playwright setup, database isolation and hosted checks. Update it when [scripts](package.json), [server selection](scripts/local-server.js) or [Playwright configuration](playwright.config.js) change.

## Local smoke

Install the [.NET SDK](../global.json) and Node.js (CI uses Node 24). From the repository root, restore the solution and install Chromium for the local Playwright version.

```powershell
dotnet restore MiniPainterHub.sln
npm --prefix e2e ci
Push-Location e2e
try {
    npx playwright install chromium
} finally {
    Pop-Location
}
npm --prefix e2e run test:harness
npm --prefix e2e run test:smoke
```

The harness starts its own Development server on `127.0.0.1:5176`. Stop any app using that port or set `E2E_PORT` to a free port. The harness sets fake Google and Discord providers and its own reset token. See [smoke scenarios](tests/smoke.spec.js) for behavioral coverage and the [UI playbook](<../ObsidianVault/30 Process/UI_QUALITY_PLAYBOOK.md>) for screenshot review.

## Disposable data only

**The local reset endpoint deletes and recreates the test database.** It requires local tooling mode, reset enabled, loopback access and the configured token. Local JSON settings can override environment values. The server checks the effective relational database at startup and before reset.

- Windows defaults to the `MiniPainterHubE2E` LocalDB instance and a unique database per launch. Use `E2E_LOCALDB_INSTANCE` to select another local instance.
- Linux with the default LocalDB string uses EF InMemory. To test relational behavior, set `E2E_CONNECTION_STRING` to a disposable SQL Server on loopback, as PR smoke does. Other operating systems require a connection override.
- The [database guard](../MiniPainterHub.Server/Infrastructure/Database/DisposableTestDatabase.cs) accepts local Windows LocalDB or loopback SQL. Use `MiniPainterHub_E2E` with an optional underscore and letters, digits or underscores. The runtime and Lighthouse harnesses use `MiniPainterHub_RuntimeUx` and `MiniPainterHub_Lighthouse`. Attach files, user instances and failover partners are rejected.

The server test suite uses a separate `MPH_TEST_SQL_CONNECTION_STRING` variable. See [contributor checks](<../ObsidianVault/30 Process/CONTRIBUTING.md>).

## Hosted checks

For an authorized hosted target, set `MPH_HOSTED_ORIGIN` to its exact HTTPS origin without a path, credentials, query or fragment. Run `npm --prefix e2e run test:hosted`. The [hosted configuration](playwright.hosted.config.js) uses no local server, fake providers or reset. Reports go under `artifacts/hosted-smoke/`.

For controlled-account reads, privately supply `MPH_HOSTED_AUTH=true`, `MPH_HOSTED_ACCOUNT_TOKEN` and `MPH_HOSTED_ACCOUNT_ID`. Keep tokens out of command arguments and reports. Test OAuth, email delivery, uploads and session continuity separately.
