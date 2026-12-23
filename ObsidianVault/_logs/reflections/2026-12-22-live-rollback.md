# Live rollback evidence

Both packages passed provenance, manifest, ZIP and per-file checks. The restored ZIP SHA-256 was `8e9b41c0e892baf9c65407533ce91c940a61036a243efbfff0e66258c089dc0a`. The running server DLL SHA-256 was `ce5e2fd760e3974c7fc4129b570f7a264d332e62ff40f6d6f607b541f213b655` before and after the fault.

The first baseline read used the Azure SDK and the shared verifier during permission propagation. The standard workflow downloader independently retrieved the baseline and handled the candidate and final restore. Role changes can take time to reach Blob Storage. Check both assignment removal and loss of data access. The deleted test container is subject to the existing 30-day soft-delete policy.
