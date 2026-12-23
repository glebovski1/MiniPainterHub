# Test the same URLs after comment writes

Use a one-item thread page with multiple comments to distinguish total count from page length. Repeat the same anonymous reads after each write to exercise cached responses. Keep the [API regression](../../../MiniPainterHub.Server.Tests/Controllers/HobbyProjectCrossCuttingControllerTests.cs) alongside the SQL-backed browser test.
