# Recovery boundaries

The [runbook](<../../20 Engineering/Recovery Runbook.md>) separates the GitHub artifact lifetime from the release gate and Azure's restore windows. It calls out billable operations before recovery and tells operators to match SQL references to the actual image keys. Documentation checks cannot establish that live restores succeed. P0.8 remains open.
