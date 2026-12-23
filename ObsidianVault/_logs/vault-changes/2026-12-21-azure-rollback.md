# Azure rollback retrieval

Recorded the verified P0.1 backup and the local P0.2 workflow changes in [Deployment](../../20%20Engineering/DEPLOYMENT.md#rollback) and the [roadmap](../../40%20Design/Product%20Roadmap.md#release-and-tooling-priorities). [Container access](../../20%20Engineering/DEPLOYMENT.md#rollback-container-access) documents the required reader grant for the production OIDC identity. Azure permissions remain unchanged during P0.2.

The solution build, cloud tests, Bash syntax checks and offline verification of the 599-file cutover package passed. No workflow was dispatched and no deployment was attempted.
