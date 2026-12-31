using MiniPainterHub.Common.DTOs;
using MiniPainterHub.Server.Entities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MiniPainterHub.Server.Features.Posts;

internal static class PostDtoMapper
{
    public static PostDto ToPostDto(Post post) =>
        new()
        {
            Id = post.Id,
            CreatedById = post.CreatedById,
            Title = post.Title,
            Content = post.Content,
            MiniatureName = post.MiniatureName,
            PaintsUsed = post.PaintsUsed,
            Techniques = post.Techniques,
            Difficulty = post.Difficulty,
            TimeSpent = post.TimeSpent,
            FeedbackQuestion = post.FeedbackQuestion,
            InspiredBy = post.InspiredBy,
            CreatedAt = post.CreatedUtc,
            AuthorName = ResolveDisplayName(post.CreatedBy?.UserName, post.CreatedBy?.Profile?.DisplayName),
            ImageUrl = post.Images
                .OrderBy(i => i.Id)
                .Where(i => !string.IsNullOrEmpty(i.ImageUrl))
                .Select(i => i.ImageUrl)
                .FirstOrDefault(),
            Images = post.Images
                .OrderBy(i => i.Id)
                .Select(i => new PostImageDto
                {
                    Id = i.Id,
                    ImageUrl = i.ImageUrl,
                    PreviewUrl = i.PreviewUrl,
                    ThumbnailUrl = i.ThumbnailUrl,
                    Width = i.Width,
                    Height = i.Height
                })
                .ToList(),
            Tags = MapTags(post.PostTags),
            Project = MapProject(post)
        };

    public static IQueryable<PostSummaryDto> SelectSummaries(this IQueryable<Post> posts) =>
        posts.Select(post => new
        {
            Post = post,
            Lead = post.Images.OrderBy(image => image.Id)
                .Select(image => new { image.ImageUrl, image.ThumbnailUrl, image.PreviewUrl, image.Width, image.Height })
                .FirstOrDefault()
        }).Select(row => new PostSummaryDto
        {
            Id = row.Post.Id,
            Title = row.Post.Title,
            Snippet = Snippet(row.Post.Content),
            MiniatureName = row.Post.MiniatureName,
            Techniques = row.Post.Techniques,
            Difficulty = row.Post.Difficulty,
            ImageUrl = row.Lead == null ? null : row.Lead.ImageUrl,
            ThumbnailUrl = row.Lead == null ? null : ResolveSummaryThumbnailUrl(
                row.Lead.ImageUrl, row.Lead.ThumbnailUrl, row.Lead.PreviewUrl),
            AuthorName = ResolveDisplayName(row.Post.CreatedBy.UserName,
                row.Post.CreatedBy.Profile == null ? null : row.Post.CreatedBy.Profile.DisplayName),
            AuthorId = row.Post.CreatedById,
            AuthorAvatarUrl = row.Post.CreatedBy.Profile != null && row.Post.CreatedBy.Profile.AvatarUrl != null ? row.Post.CreatedBy.Profile.AvatarUrl : row.Post.CreatedBy.AvatarUrl,
            PreviewUrl = row.Lead == null ? null : row.Lead.PreviewUrl,
            Width = row.Lead == null ? null : row.Lead.Width,
            Height = row.Lead == null ? null : row.Lead.Height,
            CreatedAt = row.Post.CreatedUtc,
            CommentCount = row.Post.Comments.Count(comment => !comment.IsDeleted),
            LikeCount = row.Post.Likes.Count,
            IsDeleted = row.Post.IsDeleted,
            Tags = row.Post.PostTags.OrderBy(pt => pt.Tag.DisplayName)
                .Select(pt => new TagDto { Name = pt.Tag.DisplayName, Slug = pt.Tag.Slug }).ToList(),
            Project = !row.Post.IsDeleted && row.Post.HobbyProjectEntry != null
                && !row.Post.HobbyProjectEntry.Project.IsHidden && row.Post.HobbyProjectEntry.Project.ArchivedUtc == null
                ? new HobbyProjectReferenceDto
                {
                    Id = row.Post.HobbyProjectEntry.Project.Id,
                    Title = row.Post.HobbyProjectEntry.Project.Title,
                    Status = row.Post.HobbyProjectEntry.Project.Status,
                    IsPublic = true
                }
                : null
        });

    public static PostSummaryDto ToPostSummaryDto(Post post, int commentCount, int likeCount)
    {
        var primaryImage = post.Images.OrderBy(i => i.Id).FirstOrDefault();

        return new()
        {
            Id = post.Id,
            Title = post.Title,
            Snippet = Snippet(post.Content),
            MiniatureName = post.MiniatureName,
            Techniques = post.Techniques,
            Difficulty = post.Difficulty,
            ImageUrl = primaryImage?.ImageUrl,
            ThumbnailUrl = ResolveSummaryThumbnailUrl(primaryImage?.ImageUrl, primaryImage?.ThumbnailUrl, primaryImage?.PreviewUrl),
            AuthorName = ResolveDisplayName(post.CreatedBy?.UserName, post.CreatedBy?.Profile?.DisplayName),
            AuthorId = post.CreatedById,
            AuthorAvatarUrl = post.CreatedBy?.Profile?.AvatarUrl ?? post.CreatedBy?.AvatarUrl,
            PreviewUrl = primaryImage?.PreviewUrl,
            Width = primaryImage?.Width,
            Height = primaryImage?.Height,
            CreatedAt = post.CreatedUtc,
            CommentCount = commentCount,
            LikeCount = likeCount,
            IsDeleted = post.IsDeleted,
            Tags = MapTags(post.PostTags),
            Project = MapProject(post)
        };
    }

    internal static string Snippet(string text)
    {
        const int limit = 100;
        if (text.Length <= limit)
        {
            return text;
        }

        var end = limit - 1;
        while (end > 0 && !char.IsWhiteSpace(text[end]))
        {
            end--;
        }

        if (end == 0)
        {
            end = char.IsHighSurrogate(text[limit - 2]) ? limit - 2 : limit - 1;
        }

        return text[..end].TrimEnd() + "…";
    }

    private static string? ResolveSummaryThumbnailUrl(string? imageUrl, string? thumbnailUrl, string? previewUrl)
    {
        if (IsUsableVariantUrl(thumbnailUrl, imageUrl)) return thumbnailUrl;
        if (IsUsableVariantUrl(previewUrl, imageUrl)) return previewUrl;
        return BuildThumbnailEndpointUrl(imageUrl);
    }

    private static bool IsUsableVariantUrl(string? candidateUrl, string? fullImageUrl) =>
        !string.IsNullOrWhiteSpace(candidateUrl)
        && !string.Equals(candidateUrl, fullImageUrl, StringComparison.OrdinalIgnoreCase);

    private static string? BuildThumbnailEndpointUrl(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
        {
            return null;
        }

        var path = imageUrl;
        if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri))
        {
            path = uri.AbsolutePath;
        }

        return path.StartsWith("/uploads/images/", StringComparison.OrdinalIgnoreCase)
            ? "/api/images/thumbnail?url=" + Uri.EscapeDataString(path)
            : null;
    }

    private static List<TagDto> MapTags(IEnumerable<PostTag> postTags) =>
        postTags
            .OrderBy(pt => pt.Tag.DisplayName)
            .Select(pt => new TagDto
            {
                Name = pt.Tag.DisplayName,
                Slug = pt.Tag.Slug
            })
            .ToList();

    public static string ResolveDisplayName(string? userName, string? profileDisplayName) =>
        string.IsNullOrWhiteSpace(profileDisplayName) ? (userName ?? string.Empty) : profileDisplayName;

    private static HobbyProjectReferenceDto? MapProject(Post post)
    {
        var project = post.HobbyProjectEntry?.Project;
        return project is null || project.IsHidden || project.ArchivedUtc.HasValue || post.IsDeleted
            ? null
            : new HobbyProjectReferenceDto
            {
                Id = project.Id,
                Title = project.Title,
                Status = project.Status,
                MilestoneLabel = post.HobbyProjectEntry?.MilestoneLabel,
                IsPublic = true
            };
    }
}
