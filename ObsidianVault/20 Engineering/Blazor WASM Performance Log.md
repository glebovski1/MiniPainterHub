# Blazor WebAssembly performance

Use this note when changing startup, caching, the feed or the image viewer. Record new measurements with the revision, route, data, viewport, environment and cache state. Update the commands when [package scripts](../../e2e/package.json) change.

## Measure distinct user experiences

Run from the repository root after [browser setup](../../e2e/README.md). Use disposable data for local performance runs.

| Question | Command | Inspect |
| --- | --- | --- |
| How soon can a new visitor see the artwork? | `npm --prefix e2e run audit:lighthouse` | Verify the intended content loaded. Check image discovery, transfer size, LCP and main-thread blocking. |
| How fast are interactions and return visits? | `npm --prefix e2e run perf:runtime` and `npm --prefix e2e run perf:cached` | Compare boot, route changes, repeat downloads and long tasks. |
| Does the feed scroll smoothly? | `npm --prefix e2e run perf:scroll` | Inspect frame times, dropped frames, layout shifts and expensive paint effects. |
| Does the viewer stay responsive? | `npm --prefix e2e run perf:viewer` | Measure open time, image switches, resize, zoom and thumbnail geometry. |

`npm --prefix e2e run perf:all` runs the suite in sequence. For visual changes also use the [UI quality playbook](<../30 Process/UI_QUALITY_PLAYBOOK.md>).

## What to protect

- The [server fallback](../../MiniPainterHub.Server/Infrastructure/Startup/PublicSeoEndpoints.cs) supplies an HTML snapshot and metadata. Blazor loads the interactive view. Check the initial response and the rendered page separately. A fast loading placeholder alone says little about time to artwork.
- Reserve image dimensions. Prioritize only the main visible image, start with a preview when appropriate and retain full quality for zoom. Check network requests before adding preload or lazy loading.
- Test cache headers against [the static asset policy](../../MiniPainterHub.Server/Infrastructure/Startup/StaticAssetPipeline.cs). Check new deployments with a previously warmed browser. Keep private responses out of shared caches.
- Compare startup size, first render and runtime smoothness before adopting AOT or changing assembly loading. See the [.NET upgrade notes](DOTNET_10_UPGRADE.md).

## Historical baseline

The [May 2026 measurements and investigation](<../_archive/2026-12-21/May 2026 WASM measurements.md>) found a late, large image on `/posts/10` and expensive viewer repaints. Those scores predate the Linux cutover and later media changes. Remeasure before drawing conclusions about current production performance.
