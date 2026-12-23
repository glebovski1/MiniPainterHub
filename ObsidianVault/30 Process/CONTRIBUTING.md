# Contributing to MiniPainterHub

Use this page for local checks and pull requests. Update the commands when [CI](../../.github/workflows/ci.yml), test prerequisites or contribution requirements change. Start with [Agent Navigation](<../00 Start Here/Agent Navigation.md>) for the relevant domain note.

## Choose the checks

| Change | Verification |
| --- | --- |
| Documentation only | Run `python tools/docs/check-doc-references.py --repo .`. Verify any changed anchors, images, archived links and command examples separately. |
| Any code | Build the solution and run at least one affected automated suite before handoff. Cover every affected area. Add or update tests for behavior changes. |
| Backend or shared contracts | Run the server and WebApp tests and the coverage check below. Include real SQL for provider-specific changes. |
| EF packages, tooling, models or migrations | Run the [EF tooling check](#ef-tooling-check) and review any design-time and runtime differences. |
| UI, layout, CSS or navigation | Run [browser setup and smoke](../../e2e/README.md) and follow the [UI quality playbook](UI_QUALITY_PLAYBOOK.md) for scope, review and reruns. |
| Authentication, persistence, uploads or cross-domain changes | Also follow the [high-risk workflow](WORKFLOW_PLAYBOOK.md#validation-by-scope). |
| Documentation, skills or referenced paths changed alongside code | Include the documentation check above. |

## Build and test

Run from the repository root using the SDK selected by [global.json](../../global.json). If `dotnet` is absent in Codex Cloud, use `bash tools/cloud/bootstrap-dotnet-and-test.sh` for preflight.

```powershell
dotnet restore MiniPainterHub.sln
dotnet build MiniPainterHub.sln
dotnet test MiniPainterHub.Server.Tests/MiniPainterHub.Server.Tests.csproj
dotnet test MiniPainterHub.WebApp.Tests/MiniPainterHub.WebApp.Tests.csproj
```

**SQL prerequisites.** The full server suite includes `Category=SqlServer` cases. [SqlServerTestDatabase](../../MiniPainterHub.Server.Tests/Infrastructure/SqlServerTestDatabase.cs) uses Windows LocalDB by default. On other platforms configure `MPH_TEST_SQL_CONNECTION_STRING` for a disposable loopback SQL Server with permission to create and remove test databases. Each case chooses a unique catalog.

To isolate a failure, append `--filter "Category!=SqlServer"` or `--filter "Category=SqlServer"` to the server command. Run both groups for full coverage. The Linux [SQL evidence check](../../tools/cloud/check_sql_test_results.py) requires the named cases, provider, OS, compatibility level 170 and production collation in the test results.

## EF tooling check

From the repository root, run the [shared check](../../tools/cloud/check_ef_tooling.py) before reviewing a migration. It requires Python 3, the project SDK and access to the pinned NuGet tool through a feed or cache.

```powershell
python tools/cloud/check_ef_tooling.py
```

The helper restores the tool in `MiniPainterHub.Server`, checks the manifest and executing CLI against the central EF Core version, builds Release and checks for pending design-time model changes. It does not apply migrations. A bare `dotnet ef` from the repository root can select a global installation.

For other EF commands, work from `MiniPainterHub.Server` and explicitly select the local tool. To confirm its version independently, run these commands there.

```powershell
dotnet tool restore
dotnet tool run dotnet-ef -- --version
```

If versions differ, follow the [EF upgrade procedure](../20%20Engineering/DOTNET_10_UPGRADE.md#ef-tooling-upgrades). If EF reports pending changes, review the model and snapshot before generating any migration. Use `--no-build` only immediately after a successful Release build of the same revision.

## Release and coverage checks

Use a fresh results directory. The hard gate enforces 80% line coverage for `MiniPainterHub.Server` excluding generated EF migrations. CI collects non-SQL coverage and gates SQL separately.

```powershell
dotnet format MiniPainterHub.sln --verify-no-changes --verbosity minimal --no-restore
dotnet build MiniPainterHub.sln --configuration Release --no-restore /warnaserror
python tools/cloud/check_ef_tooling.py --no-build
dotnet test MiniPainterHub.Server.Tests/MiniPainterHub.Server.Tests.csproj -c Release --no-build --filter "Category!=SqlServer" --collect:"XPlat Code Coverage" --results-directory artifacts/test-results
pwsh ./tools/coverage/check-server-coverage.ps1 -CoverageRoot artifacts/test-results -AssemblyName MiniPainterHub.Server -Threshold 80
```

For load smoke, start a disposable development server with seeded accounts and use `dotnet run --project MiniPainterHub.LoadTests/MiniPainterHub.LoadTests.csproj -- --profile smoke --base-url http://127.0.0.1:5176`. [These scenarios](../../MiniPainterHub.LoadTests/Program.cs) include writes and uploads. Keep them off production.

## Review and delivery

- Suggested topic branch prefixes are `feature/`, `fix/`, `refactor/` and `docs-update/`. Follow any workspace-specific naming instructions.
- Keep commits focused. In the PR, explain the change, its purpose, validation results and any remaining risk.
- Follow [code style](<../20 Engineering/CODE_STYLE.md>) and [best practices](BEST_PRACTICES.md). Enforce permissions in services and synchronize shared contracts and callers.
- Update the owning note in the same change. Follow the [vault specification](<../00 Start Here/Vault Specification.md>) for structural changes.
