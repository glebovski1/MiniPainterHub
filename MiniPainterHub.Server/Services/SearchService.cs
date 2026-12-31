using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.Server.Data;
using MiniPainterHub.Server.Exceptions;
using MiniPainterHub.Server.Features.Pagination;
using MiniPainterHub.Server.Features.Tags;
using MiniPainterHub.Server.Features.Posts;
using MiniPainterHub.Server.Entities;
using MiniPainterHub.Server.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MiniPainterHub.Server.Services
{
    public sealed class SearchService : ISearchService
    {
        private const int OverviewTake = 5;
        private const string LikeEscape = "\\";
        private static readonly TimeSpan SearchCacheDuration = TimeSpan.FromSeconds(15);
        private readonly AppDbContext _appDbContext;
        private readonly IMemoryCache? _cache;

        public SearchService(AppDbContext appDbContext, IMemoryCache? cache = null)
        {
            _appDbContext = appDbContext;
            _cache = cache;
        }

        public Task<SearchTagResultDto[]> GetPopularTagsAsync(CancellationToken cancellationToken = default) =>
            _appDbContext.Tags.AsNoTracking()
                .Select(tag => new SearchTagResultDto
                {
                    Name = tag.DisplayName,
                    Slug = tag.Slug,
                    PostCount = tag.PostTags.Count(link => !link.Post.IsDeleted)
                })
                .Where(tag => tag.PostCount > 0)
                .OrderByDescending(tag => tag.PostCount)
                .ThenBy(tag => tag.Name)
                .Take(8)
                .ToArrayAsync(cancellationToken);

        public async Task<SearchOverviewDto> GetOverviewAsync(string? query, CancellationToken cancellationToken = default)
        {
            if (!HasSearchTerm(query))
            {
                return new SearchOverviewDto();
            }

            var normalizedQuery = TagTextUtilities.NormalizeText(query!);
            var posts = await GetOverviewPostsAsync(normalizedQuery, cancellationToken);
            var projects = await GetOverviewProjectsAsync(normalizedQuery, cancellationToken);
            var users = await GetOverviewUsersAsync(normalizedQuery, cancellationToken);
            var tags = await GetOverviewTagsAsync(normalizedQuery, cancellationToken);

            var result = new SearchOverviewDto
            {
                Posts = posts,
                Projects = projects,
                Users = users,
                Tags = tags
            };
            return result;
        }

        public async Task<PagedResult<HobbyProjectSummaryDto>> SearchProjectsAsync(
            string? query,
            int page,
            int pageSize,
            CancellationToken cancellationToken = default)
        {
            ValidatePaging(page, pageSize);
            if (!HasSearchTerm(query))
            {
                return EmptyPage<HobbyProjectSummaryDto>(page, pageSize);
            }

            var normalizedQuery = TagTextUtilities.NormalizeText(query!);
            var containsPattern = CreateContainsPattern(normalizedQuery);
            var startsPattern = CreateStartsPattern(normalizedQuery);
            var candidates = HobbyProjectService.PublicProjects(_appDbContext)
                .Select(project => new SearchProjectCandidate
                {
                    Id = project.Id,
                    TitleStartsMatch = EF.Functions.Like(project.Title.ToLower(), startsPattern, LikeEscape),
                    TitleContainsMatch = EF.Functions.Like(project.Title.ToLower(), containsPattern, LikeEscape),
                    DescriptionContainsMatch = EF.Functions.Like(project.Description.ToLower(), containsPattern, LikeEscape),
                    MetadataContainsMatch = EF.Functions.Like((project.GameSystem ?? string.Empty).ToLower(), containsPattern, LikeEscape)
                        || EF.Functions.Like((project.FactionTheme ?? string.Empty).ToLower(), containsPattern, LikeEscape)
                        || EF.Functions.Like((project.Goal ?? string.Empty).ToLower(), containsPattern, LikeEscape),
                    OwnerContainsMatch = EF.Functions.Like(
                        ((project.OwnerUser.Profile != null ? project.OwnerUser.Profile.DisplayName : null)
                            ?? project.OwnerUser.DisplayName
                            ?? project.OwnerUser.UserName
                            ?? string.Empty).ToLower(),
                        containsPattern,
                        LikeEscape),
                    UpdatedUtc = project.UpdatedUtc
                })
                .Where(project =>
                    project.TitleContainsMatch
                    || project.DescriptionContainsMatch
                    || project.MetadataContainsMatch
                    || project.OwnerContainsMatch);

            var totalCount = await candidates.CountAsync(cancellationToken);
            var pageIds = await candidates
                .OrderByDescending(project => project.TitleStartsMatch)
                .ThenByDescending(project => project.TitleContainsMatch)
                .ThenByDescending(project => project.DescriptionContainsMatch)
                .ThenByDescending(project => project.MetadataContainsMatch)
                .ThenByDescending(project => project.OwnerContainsMatch)
                .ThenByDescending(project => project.UpdatedUtc)
                .ThenByDescending(project => project.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(project => project.Id)
                .ToListAsync(cancellationToken);

            if (pageIds.Count == 0)
            {
                return CreatePage(Array.Empty<HobbyProjectSummaryDto>(), totalCount, page, pageSize);
            }

            var projects = await LoadProjectSummariesAsync(pageIds, cancellationToken);

            var items = pageIds
                .Where(projects.ContainsKey)
                .Select(projectId => projects[projectId])
                .ToList();
            var result = CreatePage(items, totalCount, page, pageSize);
            return result;
        }

        public async Task<PagedResult<PostSummaryDto>> SearchPostsAsync(string? query, string? tagSlug, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            ValidatePaging(page, pageSize);

            var hasSearchTerm = HasSearchTerm(query);
            var normalizedQuery = hasSearchTerm ? TagTextUtilities.NormalizeText(query!) : string.Empty;
            var normalizedTagSlug = string.IsNullOrWhiteSpace(tagSlug) ? null : tagSlug.Trim().ToLowerInvariant();

            if (!hasSearchTerm && string.IsNullOrWhiteSpace(normalizedTagSlug))
            {
                return EmptyPage<PostSummaryDto>(page, pageSize);
            }

            var containsPattern = CreateContainsPattern(normalizedQuery);

            var postsQuery = _appDbContext.Posts
                .AsNoTracking()
                .Where(p => !p.IsDeleted);

            if (!string.IsNullOrWhiteSpace(normalizedTagSlug))
            {
                postsQuery = postsQuery.Where(p => p.PostTags.Any(pt => pt.Tag.Slug == normalizedTagSlug));
            }

            if (hasSearchTerm)
            {
                postsQuery = postsQuery.Where(p =>
                    EF.Functions.Like(p.Title.ToLower(), containsPattern, LikeEscape)
                    || EF.Functions.Like(p.Content.ToLower(), containsPattern, LikeEscape)
                    || p.PostTags.Any(pt => EF.Functions.Like(pt.Tag.NormalizedName, containsPattern, LikeEscape)));
            }

            var totalCount = await postsQuery.CountAsync(cancellationToken);
            var items = await RankPosts(postsQuery, normalizedQuery, hasSearchTerm)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .SelectSummaries()
                .ToListAsync(cancellationToken);

            return CreatePage(items, totalCount, page, pageSize);
        }

        private static IOrderedQueryable<Post> RankPosts(IQueryable<Post> posts, string normalizedQuery, bool hasSearchTerm)
        {
            var startsPattern = CreateStartsPattern(normalizedQuery);
            var containsPattern = CreateContainsPattern(normalizedQuery);
            return posts
                .OrderByDescending(p => hasSearchTerm && p.PostTags.Any(pt => pt.Tag.NormalizedName == normalizedQuery))
                .ThenByDescending(p => hasSearchTerm && EF.Functions.Like(p.Title.ToLower(), startsPattern, LikeEscape))
                .ThenByDescending(p => hasSearchTerm && EF.Functions.Like(p.Title.ToLower(), containsPattern, LikeEscape))
                .ThenByDescending(p => hasSearchTerm && EF.Functions.Like(p.Content.ToLower(), containsPattern, LikeEscape))
                .ThenByDescending(p => hasSearchTerm && p.PostTags.Any(pt => EF.Functions.Like(pt.Tag.NormalizedName, containsPattern, LikeEscape)))
                .ThenByDescending(p => p.CreatedUtc)
                .ThenByDescending(p => p.Id);
        }

        public async Task<PagedResult<UserListItemDto>> SearchUsersAsync(string? query, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            ValidatePaging(page, pageSize);
            if (!HasSearchTerm(query))
            {
                return EmptyPage<UserListItemDto>(page, pageSize);
            }

            var normalizedQuery = TagTextUtilities.NormalizeText(query!);
            var containsPattern = CreateContainsPattern(normalizedQuery);
            var startsPattern = CreateStartsPattern(normalizedQuery);

            var usersQuery = _appDbContext.Users
                .AsNoTracking()
                .Select(u => new SearchUserCandidate
                {
                    SearchDisplayName = ((u.Profile != null ? u.Profile.DisplayName : null) ?? u.DisplayName ?? u.UserName ?? string.Empty).ToLower(),
                    SearchUserName = (u.UserName ?? string.Empty).ToLower(),
                    SearchBio = ((u.Profile != null ? u.Profile.Bio : null) ?? string.Empty).ToLower(),
                    User = new UserListItemDto
                    {
                        UserId = u.Id,
                        UserName = u.UserName ?? string.Empty,
                        DisplayName = u.Profile != null && !string.IsNullOrWhiteSpace(u.Profile.DisplayName)
                            ? u.Profile.DisplayName
                            : (u.DisplayName ?? u.UserName ?? string.Empty),
                        AvatarUrl = u.Profile != null && !string.IsNullOrWhiteSpace(u.Profile.AvatarUrl)
                            ? u.Profile.AvatarUrl
                            : u.AvatarUrl
                    }
                })
                .Where(u =>
                    EF.Functions.Like(u.SearchDisplayName, containsPattern, LikeEscape)
                    || EF.Functions.Like(u.SearchUserName, containsPattern, LikeEscape)
                    || EF.Functions.Like(u.SearchBio, containsPattern, LikeEscape));

            var totalCount = await usersQuery.CountAsync(cancellationToken);
            var items = await usersQuery
                .OrderByDescending(u => EF.Functions.Like(u.SearchDisplayName, startsPattern, LikeEscape))
                .ThenByDescending(u => EF.Functions.Like(u.SearchDisplayName, containsPattern, LikeEscape))
                .ThenByDescending(u => EF.Functions.Like(u.SearchUserName, startsPattern, LikeEscape))
                .ThenByDescending(u => EF.Functions.Like(u.SearchUserName, containsPattern, LikeEscape))
                .ThenByDescending(u => EF.Functions.Like(u.SearchBio, containsPattern, LikeEscape))
                .ThenBy(u => u.User.DisplayName)
                .ThenBy(u => u.User.UserName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(u => u.User)
                .ToListAsync(cancellationToken);

            return CreatePage(items, totalCount, page, pageSize);
        }

        public async Task<PagedResult<SearchTagResultDto>> SearchTagsAsync(string? query, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            ValidatePaging(page, pageSize);
            if (!HasSearchTerm(query))
            {
                return EmptyPage<SearchTagResultDto>(page, pageSize);
            }

            var normalizedQuery = TagTextUtilities.NormalizeText(query!);
            var cacheKey = CreateCacheKey("tags", normalizedQuery, page, pageSize);
            if (TryGetCached(cacheKey, out PagedResult<SearchTagResultDto>? cachedTags))
            {
                return cachedTags!;
            }

            var containsPattern = CreateContainsPattern(normalizedQuery);
            var startsPattern = CreateStartsPattern(normalizedQuery);

            var tagsQuery = _appDbContext.Tags
                .AsNoTracking()
                .Select(t => new SearchTagCandidate
                {
                    NormalizedName = t.NormalizedName,
                    Slug = t.Slug,
                    Tag = new SearchTagResultDto
                    {
                        Name = t.DisplayName,
                        Slug = t.Slug,
                        PostCount = t.PostTags.Count(pt => !pt.Post.IsDeleted)
                    }
                })
                .Where(t =>
                    EF.Functions.Like(t.NormalizedName, containsPattern, LikeEscape)
                    || EF.Functions.Like(t.Slug, containsPattern, LikeEscape));

            var totalCount = await tagsQuery.CountAsync(cancellationToken);
            var items = await tagsQuery
                .OrderByDescending(t => t.NormalizedName == normalizedQuery)
                .ThenByDescending(t => EF.Functions.Like(t.NormalizedName, startsPattern, LikeEscape))
                .ThenByDescending(t => EF.Functions.Like(t.NormalizedName, containsPattern, LikeEscape))
                .ThenByDescending(t => t.Tag.PostCount)
                .ThenBy(t => t.Tag.Name)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(t => t.Tag)
                .ToListAsync(cancellationToken);

            var result = CreatePage(items, totalCount, page, pageSize);
            SetCache(cacheKey, result);
            return result;
        }

        private async Task<List<PostSummaryDto>> GetOverviewPostsAsync(string normalizedQuery, CancellationToken cancellationToken)
        {
            var containsPattern = CreateContainsPattern(normalizedQuery);
            var posts = _appDbContext.Posts
                .AsNoTracking()
                .Where(post => !post.IsDeleted
                    && (EF.Functions.Like(post.Title.ToLower(), containsPattern, LikeEscape)
                        || EF.Functions.Like(post.Content.ToLower(), containsPattern, LikeEscape)
                        || post.PostTags.Any(postTag => EF.Functions.Like(postTag.Tag.NormalizedName, containsPattern, LikeEscape))));
            return await RankPosts(posts, normalizedQuery, hasSearchTerm: true)
                .Take(OverviewTake)
                .SelectSummaries()
                .ToListAsync(cancellationToken);
        }

        private async Task<List<HobbyProjectSummaryDto>> GetOverviewProjectsAsync(string normalizedQuery, CancellationToken cancellationToken)
        {
            var containsPattern = CreateContainsPattern(normalizedQuery);
            var startsPattern = CreateStartsPattern(normalizedQuery);
            var ids = await HobbyProjectService.PublicProjects(_appDbContext)
                .Select(project => new SearchProjectCandidate
                {
                    Id = project.Id,
                    TitleStartsMatch = EF.Functions.Like(project.Title.ToLower(), startsPattern, LikeEscape),
                    TitleContainsMatch = EF.Functions.Like(project.Title.ToLower(), containsPattern, LikeEscape),
                    DescriptionContainsMatch = EF.Functions.Like(project.Description.ToLower(), containsPattern, LikeEscape),
                    MetadataContainsMatch = EF.Functions.Like((project.GameSystem ?? string.Empty).ToLower(), containsPattern, LikeEscape)
                        || EF.Functions.Like((project.FactionTheme ?? string.Empty).ToLower(), containsPattern, LikeEscape)
                        || EF.Functions.Like((project.Goal ?? string.Empty).ToLower(), containsPattern, LikeEscape),
                    OwnerContainsMatch = EF.Functions.Like(
                        ((project.OwnerUser.Profile != null ? project.OwnerUser.Profile.DisplayName : null)
                            ?? project.OwnerUser.DisplayName
                            ?? project.OwnerUser.UserName
                            ?? string.Empty).ToLower(),
                        containsPattern,
                        LikeEscape),
                    UpdatedUtc = project.UpdatedUtc
                })
                .Where(project => project.TitleContainsMatch
                    || project.DescriptionContainsMatch
                    || project.MetadataContainsMatch
                    || project.OwnerContainsMatch)
                .OrderByDescending(project => project.TitleStartsMatch)
                .ThenByDescending(project => project.TitleContainsMatch)
                .ThenByDescending(project => project.DescriptionContainsMatch)
                .ThenByDescending(project => project.MetadataContainsMatch)
                .ThenByDescending(project => project.OwnerContainsMatch)
                .ThenByDescending(project => project.UpdatedUtc)
                .ThenByDescending(project => project.Id)
                .Take(OverviewTake)
                .Select(project => project.Id)
                .ToListAsync(cancellationToken);

            if (ids.Count == 0)
            {
                return new List<HobbyProjectSummaryDto>();
            }

            var projects = await LoadProjectSummariesAsync(ids, cancellationToken);
            return ids.Where(projects.ContainsKey).Select(id => projects[id]).ToList();
        }

        private async Task<List<UserListItemDto>> GetOverviewUsersAsync(string normalizedQuery, CancellationToken cancellationToken)
        {
            var containsPattern = CreateContainsPattern(normalizedQuery);
            var startsPattern = CreateStartsPattern(normalizedQuery);
            return await _appDbContext.Users
                .AsNoTracking()
                .Select(user => new SearchUserCandidate
                {
                    SearchDisplayName = ((user.Profile != null ? user.Profile.DisplayName : null) ?? user.DisplayName ?? user.UserName ?? string.Empty).ToLower(),
                    SearchUserName = (user.UserName ?? string.Empty).ToLower(),
                    SearchBio = ((user.Profile != null ? user.Profile.Bio : null) ?? string.Empty).ToLower(),
                    User = new UserListItemDto
                    {
                        UserId = user.Id,
                        UserName = user.UserName ?? string.Empty,
                        DisplayName = user.Profile != null && user.Profile.DisplayName != null
                            ? user.Profile.DisplayName
                            : user.DisplayName ?? user.UserName ?? string.Empty,
                        AvatarUrl = user.Profile != null && user.Profile.AvatarUrl != null
                            ? user.Profile.AvatarUrl
                            : user.AvatarUrl
                    }
                })
                .Where(user => EF.Functions.Like(user.SearchDisplayName, containsPattern, LikeEscape)
                    || EF.Functions.Like(user.SearchUserName, containsPattern, LikeEscape)
                    || EF.Functions.Like(user.SearchBio, containsPattern, LikeEscape))
                .OrderByDescending(user => EF.Functions.Like(user.SearchDisplayName, startsPattern, LikeEscape))
                .ThenByDescending(user => EF.Functions.Like(user.SearchDisplayName, containsPattern, LikeEscape))
                .ThenByDescending(user => EF.Functions.Like(user.SearchUserName, startsPattern, LikeEscape))
                .ThenByDescending(user => EF.Functions.Like(user.SearchUserName, containsPattern, LikeEscape))
                .ThenByDescending(user => EF.Functions.Like(user.SearchBio, containsPattern, LikeEscape))
                .ThenBy(user => user.User.DisplayName)
                .ThenBy(user => user.User.UserName)
                .Take(OverviewTake)
                .Select(user => user.User)
                .ToListAsync(cancellationToken);
        }

        private Task<List<SearchTagResultDto>> GetOverviewTagsAsync(string normalizedQuery, CancellationToken cancellationToken)
        {
            var containsPattern = CreateContainsPattern(normalizedQuery);
            var startsPattern = CreateStartsPattern(normalizedQuery);
            return _appDbContext.Tags
                .AsNoTracking()
                .Select(tag => new SearchTagCandidate
                {
                    NormalizedName = tag.NormalizedName,
                    Slug = tag.Slug,
                    Tag = new SearchTagResultDto
                    {
                        Name = tag.DisplayName,
                        Slug = tag.Slug,
                        PostCount = tag.PostTags.Count(postTag => !postTag.Post.IsDeleted)
                    }
                })
                .Where(tag => EF.Functions.Like(tag.NormalizedName, containsPattern, LikeEscape)
                    || EF.Functions.Like(tag.Slug, containsPattern, LikeEscape))
                .OrderByDescending(tag => tag.NormalizedName == normalizedQuery)
                .ThenByDescending(tag => EF.Functions.Like(tag.NormalizedName, startsPattern, LikeEscape))
                .ThenByDescending(tag => EF.Functions.Like(tag.NormalizedName, containsPattern, LikeEscape))
                .ThenByDescending(tag => tag.Tag.PostCount)
                .ThenBy(tag => tag.Tag.Name)
                .Take(OverviewTake)
                .Select(tag => tag.Tag)
                .ToListAsync(cancellationToken);
        }

        private async Task<Dictionary<int, HobbyProjectSummaryDto>> LoadProjectSummariesAsync(
            IReadOnlyCollection<int> projectIds,
            CancellationToken cancellationToken)
        {
            var rows = await HobbyProjectService.ProjectSummaryRows(
                    HobbyProjectService.PublicProjects(_appDbContext).Where(project => projectIds.Contains(project.Id)))
                .ToListAsync(cancellationToken);
            var covers = await HobbyProjectService.LoadCoverCandidatesAsync(_appDbContext, projectIds, cancellationToken);
            return rows.ToDictionary(
                project => project.Id,
                project => HobbyProjectService.MapSummary(project, covers, ownerView: false));
        }

        private static bool HasSearchTerm(string? query) =>
            !string.IsNullOrWhiteSpace(query) && TagTextUtilities.CollapseWhitespace(query).Length >= 2;

        private static string CreateContainsPattern(string normalizedQuery) =>
            "%" + EscapeLikePattern(normalizedQuery) + "%";

        private static string CreateStartsPattern(string normalizedQuery) =>
            EscapeLikePattern(normalizedQuery) + "%";

        private static string EscapeLikePattern(string value) =>
            value
                .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
                .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
                .Replace("_", LikeEscape + "_", StringComparison.Ordinal)
                .Replace("[", "[[]", StringComparison.Ordinal);

        private static string CreateCacheKey(string area, params object?[] values) =>
            "search:" + area + ":" + string.Join(":", values.Select(value => value?.ToString() ?? string.Empty));

        private bool TryGetCached<T>(string key, out T? value)
        {
            if (_cache is not null && _cache.TryGetValue(key, out T? cached))
            {
                value = cached;
                return true;
            }

            value = default;
            return false;
        }

        private void SetCache<T>(string key, T value)
        {
            _cache?.Set(key, value, SearchCacheDuration);
        }

        private static PagedResult<T> CreatePage<T>(IReadOnlyList<T> items, int totalCount, int page, int pageSize) =>
            new()
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = page,
                PageSize = pageSize
            };

        private static PagedResult<T> EmptyPage<T>(int page, int pageSize) =>
            new()
            {
                Items = Array.Empty<T>(),
                TotalCount = 0,
                PageNumber = page,
                PageSize = pageSize
            };

        private static void ValidatePaging(int page, int pageSize)
        {
            PaginationGuard.Validate(page, pageSize);
        }

        private sealed class SearchProjectCandidate
        {
            public int Id { get; init; }
            public bool TitleStartsMatch { get; init; }
            public bool TitleContainsMatch { get; init; }
            public bool DescriptionContainsMatch { get; init; }
            public bool MetadataContainsMatch { get; init; }
            public bool OwnerContainsMatch { get; init; }
            public DateTime UpdatedUtc { get; init; }
        }

        private sealed class SearchUserCandidate
        {
            public UserListItemDto User { get; init; } = new();
            public string SearchDisplayName { get; init; } = string.Empty;
            public string SearchUserName { get; init; } = string.Empty;
            public string SearchBio { get; init; } = string.Empty;
        }

        private sealed class SearchTagCandidate
        {
            public SearchTagResultDto Tag { get; init; } = new();
            public string NormalizedName { get; init; } = string.Empty;
            public string Slug { get; init; } = string.Empty;
        }
    }
}
