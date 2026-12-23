# T1 verification boundaries

Pausing storage and reading from another database context exposed early publication. Checking only the final state would have missed it. Keep the [upload tests](../../../MiniPainterHub.Server.Tests/Controllers/PostsUploadTests.cs) for both failed writes and lost commit responses. Deleting files on every exception would break a successfully committed post.
