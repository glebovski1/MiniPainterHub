# Checking the loader across releases

The [server tests](../../../MiniPainterHub.Server.Tests/Infrastructure/StaticAssetHeadersTests.cs) verify the origin policy and the files in the current build. The [release check](../../20%20Engineering/DEPLOYMENT.md#check-the-startup-cache) also needs a second loader request with a cookie to expose stale copies at the edge.
