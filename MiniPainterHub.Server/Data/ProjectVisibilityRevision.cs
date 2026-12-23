using System.Threading;

namespace MiniPainterHub.Server.Data;

// Project visibility affects the sitemap and cards. Comment visibility affects only cards.
// Late writes from requests started before a visibility change retain their old generation.
public sealed class ProjectVisibilityRevision
{
    private long _value;
    private long _commentRevision;
    public long CommentRevision => Interlocked.Read(ref _commentRevision);
    internal void AdvanceComments() => Interlocked.Increment(ref _commentRevision);

    public long Value => Interlocked.Read(ref _value);
    internal void Advance() => Interlocked.Increment(ref _value);
}
