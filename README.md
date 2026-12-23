# Roll & Paint

> A focused social platform for miniature painters to share finished work, document projects, exchange techniques, and find inspiration.

MiniPainterHub is the repository behind **Roll & Paint**. The screenshots in this tour were captured in August 2026 with seeded miniature photography.

![The Roll & Paint home feed, showing painted miniatures and hobby activity](<ObsidianVault/50 Visual Assets/Portfolio Screenshots/01-home-feed.png>)

## What painters can do

- **Share finished work and WIP updates** with photos, tags, descriptions, paint recipes, techniques, and links to a larger project.
- **Run hobby projects** as a dedicated space for a campaign, army, collection, or series of miniatures.
- **Publish and explore guides** for techniques, tools, and hobby knowledge alongside community posts.
- **Discover people and ideas** by searching posts, projects, painters and tags. Browse painting guides in their own library.
- **Connect directly** in a compact messaging experience designed around hobby conversations.
- **Ask for help** through private support tickets and read staff replies in the app.
- **Moderate responsibly** with a consolidated report inbox and the tools needed to review community issues.

## Product tour

### Create a post with useful hobby context

Add photos, the miniature name, paints, techniques, difficulty, time spent and tags. Link the post to a project and label the milestone.

![Roll & Paint post composer with miniature details, tags, project fields, and recipe controls](<ObsidianVault/50 Visual Assets/Portfolio Screenshots/02-create-post.png>)

### Give each piece a story

Post pages keep the image, process notes, reactions, comments, recipe, and project context together.

![A Roll & Paint post detail page with a miniature photograph, comments, and hobby metadata](<ObsidianVault/50 Visual Assets/Portfolio Screenshots/03-post-details.png>)

### Inspect the painting up close

An unobtrusive image viewer lets painters study brushwork and details without losing the context of the community feed.

![Dark Roll & Paint image viewer displaying a detailed painted miniature](<ObsidianVault/50 Visual Assets/Portfolio Screenshots/04-rich-viewer.png>)

### Find a technique, project, or painter

Search matches post titles, text and tags. Project results also match details such as game system and faction. Paint recipe fields and guide contents are outside global search.

![Roll & Paint search results across posts, people, tags, and projects](<ObsidianVault/50 Visual Assets/Portfolio Screenshots/05-search-discovery.png>)

### Keep conversations human

Direct messages provide a quieter place to exchange feedback, ideas, and hobby questions.

![Roll & Paint direct messages showing a miniature-painting conversation](<ObsidianVault/50 Visual Assets/Portfolio Screenshots/06-messages.png>)

### Support a healthy community

Moderators can review reports through a single inbox, making it easier to act consistently and keep discussions welcoming.

![Roll & Paint moderation inbox listing reported community content](<ObsidianVault/50 Visual Assets/Portfolio Screenshots/07-admin-reports.png>)

## Engineering highlights

ASP.NET Core 10 hosts the Blazor WebAssembly client and API. EF Core and Identity use SQL Server. SignalR delivers chat updates. Magick.NET processes uploaded images for local storage or Azure Blob Storage.

## Run locally

Use the [pinned .NET SDK](global.json). Windows defaults to SQL Server LocalDB. Linux development falls back to EF InMemory when the configured connection targets LocalDB, so data disappears on restart. Use a dedicated local SQL Server database for persistent data or migration testing.

From the repository root, run the following commands and open [the app](http://localhost:5176/).

```powershell
dotnet restore MiniPainterHub.sln
dotnet run --project MiniPainterHub.Server --launch-profile http
```

The development server migrates and seeds its database on startup. Check the effective connection and any `appsettings.Local*.json` overrides first. The default development settings allow database recreation on a legacy Identity schema conflict.

For the optional **destructive demo reset**, see [development data and accounts](ObsidianVault/10%20Project/README.md#demo-data). For browser tests, see [E2E setup](e2e/README.md).

## Project documentation

- [Project overview and demo data](<ObsidianVault/10 Project/README.md>)
- [Architecture](<ObsidianVault/20 Engineering/ARCHITECTURE.md>)
- [Deployment notes](<ObsidianVault/20 Engineering/DEPLOYMENT.md>)
- [Screenshot provenance and visual asset index](<ObsidianVault/50 Visual Assets/README.md>)
- [Full screenshot folder](<ObsidianVault/50 Visual Assets/Portfolio Screenshots/>)

For repository conventions and durable project context, start with [Agent Navigation](<ObsidianVault/00 Start Here/Agent Navigation.md>). Root compatibility pointers remain at [AGENT.md](AGENT.md) and [AGENTS.md](AGENTS.md).
