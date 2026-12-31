using System.Net.Http;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Services.Interfaces;

namespace MiniPainterHub.WebApp.Services
{
    public class CommentService : ICommentService
    {
        private readonly ApiClient _api;
        private static readonly ApiRequestOptions InlineErrors = new() { SuppressErrorNotifications = true };

        public CommentService(ApiClient api)
        {
            _api = api;
        }

        public async Task<ApiResult<PagedResult<CommentDto>>> GetByPostAsync(int postId, int page, int pageSize, bool includeDeleted = false, bool deletedOnly = false)
        {
            var url = $"api/posts/{postId}/comments?page={page}&pageSize={pageSize}&includeDeleted={includeDeleted}&deletedOnly={deletedOnly}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            var result = await _api.SendForResultAsync<PagedResult<CommentDto>>(request, InlineErrors);

            return result with
            {
                Value = result.Value ?? new PagedResult<CommentDto>()
            };
        }

        public async Task<ApiResult<CommentDto?>> CreateAsync(int postId, CreateCommentDto dto)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"api/posts/{postId}/comments")
            {
                Content = ApiClient.CreateJsonContent(dto)
            };

            return await _api.SendForResultAsync<CommentDto?>(request, InlineErrors);
        }

        public async Task<ApiResult<bool>> UpdateAsync(int commentId, UpdateCommentDto dto)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, $"api/comments/{commentId}")
            {
                Content = ApiClient.CreateJsonContent(dto)
            };
            return await _api.SendForResultAsync<bool>(request, InlineErrors);
        }

        public async Task<ApiResult<bool>> DeleteAsync(int commentId)
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"api/comments/{commentId}");
            return await _api.SendForResultAsync<bool>(request, InlineErrors);
        }
    }
}
