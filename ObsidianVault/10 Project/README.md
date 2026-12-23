# Roll & Paint developer overview

Roll & Paint is the product name. MiniPainterHub is the solution and repository name. Start here for product boundaries and local demo data. Update this note when a workflow ships or the seed command changes.

See the [screenshot tour and local startup](../../README.md), [source map](project_structure.txt), [architecture](<../20 Engineering/ARCHITECTURE.md>) and [roadmap](<../40 Design/Product Roadmap.md>) for details.

## What painters can do

| Workflow | Available today |
| --- | --- |
| Accounts | Register by email, confirm the address and sign in. Google and Discord appear when enabled by the server. Manage linked methods and add a local password. |
| Publishing | Write posts with photos, tags and optional recipe fields. Add comments, image marks and likes. Inspect artwork in the rich viewer. |
| Projects | Link posts to a painting diary, label milestones, choose a cover and order a showcase. Owners can manage empty and archived projects. |
| Discovery | Search posts, public projects, people and tags. Browse the separate guide library, write illustrated steps and read staff announcements. |
| Community | Edit a profile and avatar, follow painters, browse the following feed and exchange direct messages. |
| Support and moderation | Signed-in users can open tickets and report content. Moderators and admins review reports and audit actions. Admins also handle tickets, site controls, suspensions and news. |

The [roadmap](../40%20Design/Product%20Roadmap.md#proposed-improvements) distinguishes proposals such as recipe search and password recovery from delivered features.

## Demo data

Normal Development startup runs `DataSeeder`. Use the separate command below only to rebuild a disposable portfolio dataset with the repository's [demo assets](../../assets/dev-seed/).

**This command deletes the configured development database and local image directory before reseeding.** Stop the app first. Verify `ConnectionStrings:DefaultConnection`, local image storage and any `appsettings.Local*.json` overrides. Choose a persistent local SQL database to keep the fixtures after the command exits.

Run from the repository root in PowerShell.

```powershell
Push-Location MiniPainterHub.Server
try {
    dotnet run --launch-profile http -- --seed-dev-content `
        --avatars-dir ..\assets\dev-seed\avatars `
        --post-images-dir ..\assets\dev-seed\post-images
} finally {
    Pop-Location
}
```

Restart the app using the [local startup steps](../../README.md#run-locally). The [development seeder](../../MiniPainterHub.Server/Data/DevelopmentContentSeeder.cs) builds users, artwork, comments, follows, conversations and projects. For an avatar refresh only, use `--generate-dev-avatars --avatars-dir <path>` from the server directory.

The seed command prints local account details. The development password keys for `admin`, `user`, `studiomod` and the portfolio painters live under `DevelopmentSeedCredentials` in [development settings](../../MiniPainterHub.Server/appsettings.Development.json). Keep seed credentials and local confirmation links out of hosted environments and shared logs.

## Verification

Use the [contributor checks](<../30 Process/CONTRIBUTING.md>) for builds and tests, [browser setup](../../e2e/README.md) for isolated smoke tests and the [visual asset index](<../50 Visual Assets/README.md>) for screenshot provenance.
