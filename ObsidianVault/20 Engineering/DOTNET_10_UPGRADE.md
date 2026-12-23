# .NET 10 upgrade notes

**Migration complete.** All six projects in [the solution](../../MiniPainterHub.sln) target `net10.0`. Use this note for SDK, dependency, EF tooling or Blazor boot changes. Update the compatibility notes when those boundaries change.

## Version sources

- [global.json](../../global.json) selects the SDK and roll-forward policy. Use `dotnet --version` from the repository root to check local resolution.
- [Directory.Packages.props](../../Directory.Packages.props) owns package pins. The current stack includes EF Core 10, bUnit 2 and Magick.NET. Run `dotnet list MiniPainterHub.sln package --outdated --include-transitive` for a fresh inventory before planning upgrades.
- [CI](../../.github/workflows/ci.yml) selects the build SDK and seals framework-dependent packages. [Deploy](../../.github/workflows/deploy.yml) consumes a tested Linux package. Check hosted runtime compatibility when changing the target framework.

## Compatibility checks

1. **Blazor boot.** [The WebApp project](../../MiniPainterHub.WebApp/MiniPainterHub.WebApp.csproj) lazy-loads messaging dependencies. Keep form validation, expression and JSON dependencies available during startup. Test a published build with a cold browser and again with a previously warmed service worker. Open messages after a direct route load.
2. **Persistence.** Run the [EF tooling check](../30%20Process/CONTRIBUTING.md#ef-tooling-check). Record the executing CLI version and pending-model result in migration reviews.
3. **Model parity.** The [design-time factory](../../MiniPainterHub.Server/Data/AppDbContextFactory.cs) constructs its own context. A clean comparison with the migration snapshot cannot establish parity with [runtime registration](../../MiniPainterHub.Server/Infrastructure/Startup/ServiceRegistration.cs) or a deployed schema. The [Identity mismatch](../40%20Design/Product%20Roadmap.md#technical-improvements) remains open. Four login and token columns have design-time lengths of 450 versus 128 at runtime. Check existing values before considering narrower columns.
4. **Application behavior.** Exercise registration, sign-in, token expiry, authenticated HTTP and SignalR calls, OpenAPI output, image processing and cleanup. Confirm the native media library and policy files in each published package.

## EF tooling upgrades

The [server manifest](../../MiniPainterHub.Server/.config/dotnet-tools.json) pins `dotnet-ef` 10.0.14 with roll-forward disabled. The [shared helper](../../tools/cloud/check_ef_tooling.py) reads the exact `Microsoft.EntityFrameworkCore` version from [central package settings](../../Directory.Packages.props). It checks both the pin and the actual local executable. The .NET SDK and global tools have independent versions.

1. Review the runtime, design, provider and related EF package pins together. Update the central packages and server CLI pin in the same change. The helper compares only the base EF Core package with the CLI.
2. Run the [contributor check](../30%20Process/CONTRIBUTING.md#ef-tooling-check) with a fresh build. Investigate restore errors or model differences before proceeding. Keep any schema changes under separate review.
3. Include the helper, manifest and [CI workflow](../../.github/workflows/ci.yml) when publishing. Verify the Linux build job reports the expected version and checks the model after the Release build. Keep the separate SQL Server migration and constraint tests.

### P2 local validation

**22 December 2026.** An isolated Windows source copy with an empty global tool list resolved 10.0.14. Both the developer command and CI command reported no pending design-time changes. A stale 8.0.8 manifest failed before restore. Simulated restore failure, executing-version mismatch and pending changes also failed the check.

The Release build produced zero warnings and errors. All 541 non-SQL Server tests and 345 WebApp tests passed. The generated idempotent SQL script covered all 22 migrations and was never applied. Hashes matched for all 44 files in the migrations directory, including the snapshot. The machine's global EF CLI stayed at 10.0.8.

The revised CI step remains unpublished. This run did not execute hosted CI or SQL Server integration tests. Script generation alone cannot verify migration execution against existing data.

## Validation

Run the [build, formatting, SQL, component and coverage checks](<../30 Process/CONTRIBUTING.md>), `dotnet list MiniPainterHub.sln package --vulnerable --include-transitive`, [browser smoke](../../e2e/README.md) and [UI review](<../30 Process/UI_QUALITY_PLAYBOOK.md>). Use the [performance guide](<Blazor WASM Performance Log.md>) for startup changes.
