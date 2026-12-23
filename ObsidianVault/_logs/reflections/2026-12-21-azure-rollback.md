# Azure rollback verification boundaries

The original backup passed live readback under temporary operator access. The P0.2 checks exercised the local workflow command with simulated Blob Storage and the real pinned bytes. These results do not establish the deployment identity's access. Verify its container-scoped reader grant before a live rehearsal.

The next release must also be archived before its tag becomes the rollback reference. Track automatic archiving, retention and an isolated rollback rehearsal separately in the [roadmap](../../40%20Design/Product%20Roadmap.md#release-and-tooling-priorities).
