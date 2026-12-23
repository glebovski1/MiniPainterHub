# Release retention

Updated the [runbook](../../20%20Engineering/DEPLOYMENT.md#release-retention) and [roadmap](../../40%20Design/Product%20Roadmap.md#release-and-tooling-priorities) for the local two-release tag and read-only lifecycle check. The Azure check found no deletion policy on the release account. No workflow was dispatched and no production tag or Azure permission changed.

Azure confirmed the authorized `releaseprotection` hold on `minipainterhub-production-releases` at `2026-12-22T03:58:04Z`. The operator check now requires that specific active hold. Updated the runbook and marked P0.4 complete.
