# Documentation review · December 21, 2026

Reviewed project guidance against the local working tree, package manifests, server startup, API and client routes, browser harness, CI and deployment workflow. This review changed documentation only. [Roadmap priorities and proposals](<../../40 Design/Product Roadmap.md>) are unchanged.

## Changes

- [Agent Navigation](<../../00 Start Here/Agent Navigation.md>) and [Project Index](<../../00 Start Here/Project Index.md>) now route product, setup, testing and performance questions directly to the owning notes.
- [Local startup](../../../README.md#run-locally), [demo reset](../../10%20Project/README.md#demo-data) and [browser setup](../../../e2e/README.md) distinguish persistent SQL, Linux InMemory fallback and disposable databases. The product tour now describes the actual search scope and Magick.NET processing.
- [Architecture](<../../20 Engineering/ARCHITECTURE.md>) and [.NET notes](<../../20 Engineering/DOTNET_10_UPGRADE.md>) cover the implemented pipeline, current service boundaries, model checks and tooling mismatch. [Contributor checks](<../../30 Process/CONTRIBUTING.md>) consolidate the build and test commands.
- [Deployment](../../20%20Engineering/DEPLOYMENT.md#rollback) records the missing GitHub artifact listing for the cutover CI run. The release workflow, deployment tag and hosted settings were untouched. Live Azure settings and local recovery files were outside this review.
- The full [Linux migration record](<../../_archive/2026-12-21/Linux migration plan and execution.md>) and [May performance measurements](<../../_archive/2026-12-21/May 2026 WASM measurements.md>) remain available. Their previous paths now hold short guides. [Historical docs](../../../docs/README.md) point to current guidance.

## Review evidence

The 32 Markdown and text files in the numbered vault folders plus the repository, docs and e2e READMEs went from 31,057 to 14,818 whitespace-separated words. This measures active reference text and excludes archives, templates and logs. Checks covered document references, local links, headings, image paths, npm script names and PowerShell example syntax. The application and deployment commands were not run.
