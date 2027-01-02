using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Services.Http;

namespace MiniPainterHub.WebApp.Services.Interfaces
{
    public interface IPostService
    {
        /// <summary>Fetches a paged list of posts.</summary>
        Task<ApiResult<PagedResult<PostSummaryDto>>> GetAllAsync(int page, int pageSize, bool includeDeleted = false, bool deletedOnly = false);

        Task<ApiResult<PagedResult<PostSummaryDto>>> GetByAuthorAsync(string userId, int page, int pageSize);

        Task<ApiResult<PagedResult<PostSummaryDto>>> GetFollowingFeedAsync(int page, int pageSize);

        /// <summary>Fetches a single post by ID.</summary>
        Task<PostDto> GetByIdAsync(int id);

        Task UpdateAsync(int id, UpdatePostDto dto, string ownerId);

        /// <summary>Creates a new post without an image.</summary>
        Task<PostDto> CreateAsync(CreatePostDto dto, string draftOwner);

        /// <summary>Creates a new post with an image (multipart/form-data).</summary>
        Task<PostDto> CreateWithImageAsync(MultipartFormDataContent content, string draftOwner);
    }
}
