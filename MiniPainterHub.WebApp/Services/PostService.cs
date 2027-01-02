using System.Net.Http;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Services.Interfaces;

namespace MiniPainterHub.WebApp.Services
{
    public class PostService : IPostService
    {
        private readonly ApiClient _api;

        public PostService(ApiClient api) => _api = api;

        public async Task<ApiResult<PagedResult<PostSummaryDto>>> GetAllAsync(int page, int pageSize, bool includeDeleted = false, bool deletedOnly = false)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"/api/posts?page={page}&pageSize={pageSize}&includeDeleted={includeDeleted}&deletedOnly={deletedOnly}");
            var result = await _api.SendForResultAsync<PagedResult<PostSummaryDto>>(request);

            return result with
            {
                Value = result.Value ?? new PagedResult<PostSummaryDto>()
            };
        }

        public async Task<ApiResult<PagedResult<PostSummaryDto>>> GetByAuthorAsync(string userId, int page, int pageSize)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/posts/by-user/{Uri.EscapeDataString(userId)}?page={page}&pageSize={pageSize}");
            var result = await _api.SendForResultAsync<PagedResult<PostSummaryDto>>(request);
            return result with
            {
                Value = result.Value ?? new PagedResult<PostSummaryDto>()
            };
        }

        public async Task<ApiResult<PagedResult<PostSummaryDto>>> GetFollowingFeedAsync(int page, int pageSize)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/feed/following?page={page}&pageSize={pageSize}");
            var result = await _api.SendForResultAsync<PagedResult<PostSummaryDto>>(request);
            return result with
            {
                Value = result.Value ?? new PagedResult<PostSummaryDto>()
            };
        }

        public async Task<PostDto> GetByIdAsync(int id)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/posts/{id}");
            var dto = await _api.SendAsync<PostDto>(request);
            if (dto is null)
            {
                throw new InvalidOperationException($"No post returned from API for ID {id}.");
            }

            return dto;
        }

        public async Task<PostDto> CreateAsync(CreatePostDto dto, string draftOwner)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/posts")
            {
                Content = ApiClient.CreateJsonContent(dto)
            };

            return await SendCreateAsync(request, draftOwner);
        }

        public async Task<PostDto> CreateWithImageAsync(MultipartFormDataContent content, string draftOwner)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/posts/with-image")
            {
                Content = content
            };

            return await SendCreateAsync(request, draftOwner);
        }

        private async Task<PostDto> SendCreateAsync(HttpRequestMessage request, string draftOwner)
        {
            var result = await _api.SendForResultAsync<PostDto>(request, ComposerOptions(draftOwner));
            return result.Value ?? throw new InvalidOperationException(result.ErrorMessage ?? "The connection dropped.");
        }

        public async Task UpdateAsync(int id, UpdatePostDto dto, string ownerId)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, $"api/posts/{id}")
            {
                Content = ApiClient.CreateJsonContent(dto)
            };
            var result = await _api.SendForResultAsync<object>(request, ComposerOptions(ownerId));
            if (!result.Success)
            {
                throw new InvalidOperationException(result.ErrorMessage ?? "The connection dropped.");
            }
        }

        private static ApiRequestOptions ComposerOptions(string owner) => new()
        {
            DraftOwner = owner,
            SuppressErrorNotifications = true
        };
    }
}
