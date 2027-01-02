using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.Forms;
using MiniPainterHub.Common.Auth;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Services.Auth;
using MiniPainterHub.WebApp.Services.Http;
using MiniPainterHub.WebApp.Services.Interfaces;

namespace MiniPainterHub.WebApp.Tests.Infrastructure;

internal sealed class StubAuthService : IAuthService
{
    public Func<LoginDto, Task<LoginOutcome>> LoginHandler { get; set; } = _ => Task.FromResult(LoginOutcome.Success);
    public Func<RegisterDto, Task<RegistrationOutcome>> RegisterHandler { get; set; } = _ =>
        Task.FromResult(RegistrationOutcome.ConfirmationSent);
    public Func<ConfirmEmailDto, Task<EmailConfirmationOutcome>> ConfirmEmailHandler { get; set; } = _ =>
        Task.FromResult(EmailConfirmationOutcome.Success);
    public Func<ResendEmailConfirmationDto, Task<ResendEmailConfirmationOutcome>> ResendEmailConfirmationHandler { get; set; } = _ =>
        Task.FromResult(ResendEmailConfirmationOutcome.Accepted);
    public Func<Task<AuthProvidersDto>> GetProvidersHandler { get; set; } = () => Task.FromResult(new AuthProvidersDto());
    public Func<Task<ExternalAuthClientResult>> ExchangeExternalHandler { get; set; } = () =>
        Task.FromResult(new ExternalAuthClientResult(ExternalAuthClientOutcome.Unavailable));
    public Func<ExternalAuthRegistrationDto, Task<LoginOutcome>> CompleteExternalRegistrationHandler { get; set; } = _ =>
        Task.FromResult(LoginOutcome.Success);
    public Func<string, string, Task<ExternalAuthStartDto?>> BeginExternalLinkHandler { get; set; } = (provider, _) =>
        Task.FromResult<ExternalAuthStartDto?>(new ExternalAuthStartDto { StartUrl = $"/api/auth/{provider.ToLowerInvariant()}/start?mode=link" });
    public Func<Task<SignInMethodsDto?>> GetSignInMethodsHandler { get; set; } = () =>
        Task.FromResult<SignInMethodsDto?>(new SignInMethodsDto());
    public Func<SetPasswordDto, Task<SignInMethodsDto?>> SetPasswordHandler { get; set; } = _ =>
        Task.FromResult<SignInMethodsDto?>(new SignInMethodsDto { HasPassword = true });
    public Func<string, Task<SignInMethodsDto?>> DisconnectExternalHandler { get; set; } = _ =>
        Task.FromResult<SignInMethodsDto?>(new SignInMethodsDto { HasPassword = true });
    public Func<Task> LogoutHandler { get; set; } = () => Task.CompletedTask;

    public Task<LoginOutcome> LoginAsync(LoginDto dto) => LoginHandler(dto);
    public Task<RegistrationOutcome> RegisterAsync(RegisterDto dto) => RegisterHandler(dto);
    public Task<EmailConfirmationOutcome> ConfirmEmailAsync(ConfirmEmailDto dto) => ConfirmEmailHandler(dto);
    public Task<ResendEmailConfirmationOutcome> ResendEmailConfirmationAsync(ResendEmailConfirmationDto dto) =>
        ResendEmailConfirmationHandler(dto);
    public Task<AuthProvidersDto> GetProvidersAsync() => GetProvidersHandler();
    public Task<ExternalAuthClientResult> ExchangeExternalAsync() => ExchangeExternalHandler();
    public Task<LoginOutcome> CompleteExternalRegistrationAsync(ExternalAuthRegistrationDto dto) => CompleteExternalRegistrationHandler(dto);
    public Task<ExternalAuthStartDto?> BeginExternalLinkAsync(string provider, string returnUrl = "/account/sign-in-methods") =>
        BeginExternalLinkHandler(provider, returnUrl);
    public Task<SignInMethodsDto?> GetSignInMethodsAsync() => GetSignInMethodsHandler();
    public Task<SignInMethodsDto?> SetPasswordAsync(SetPasswordDto dto) => SetPasswordHandler(dto);
    public Task<SignInMethodsDto?> DisconnectExternalAsync(string provider) => DisconnectExternalHandler(provider);
    public Task LogoutAsync() => LogoutHandler();
}

internal sealed class StubProfileService : IProfileService
{
    public Func<Task<UserProfileDto?>> GetMineHandler { get; set; } = () => Task.FromResult<UserProfileDto?>(null);
    public Func<CreateUserProfileDto, Task<UserProfileDto>> CreateMineHandler { get; set; } = dto => Task.FromResult(new UserProfileDto
    {
        UserId = "stub-user",
        DisplayName = dto.DisplayName,
        Bio = dto.Bio
    });
    public Func<UpdateUserProfileDto, Task<UserProfileDto>> UpdateMineHandler { get; set; } = dto => Task.FromResult(new UserProfileDto
    {
        UserId = "stub-user",
        DisplayName = dto.DisplayName,
        Bio = dto.Bio
    });
    public Func<IBrowserFile, long, Task<UserProfileDto>> UploadAvatarHandler { get; set; } = (_, _) => Task.FromResult(new UserProfileDto
    {
        UserId = "stub-user",
        DisplayName = "Stub User",
        AvatarUrl = "/images/avatar.png"
    });
    public Func<Task<UserProfileDto>> RemoveAvatarHandler { get; set; } = () => Task.FromResult(new UserProfileDto
    {
        UserId = "stub-user",
        DisplayName = "Stub User",
        AvatarUrl = null
    });
    public Func<string, Task<PublicUserProfileDto>> GetPublicByIdHandler { get; set; } = id => Task.FromResult(new PublicUserProfileDto
    {
        UserId = id,
        DisplayName = $"User {id}"
    });

    public Task<UserProfileDto?> GetMineAsync() => GetMineHandler();
    public Task<UserProfileDto> CreateMineAsync(CreateUserProfileDto dto) => CreateMineHandler(dto);
    public Task<UserProfileDto> UpdateMineAsync(UpdateUserProfileDto dto) => UpdateMineHandler(dto);
    public Task<UserProfileDto> UploadAvatarAsync(IBrowserFile file, long maxSizeBytes = 5_000_000) => UploadAvatarHandler(file, maxSizeBytes);
    public Task<UserProfileDto> RemoveAvatarAsync() => RemoveAvatarHandler();
    public Task<PublicUserProfileDto> GetPublicProfileById(string id) => GetPublicByIdHandler(id);
}

internal sealed class StubFollowService : IFollowService
{
    public Func<string, Task> FollowHandler { get; set; } = _ => Task.CompletedTask;
    public Func<string, Task> UnfollowHandler { get; set; } = _ => Task.CompletedTask;
    public Func<Task<IReadOnlyList<UserListItemDto>>> GetFollowersHandler { get; set; } = () =>
        Task.FromResult<IReadOnlyList<UserListItemDto>>(Array.Empty<UserListItemDto>());
    public Func<Task<IReadOnlyList<UserListItemDto>>> GetFollowingHandler { get; set; } = () =>
        Task.FromResult<IReadOnlyList<UserListItemDto>>(Array.Empty<UserListItemDto>());

    public Task FollowAsync(string userId) => FollowHandler(userId);
    public Task UnfollowAsync(string userId) => UnfollowHandler(userId);
    public Task<IReadOnlyList<UserListItemDto>> GetFollowersAsync() => GetFollowersHandler();
    public Task<IReadOnlyList<UserListItemDto>> GetFollowingAsync() => GetFollowingHandler();
}

internal sealed class StubConversationService : IConversationService, IConversationSummaryService
{
    private IReadOnlyList<ConversationSummaryDto> _conversations = Array.Empty<ConversationSummaryDto>();

    public event Action? OnChange;
    public event Action<DirectMessageDto>? MessageReceived;
    public event Action<ConversationReadDto>? ConversationRead;

    public Func<bool, Task<IReadOnlyList<ConversationSummaryDto>>> GetConversationsHandler { get; set; } = _ =>
        Task.FromResult<IReadOnlyList<ConversationSummaryDto>>(Array.Empty<ConversationSummaryDto>());
    public Func<string, Task<ConversationSummaryDto>> OpenDirectConversationHandler { get; set; } = userId =>
        Task.FromResult(new ConversationSummaryDto
        {
            Id = 1,
            OtherUser = new UserListItemDto { UserId = userId, UserName = userId, DisplayName = userId }
        });
    public Func<int, int?, int, Task<PagedResult<DirectMessageDto>>> GetMessagesHandler { get; set; } = (_, _, pageSize) =>
        Task.FromResult(new PagedResult<DirectMessageDto> { Items = new List<DirectMessageDto>(), PageNumber = 1, PageSize = pageSize, TotalCount = 0 });
    public Func<int, CreateDirectMessageDto, Task<DirectMessageDto>> SendMessageHandler { get; set; } = (conversationId, dto) =>
        Task.FromResult(new DirectMessageDto { Id = 1, ConversationId = conversationId, Body = dto.Body, SenderUserId = "stub-user", SenderDisplayName = "Stub User", IsMine = true, SentUtc = DateTime.UtcNow });
    public Func<int, Task> MarkReadHandler { get; set; } = _ => Task.CompletedTask;
    public Func<Task> EnsureRealtimeHandler { get; set; } = () => Task.CompletedTask;
    public Func<int, Task> JoinConversationHandler { get; set; } = _ => Task.CompletedTask;
    public Func<int, Task> LeaveConversationHandler { get; set; } = _ => Task.CompletedTask;

    public int UnreadConversationCount => _conversations.Count(c => c.UnreadCount > 0);

    public async Task<IReadOnlyList<ConversationSummaryDto>> GetConversationsAsync(bool forceRefresh = false)
    {
        if (!forceRefresh && _conversations.Count > 0)
        {
            return _conversations;
        }

        _conversations = await GetConversationsHandler(forceRefresh);
        OnChange?.Invoke();
        return _conversations;
    }

    public Task<ConversationSummaryDto> OpenDirectConversationAsync(string userId) => OpenDirectConversationHandler(userId);
    public Task<PagedResult<DirectMessageDto>> GetMessagesAsync(int conversationId, int? beforeMessageId = null, int pageSize = 50) => GetMessagesHandler(conversationId, beforeMessageId, pageSize);
    public Task<DirectMessageDto> SendMessageAsync(int conversationId, CreateDirectMessageDto dto) => SendMessageHandler(conversationId, dto);
    public Task MarkReadAsync(int conversationId) => MarkReadHandler(conversationId);
    public Task EnsureRealtimeAsync() => EnsureRealtimeHandler();
    public Task JoinConversationAsync(int conversationId) => JoinConversationHandler(conversationId);
    public Task LeaveConversationAsync(int conversationId) => LeaveConversationHandler(conversationId);

    public void SetConversations(IReadOnlyList<ConversationSummaryDto> conversations)
    {
        _conversations = conversations;
    }

    public void RaiseChanged() => OnChange?.Invoke();
    public void RaiseMessageReceived(DirectMessageDto dto) => MessageReceived?.Invoke(dto);
    public void RaiseConversationRead(ConversationReadDto dto) => ConversationRead?.Invoke(dto);
}

internal sealed class StubSupportTicketService : ISupportTicketService
{
    public event Action? UnreadCountChanged;

    public int UnreadCount { get; set; }

    public Func<SupportTicketQueryDto, Task<ApiResult<PagedResult<SupportTicketSummaryDto>?>>> GetMineHandler { get; set; } = query =>
        Task.FromResult(new ApiResult<PagedResult<SupportTicketSummaryDto>?>(true, HttpStatusCode.OK, EmptyPage(query)));
    public Func<int, Task<ApiResult<SupportTicketDto?>>> GetHandler { get; set; } = _ =>
        Task.FromResult(new ApiResult<SupportTicketDto?>(true, HttpStatusCode.OK, null));
    public Func<CreateSupportTicketDto, Task<ApiResult<SupportTicketDto?>>> CreateHandler { get; set; } = request =>
        Task.FromResult(new ApiResult<SupportTicketDto?>(true, HttpStatusCode.Created, Ticket(1, request.Subject, request.Category, request.Message)));
    public Func<int, CreateSupportTicketMessageDto, Task<ApiResult<SupportTicketDto?>>> ReplyHandler { get; set; } = (ticketId, request) =>
        Task.FromResult(new ApiResult<SupportTicketDto?>(true, HttpStatusCode.OK, Ticket(ticketId, "Support request", SupportTicketCategories.Other, request.Body)));
    public Func<int, DateTime?, Task<bool>> MarkReadHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<Task<int>> RefreshUnreadCountHandler { get; set; } = () => Task.FromResult(0);
    public Func<SupportTicketQueryDto, Task<ApiResult<PagedResult<SupportTicketSummaryDto>?>>> GetAdminQueueHandler { get; set; } = query =>
        Task.FromResult(new ApiResult<PagedResult<SupportTicketSummaryDto>?>(true, HttpStatusCode.OK, EmptyPage(query)));
    public Func<int, Task<ApiResult<SupportTicketDto?>>> GetAdminTicketHandler { get; set; } = _ =>
        Task.FromResult(new ApiResult<SupportTicketDto?>(true, HttpStatusCode.OK, null));
    public Func<int, CreateSupportTicketMessageDto, Task<ApiResult<SupportTicketDto?>>> ReplyAsAdminHandler { get; set; } = (ticketId, request) =>
        Task.FromResult(new ApiResult<SupportTicketDto?>(true, HttpStatusCode.OK, Ticket(ticketId, "Support request", SupportTicketCategories.Other, request.Body)));
    public Func<int, UpdateSupportTicketStatusDto, Task<ApiResult<SupportTicketDto?>>> UpdateStatusHandler { get; set; } = (ticketId, request) =>
    {
        var ticket = Ticket(ticketId, "Support request", SupportTicketCategories.Other, "Details");
        ticket.Status = request.Status;
        return Task.FromResult(new ApiResult<SupportTicketDto?>(true, HttpStatusCode.OK, ticket));
    };

    public Task<ApiResult<PagedResult<SupportTicketSummaryDto>?>> GetMineAsync(SupportTicketQueryDto query) => GetMineHandler(query);
    public Task<ApiResult<SupportTicketDto?>> GetAsync(int ticketId) => GetHandler(ticketId);
    public Task<ApiResult<SupportTicketDto?>> CreateAsync(CreateSupportTicketDto request) => CreateHandler(request);
    public Task<ApiResult<SupportTicketDto?>> ReplyAsync(int ticketId, CreateSupportTicketMessageDto request) => ReplyHandler(ticketId, request);
    public Task<bool> MarkReadAsync(int ticketId, DateTime? lastStaffReplyUtc) => MarkReadHandler(ticketId, lastStaffReplyUtc);

    public async Task<int> RefreshUnreadCountAsync()
    {
        UnreadCount = await RefreshUnreadCountHandler();
        UnreadCountChanged?.Invoke();
        return UnreadCount;
    }

    public Task<ApiResult<PagedResult<SupportTicketSummaryDto>?>> GetAdminQueueAsync(SupportTicketQueryDto query) => GetAdminQueueHandler(query);
    public Task<ApiResult<SupportTicketDto?>> GetAdminTicketAsync(int ticketId) => GetAdminTicketHandler(ticketId);
    public Task<ApiResult<SupportTicketDto?>> ReplyAsAdminAsync(int ticketId, CreateSupportTicketMessageDto request) => ReplyAsAdminHandler(ticketId, request);
    public Task<ApiResult<SupportTicketDto?>> UpdateStatusAsync(int ticketId, UpdateSupportTicketStatusDto request) => UpdateStatusHandler(ticketId, request);

    public void RaiseUnreadCountChanged() => UnreadCountChanged?.Invoke();

    private static PagedResult<SupportTicketSummaryDto> EmptyPage(SupportTicketQueryDto query) => new()
    {
        Items = Array.Empty<SupportTicketSummaryDto>(),
        PageNumber = query.PageNumber,
        PageSize = query.PageSize,
        TotalCount = 0
    };

    public static SupportTicketDto Ticket(int id, string subject, string category, string body) => new()
    {
        Id = id,
        Category = category,
        Subject = subject,
        Status = SupportTicketStatuses.New,
        CreatedUtc = DateTime.UtcNow.AddHours(-1),
        UpdatedUtc = DateTime.UtcNow,
        LatestMessagePreview = body,
        RequesterUserId = "viewer-user",
        RequesterUserName = "viewer",
        RequesterDisplayName = "Viewer Painter",
        Messages = new[]
        {
            new SupportTicketMessageDto
            {
                Id = 1,
                TicketId = id,
                AuthorUserId = "viewer-user",
                AuthorUserName = "viewer",
                AuthorDisplayName = "Viewer Painter",
                Body = body,
                SentUtc = DateTime.UtcNow,
                IsMine = true
            }
        }
    };
}

internal sealed class StubPostService : IPostService
{
    public Func<int, int, Task<ApiResult<PagedResult<PostSummaryDto>>>> GetAllHandler { get; set; } = (_, _) =>
        Task.FromResult(new ApiResult<PagedResult<PostSummaryDto>>(true, HttpStatusCode.OK, new PagedResult<PostSummaryDto>()));

    public Func<int, int, bool, bool, Task<ApiResult<PagedResult<PostSummaryDto>>>> GetAllWithVisibilityHandler { get; set; }

    public Func<string, int, int, Task<ApiResult<PagedResult<PostSummaryDto>>>> GetByAuthorHandler { get; set; } = (_, _, _) =>
        Task.FromResult(new ApiResult<PagedResult<PostSummaryDto>>(true, HttpStatusCode.OK, new PagedResult<PostSummaryDto>()));

    public Func<int, int, Task<ApiResult<PagedResult<PostSummaryDto>>>> GetFollowingFeedHandler { get; set; } = (_, _) =>
        Task.FromResult(new ApiResult<PagedResult<PostSummaryDto>>(true, HttpStatusCode.OK, new PagedResult<PostSummaryDto>()));

    public Func<int, Task<PostDto>> GetByIdHandler { get; set; } = id =>
        Task.FromResult(new PostDto { Id = id, Title = $"Post {id}", Content = "Stub content", CreatedById = "stub-user" });

    public Func<CreatePostDto, Task<PostDto>> CreateHandler { get; set; } = dto =>
        Task.FromResult(new PostDto { Id = 42, Title = dto.Title, Content = dto.Content, CreatedById = "stub-user" });

    public Func<MultipartFormDataContent, Task<PostDto>> CreateWithImageHandler { get; set; } = _ =>
        Task.FromResult(new PostDto { Id = 43, Title = "Uploaded", Content = "Uploaded content", CreatedById = "stub-user" });

    public Func<int, UpdatePostDto, Task> UpdateHandler { get; set; } = (_, _) => Task.CompletedTask;

    public StubPostService()
    {
        GetAllWithVisibilityHandler = (page, pageSize, _, _) => GetAllHandler(page, pageSize);
    }

    public Task<ApiResult<PagedResult<PostSummaryDto>>> GetAllAsync(int page, int pageSize, bool includeDeleted = false, bool deletedOnly = false) =>
        GetAllWithVisibilityHandler(page, pageSize, includeDeleted, deletedOnly);
    public Task<ApiResult<PagedResult<PostSummaryDto>>> GetByAuthorAsync(string userId, int page, int pageSize) => GetByAuthorHandler(userId, page, pageSize);
    public Task<ApiResult<PagedResult<PostSummaryDto>>> GetFollowingFeedAsync(int page, int pageSize) => GetFollowingFeedHandler(page, pageSize);
    public Task<PostDto> GetByIdAsync(int id) => GetByIdHandler(id);
    public Task UpdateAsync(int id, UpdatePostDto dto, string ownerId) => UpdateHandler(id, dto);
    public Task<PostDto> CreateAsync(CreatePostDto dto, string draftOwner) => CreateHandler(dto);
    public Task<PostDto> CreateWithImageAsync(MultipartFormDataContent content, string draftOwner) => CreateWithImageHandler(content);
}

internal sealed class StubPostViewerService : IPostViewerService
{
    public Func<int, Task<PostViewerDto>> GetHandler { get; set; } = postId =>
        Task.FromResult(new PostViewerDto
        {
            PostId = postId,
            Title = $"Post {postId}",
            CreatedById = "stub-user",
            AuthorName = "Stub User",
            CreatedAt = DateTime.UtcNow,
            CanAttachCommentMark = true,
            Images =
            {
                new PostViewerImageDto
                {
                    Id = 1,
                    ImageUrl = "/images/test_max.png",
                    PreviewUrl = "/images/test_preview.png",
                    ThumbnailUrl = "/images/test_thumb.png",
                    Width = 1600,
                    Height = 900
                }
            }
        });

    public Task<PostViewerDto> GetAsync(int postId) => GetHandler(postId);
}

internal sealed class StubPaintingGuideService : IPaintingGuideService
{
    public Func<int, int, Task<ApiResult<PagedResult<PaintingGuideSummaryDto>>>> GetAllHandler { get; set; } = (_, _) =>
        Task.FromResult(new ApiResult<PagedResult<PaintingGuideSummaryDto>>(true, HttpStatusCode.OK, new PagedResult<PaintingGuideSummaryDto>()));

    public Func<int, Task<PaintingGuideDto>> GetByIdHandler { get; set; } = id =>
        Task.FromResult(new PaintingGuideDto { Id = id, Title = $"Guide {id}", Summary = "Guide summary", CreatedById = "stub-user" });

    public Func<CreatePaintingGuideDto, Task<PaintingGuideDto>> CreateHandler { get; set; } = dto =>
        Task.FromResult(new PaintingGuideDto { Id = 50, Title = dto.Title, Summary = dto.Summary, CreatedById = "stub-user", Steps = dto.Steps.Select((step, index) => new PaintingGuideStepDto { Id = index + 1, SortOrder = index + 1, Title = step.Title, Description = step.Description, PaintsUsed = step.PaintsUsed, Techniques = step.Techniques }).ToList() });

    public Func<MultipartFormDataContent, Task<PaintingGuideDto>> CreateWithStepPhotosHandler { get; set; } = _ =>
        Task.FromResult(new PaintingGuideDto { Id = 51, Title = "Guide with photos", Summary = "Guide summary", CreatedById = "stub-user" });

    public Task<ApiResult<PagedResult<PaintingGuideSummaryDto>>> GetAllAsync(int page, int pageSize) => GetAllHandler(page, pageSize);
    public Task<PaintingGuideDto> GetByIdAsync(int guideId) => GetByIdHandler(guideId);
    public Task<PaintingGuideDto> CreateAsync(CreatePaintingGuideDto dto) => CreateHandler(dto);
    public Task<PaintingGuideDto> CreateWithStepPhotosAsync(MultipartFormDataContent content) => CreateWithStepPhotosHandler(content);
}

internal sealed class StubNewsAnnouncementService : INewsAnnouncementService
{
    public Func<int, int, Task<ApiResult<PagedResult<NewsAnnouncementSummaryDto>>>> GetAllHandler { get; set; } = (_, _) =>
        Task.FromResult(new ApiResult<PagedResult<NewsAnnouncementSummaryDto>>(true, HttpStatusCode.OK, new PagedResult<NewsAnnouncementSummaryDto>()));

    public Func<int, Task<NewsAnnouncementDto>> GetByIdHandler { get; set; } = id =>
        Task.FromResult(new NewsAnnouncementDto { Id = id, Title = $"Announcement {id}", Summary = "Summary", Body = "Body", CreatedById = "admin" });

    public Func<CreateNewsAnnouncementDto, Task<NewsAnnouncementDto>> CreateHandler { get; set; } = dto =>
        Task.FromResult(new NewsAnnouncementDto { Id = 60, Title = dto.Title, Summary = dto.Summary, Body = dto.Body, CreatedById = "admin" });

    public Task<ApiResult<PagedResult<NewsAnnouncementSummaryDto>>> GetAllAsync(int page, int pageSize) => GetAllHandler(page, pageSize);
    public Task<NewsAnnouncementDto> GetByIdAsync(int announcementId) => GetByIdHandler(announcementId);
    public Task<NewsAnnouncementDto> CreateAsync(CreateNewsAnnouncementDto dto) => CreateHandler(dto);
}

internal sealed class StubAuthorMarkService : IAuthorMarkService
{
    public Func<int, int, CreateAuthorMarkDto, Task<AuthorMarkDto>> CreateHandler { get; set; } = (_, imageId, dto) =>
        Task.FromResult(new AuthorMarkDto
        {
            Id = 1,
            PostImageId = imageId,
            NormalizedX = dto.NormalizedX,
            NormalizedY = dto.NormalizedY,
            Tag = dto.Tag,
            Message = dto.Message
        });

    public Func<int, UpdateAuthorMarkDto, Task<AuthorMarkDto>> UpdateHandler { get; set; } = (markId, dto) =>
        Task.FromResult(new AuthorMarkDto
        {
            Id = markId,
            PostImageId = 1,
            NormalizedX = dto.NormalizedX,
            NormalizedY = dto.NormalizedY,
            Tag = dto.Tag,
            Message = dto.Message
        });

    public Func<int, Task> DeleteHandler { get; set; } = _ => Task.CompletedTask;

    public Task<AuthorMarkDto> CreateAsync(int postId, int imageId, CreateAuthorMarkDto dto) => CreateHandler(postId, imageId, dto);
    public Task<AuthorMarkDto> UpdateAsync(int markId, UpdateAuthorMarkDto dto) => UpdateHandler(markId, dto);
    public Task DeleteAsync(int markId) => DeleteHandler(markId);
}

internal sealed class StubCommentMarkService : ICommentMarkService
{
    public Func<int, bool, Task<CommentMarkDto>> GetByCommentIdHandler { get; set; } = (commentId, _) =>
        Task.FromResult(new CommentMarkDto
        {
            CommentId = commentId,
            PostImageId = 1,
            NormalizedX = 0.5m,
            NormalizedY = 0.5m
        });

    public Func<int, ViewerMarkDraftDto, Task<CommentMarkDto>> UpsertHandler { get; set; } = (commentId, dto) =>
        Task.FromResult(new CommentMarkDto
        {
            CommentId = commentId,
            PostImageId = dto.PostImageId,
            NormalizedX = dto.NormalizedX,
            NormalizedY = dto.NormalizedY
        });

    public Func<int, Task> DeleteHandler { get; set; } = _ => Task.CompletedTask;

    public Task<CommentMarkDto> GetByCommentIdAsync(int commentId, bool includeDeleted = false) => GetByCommentIdHandler(commentId, includeDeleted);
    public Task<CommentMarkDto> UpsertAsync(int commentId, ViewerMarkDraftDto dto) => UpsertHandler(commentId, dto);
    public Task DeleteAsync(int commentId) => DeleteHandler(commentId);
}

internal sealed class StubCommentService : ICommentService
{
    public Func<int, int, int, Task<ApiResult<PagedResult<CommentDto>>>> GetByPostHandler { get; set; } = (_, _, _) =>
        Task.FromResult(new ApiResult<PagedResult<CommentDto>>(true, HttpStatusCode.OK, new PagedResult<CommentDto>()));

    public Func<int, int, int, bool, bool, Task<ApiResult<PagedResult<CommentDto>>>> GetByPostWithVisibilityHandler { get; set; } = (_, _, _, _, _) =>
        Task.FromResult(new ApiResult<PagedResult<CommentDto>>(true, HttpStatusCode.OK, new PagedResult<CommentDto>()));

    public Func<int, CreateCommentDto, Task<ApiResult<CommentDto?>>> CreateHandler { get; set; } = (postId, dto) =>
        Task.FromResult(new ApiResult<CommentDto?>(true, HttpStatusCode.Created, new CommentDto
        {
            Id = 1,
            PostId = postId,
            Content = dto.Text,
            AuthorId = "stub-user",
            AuthorName = "stub-user"
        }));

    public StubCommentService()
    {
        GetByPostWithVisibilityHandler = (postId, page, pageSize, _, _) => GetByPostHandler(postId, page, pageSize);
    }

    public Task<ApiResult<PagedResult<CommentDto>>> GetByPostAsync(int postId, int page, int pageSize, bool includeDeleted = false, bool deletedOnly = false) =>
        GetByPostWithVisibilityHandler(postId, page, pageSize, includeDeleted, deletedOnly);
    public Task<ApiResult<CommentDto?>> CreateAsync(int postId, CreateCommentDto dto) => CreateHandler(postId, dto);

    public Func<int, UpdateCommentDto, Task<ApiResult<bool>>> UpdateHandler { get; set; } = (_, _) =>
        Task.FromResult(new ApiResult<bool>(true, HttpStatusCode.NoContent, default));

    public Func<int, Task<ApiResult<bool>>> DeleteHandler { get; set; } = _ =>
        Task.FromResult(new ApiResult<bool>(true, HttpStatusCode.NoContent, default));

    public Task<ApiResult<bool>> UpdateAsync(int commentId, UpdateCommentDto dto) => UpdateHandler(commentId, dto);
    public Task<ApiResult<bool>> DeleteAsync(int commentId) => DeleteHandler(commentId);
}

internal sealed class StubLikeService : ILikeService
{
    public Func<int, Task<LikeDto>> GetLikesHandler { get; set; } = _ => Task.FromResult(new LikeDto { Count = 0, UserHasLiked = false });
    public Func<int, Task<LikeDto>> ToggleLikeHandler { get; set; } = _ => Task.FromResult(new LikeDto { Count = 1, UserHasLiked = true });

    public Task<LikeDto> GetLikesAsync(int postId) => GetLikesHandler(postId);
    public Task<LikeDto> ToggleLikeAsync(int postId) => ToggleLikeHandler(postId);
}

internal sealed class StubModerationService : IModerationService
{
    public Func<int, ModerationActionRequestDto, Task<bool>> HidePostHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<int, ModerationActionRequestDto, Task<bool>> RestorePostHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<int, ModerationActionRequestDto, Task<bool>> HideCommentHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<int, ModerationActionRequestDto, Task<bool>> RestoreCommentHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<int, ModerationActionRequestDto, Task<bool>> HideProjectHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<int, ModerationActionRequestDto, Task<bool>> RestoreProjectHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<string, SuspendUserRequestDto, Task<bool>> SuspendUserHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<string, ModerationActionRequestDto, Task<bool>> UnsuspendUserHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<ModerationAuditQueryDto, Task<ApiResult<PagedResult<ModerationAuditDto>?>>> GetAuditHandler { get; set; } = _ =>
        Task.FromResult(new ApiResult<PagedResult<ModerationAuditDto>?>(true, HttpStatusCode.OK, new PagedResult<ModerationAuditDto>
        {
            Items = Array.Empty<ModerationAuditDto>(),
            TotalCount = 0,
            PageNumber = 1,
            PageSize = 20
        }));
    public Func<string?, int, Task<ApiResult<IReadOnlyList<ModerationUserLookupDto>?>>> SearchUsersHandler { get; set; } = (_, _) =>
        Task.FromResult(new ApiResult<IReadOnlyList<ModerationUserLookupDto>?>(true, HttpStatusCode.OK, Array.Empty<ModerationUserLookupDto>()));
    public Func<int, Task<ApiResult<ModerationPostPreviewDto?>>> GetPostPreviewHandler { get; set; } = _ =>
        Task.FromResult(new ApiResult<ModerationPostPreviewDto?>(true, HttpStatusCode.OK, null));
    public Func<int, Task<ApiResult<ModerationCommentPreviewDto?>>> GetCommentPreviewHandler { get; set; } = _ =>
        Task.FromResult(new ApiResult<ModerationCommentPreviewDto?>(true, HttpStatusCode.OK, null));
    public Func<int, Task<ApiResult<ModerationHobbyProjectPreviewDto?>>> GetProjectPreviewHandler { get; set; } = _ =>
        Task.FromResult(new ApiResult<ModerationHobbyProjectPreviewDto?>(true, HttpStatusCode.OK, null));

    public Task<bool> HidePostAsync(int postId, ModerationActionRequestDto request) => HidePostHandler(postId, request);
    public Task<bool> RestorePostAsync(int postId, ModerationActionRequestDto request) => RestorePostHandler(postId, request);
    public Task<bool> HideCommentAsync(int commentId, ModerationActionRequestDto request) => HideCommentHandler(commentId, request);
    public Task<bool> RestoreCommentAsync(int commentId, ModerationActionRequestDto request) => RestoreCommentHandler(commentId, request);
    public Task<bool> HideProjectAsync(int projectId, ModerationActionRequestDto request) => HideProjectHandler(projectId, request);
    public Task<bool> RestoreProjectAsync(int projectId, ModerationActionRequestDto request) => RestoreProjectHandler(projectId, request);
    public Task<bool> SuspendUserAsync(string userId, SuspendUserRequestDto request) => SuspendUserHandler(userId, request);
    public Task<bool> UnsuspendUserAsync(string userId, ModerationActionRequestDto request) => UnsuspendUserHandler(userId, request);
    public Task<ApiResult<PagedResult<ModerationAuditDto>?>> GetAuditAsync(ModerationAuditQueryDto query) => GetAuditHandler(query);
    public Task<ApiResult<IReadOnlyList<ModerationUserLookupDto>?>> SearchUsersAsync(string? query, int limit = 10) => SearchUsersHandler(query, limit);
    public Task<ApiResult<ModerationPostPreviewDto?>> GetPostPreviewAsync(int postId) => GetPostPreviewHandler(postId);
    public Task<ApiResult<ModerationCommentPreviewDto?>> GetCommentPreviewAsync(int commentId) => GetCommentPreviewHandler(commentId);
    public Task<ApiResult<ModerationHobbyProjectPreviewDto?>> GetProjectPreviewAsync(int projectId) => GetProjectPreviewHandler(projectId);
}

internal sealed class StubSearchService : ISearchService
{
    public Func<string?, Task<ApiResult<SearchOverviewDto?>>> GetOverviewHandler { get; set; } = _ =>
        Task.FromResult(new ApiResult<SearchOverviewDto?>(true, HttpStatusCode.OK, new SearchOverviewDto()));
    public Func<string?, string?, int, int, Task<ApiResult<PagedResult<PostSummaryDto>?>>> SearchPostsHandler { get; set; } = (_, _, page, pageSize) =>
        Task.FromResult(new ApiResult<PagedResult<PostSummaryDto>?>(true, HttpStatusCode.OK, new PagedResult<PostSummaryDto>
        {
            Items = Array.Empty<PostSummaryDto>(),
            PageNumber = page,
            PageSize = pageSize,
            TotalCount = 0
        }));
    public Func<string?, int, int, Task<ApiResult<PagedResult<HobbyProjectSummaryDto>?>>> SearchProjectsHandler { get; set; } = (_, page, pageSize) =>
        Task.FromResult(new ApiResult<PagedResult<HobbyProjectSummaryDto>?>(true, HttpStatusCode.OK, new PagedResult<HobbyProjectSummaryDto>
        {
            Items = Array.Empty<HobbyProjectSummaryDto>(),
            PageNumber = page,
            PageSize = pageSize,
            TotalCount = 0
        }));
    public Func<string?, int, int, Task<ApiResult<PagedResult<UserListItemDto>?>>> SearchUsersHandler { get; set; } = (_, page, pageSize) =>
        Task.FromResult(new ApiResult<PagedResult<UserListItemDto>?>(true, HttpStatusCode.OK, new PagedResult<UserListItemDto>
        {
            Items = Array.Empty<UserListItemDto>(),
            PageNumber = page,
            PageSize = pageSize,
            TotalCount = 0
        }));
    public Func<string?, int, int, Task<ApiResult<PagedResult<SearchTagResultDto>?>>> SearchTagsHandler { get; set; } = (_, page, pageSize) =>
        Task.FromResult(new ApiResult<PagedResult<SearchTagResultDto>?>(true, HttpStatusCode.OK, new PagedResult<SearchTagResultDto>
        {
            Items = Array.Empty<SearchTagResultDto>(),
            PageNumber = page,
            PageSize = pageSize,
            TotalCount = 0
        }));

    public SearchTagResultDto[] PopularTags { get; set; } = Array.Empty<SearchTagResultDto>();

    public Task<ApiResult<SearchTagResultDto[]?>> GetPopularTagsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new ApiResult<SearchTagResultDto[]?>(true, HttpStatusCode.OK, PopularTags));

    public Task<ApiResult<SearchOverviewDto?>> GetOverviewAsync(string? query, CancellationToken cancellationToken = default) => GetOverviewHandler(query);
    public Task<ApiResult<PagedResult<PostSummaryDto>?>> SearchPostsAsync(string? query, string? tag, int page, int pageSize, CancellationToken cancellationToken = default) => SearchPostsHandler(query, tag, page, pageSize);
    public Task<ApiResult<PagedResult<HobbyProjectSummaryDto>?>> SearchProjectsAsync(string? query, int page, int pageSize, CancellationToken cancellationToken = default) => SearchProjectsHandler(query, page, pageSize);
    public Task<ApiResult<PagedResult<UserListItemDto>?>> SearchUsersAsync(string? query, int page, int pageSize, CancellationToken cancellationToken = default) => SearchUsersHandler(query, page, pageSize);
    public Task<ApiResult<PagedResult<SearchTagResultDto>?>> SearchTagsAsync(string? query, int page, int pageSize, CancellationToken cancellationToken = default) => SearchTagsHandler(query, page, pageSize);
}

internal sealed class StubHobbyProjectService : IHobbyProjectService
{
    public Func<HobbyProjectQueryDto, Task<ApiResult<PagedResult<HobbyProjectSummaryDto>?>>> GetAllHandler { get; set; } = query => Task.FromResult(ProjectPage(query));
    public Func<HobbyProjectQueryDto, Task<ApiResult<PagedResult<HobbyProjectSummaryDto>?>>> GetMineHandler { get; set; } = query => Task.FromResult(ProjectPage(query));
    public Func<string, HobbyProjectQueryDto, Task<ApiResult<PagedResult<HobbyProjectSummaryDto>?>>> GetByOwnerHandler { get; set; } = (_, query) => Task.FromResult(ProjectPage(query));
    public Func<int, Task<ApiResult<HobbyProjectDto?>>> GetHandler { get; set; } = _ => Task.FromResult(new ApiResult<HobbyProjectDto?>(true, HttpStatusCode.OK, null));
    public Func<int, int, int, Task<ApiResult<PagedResult<HobbyProjectEntryDto>?>>> GetDiaryHandler { get; set; } = (_, page, pageSize) => Task.FromResult(EntryPage(page, pageSize));
    public Func<int, int, int, Task<ApiResult<PagedResult<HobbyProjectEntryDto>?>>> GetShowcaseHandler { get; set; } = (_, page, pageSize) => Task.FromResult(EntryPage(page, pageSize));
    public Func<int, string?, int, int, Task<ApiResult<PagedResult<PostSummaryDto>?>>> GetAvailablePostsHandler { get; set; } = (_, _, page, pageSize) =>
        Task.FromResult(new ApiResult<PagedResult<PostSummaryDto>?>(true, HttpStatusCode.OK, new PagedResult<PostSummaryDto>
        {
            Items = Array.Empty<PostSummaryDto>(),
            PageNumber = page,
            PageSize = pageSize,
            TotalCount = 0
        }));
    public Func<CreateHobbyProjectDto, Task<ApiResult<HobbyProjectDto?>>> CreateHandler { get; set; } = _ => SuccessProject(1, HttpStatusCode.Created);
    public Func<int, UpdateHobbyProjectDto, Task<ApiResult<HobbyProjectDto?>>> UpdateHandler { get; set; } = (id, _) => SuccessProject(id);
    public Func<int, UpdateHobbyProjectStatusDto, Task<ApiResult<HobbyProjectDto?>>> UpdateStatusHandler { get; set; } = (id, _) => SuccessProject(id);
    public Func<int, Task<ApiResult<HobbyProjectDto?>>> ArchiveHandler { get; set; } = id => SuccessProject(id);
    public Func<int, Task<ApiResult<HobbyProjectDto?>>> UnarchiveHandler { get; set; } = id => SuccessProject(id);
    public Func<int, LinkHobbyProjectPostDto, Task<ApiResult<HobbyProjectDto?>>> LinkPostHandler { get; set; } = (id, _) => SuccessProject(id);
    public Func<int, int, UpdateHobbyProjectEntryDto, Task<ApiResult<HobbyProjectDto?>>> UpdateEntryHandler { get; set; } = (id, _, _) => SuccessProject(id);
    public Func<int, int, Task<ApiResult<HobbyProjectDto?>>> UnlinkPostHandler { get; set; } = (id, _) => SuccessProject(id);
    public Func<int, UpdateHobbyProjectShowcaseDto, Task<ApiResult<HobbyProjectDto?>>> UpdateShowcaseHandler { get; set; } = (id, _) => SuccessProject(id);
    public Func<int, UpdateHobbyProjectCoverDto, Task<ApiResult<HobbyProjectDto?>>> UpdateCoverHandler { get; set; } = (id, _) => SuccessProject(id);

    public Task<ApiResult<PagedResult<HobbyProjectSummaryDto>?>> GetAllAsync(HobbyProjectQueryDto query) => GetAllHandler(query);
    public Task<ApiResult<PagedResult<HobbyProjectSummaryDto>?>> GetMineAsync(HobbyProjectQueryDto query) => GetMineHandler(query);
    public Task<ApiResult<PagedResult<HobbyProjectSummaryDto>?>> GetByOwnerAsync(string ownerUserId, HobbyProjectQueryDto query) => GetByOwnerHandler(ownerUserId, query);
    public Task<ApiResult<HobbyProjectDto?>> GetAsync(int projectId) => GetHandler(projectId);
    public Task<ApiResult<PagedResult<HobbyProjectEntryDto>?>> GetDiaryAsync(int projectId, int page, int pageSize) => GetDiaryHandler(projectId, page, pageSize);
    public Task<ApiResult<PagedResult<HobbyProjectEntryDto>?>> GetShowcaseAsync(int projectId, int page, int pageSize) => GetShowcaseHandler(projectId, page, pageSize);
    public Task<ApiResult<PagedResult<PostSummaryDto>?>> GetAvailablePostsAsync(int projectId, string? search, int page, int pageSize) => GetAvailablePostsHandler(projectId, search, page, pageSize);
    public Task<ApiResult<HobbyProjectDto?>> CreateAsync(CreateHobbyProjectDto request, string draftOwner) => CreateHandler(request);
    public Task<ApiResult<HobbyProjectDto?>> UpdateAsync(int projectId, UpdateHobbyProjectDto request) => UpdateHandler(projectId, request);
    public Task<ApiResult<HobbyProjectDto?>> UpdateStatusAsync(int projectId, UpdateHobbyProjectStatusDto request) => UpdateStatusHandler(projectId, request);
    public Task<ApiResult<HobbyProjectDto?>> ArchiveAsync(int projectId) => ArchiveHandler(projectId);
    public Task<ApiResult<HobbyProjectDto?>> UnarchiveAsync(int projectId) => UnarchiveHandler(projectId);
    public Task<ApiResult<HobbyProjectDto?>> LinkPostAsync(int projectId, LinkHobbyProjectPostDto request) => LinkPostHandler(projectId, request);
    public Task<ApiResult<HobbyProjectDto?>> UpdateEntryAsync(int projectId, int postId, UpdateHobbyProjectEntryDto request) => UpdateEntryHandler(projectId, postId, request);
    public Task<ApiResult<HobbyProjectDto?>> UnlinkPostAsync(int projectId, int postId) => UnlinkPostHandler(projectId, postId);
    public Task<ApiResult<HobbyProjectDto?>> UpdateShowcaseAsync(int projectId, UpdateHobbyProjectShowcaseDto request) => UpdateShowcaseHandler(projectId, request);
    public Task<ApiResult<HobbyProjectDto?>> UpdateCoverAsync(int projectId, UpdateHobbyProjectCoverDto request) => UpdateCoverHandler(projectId, request);

    private static ApiResult<PagedResult<HobbyProjectSummaryDto>?> ProjectPage(HobbyProjectQueryDto query) =>
        new(true, HttpStatusCode.OK, new PagedResult<HobbyProjectSummaryDto>
        {
            Items = Array.Empty<HobbyProjectSummaryDto>(),
            PageNumber = query.PageNumber,
            PageSize = query.PageSize,
            TotalCount = 0
        });

    private static ApiResult<PagedResult<HobbyProjectEntryDto>?> EntryPage(int page, int pageSize) =>
        new(true, HttpStatusCode.OK, new PagedResult<HobbyProjectEntryDto>
        {
            Items = Array.Empty<HobbyProjectEntryDto>(),
            PageNumber = page,
            PageSize = pageSize,
            TotalCount = 0
        });

    private static Task<ApiResult<HobbyProjectDto?>> SuccessProject(int id, HttpStatusCode status = HttpStatusCode.OK) =>
        Task.FromResult(new ApiResult<HobbyProjectDto?>(true, status, new HobbyProjectDto { Id = id }));
}

internal sealed class StubReportService : IReportService
{
    public Func<int, CreateReportRequestDto, Task<bool>> ReportPostHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<int, CreateReportRequestDto, Task<bool>> ReportCommentHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<string, CreateReportRequestDto, Task<bool>> ReportUserHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<int, CreateReportRequestDto, Task<bool>> ReportProjectHandler { get; set; } = (_, _) => Task.FromResult(true);
    public Func<ReportQueueQueryDto, Task<ApiResult<PagedResult<ReportQueueItemDto>?>>> GetQueueHandler { get; set; } = query =>
        Task.FromResult(new ApiResult<PagedResult<ReportQueueItemDto>?>(true, HttpStatusCode.OK, new PagedResult<ReportQueueItemDto>
        {
            Items = Array.Empty<ReportQueueItemDto>(),
            PageNumber = query.Page,
            PageSize = query.PageSize,
            TotalCount = 0
        }));
    public Func<long, ResolveReportRequestDto, Task<bool>> ResolveHandler { get; set; } = (_, _) => Task.FromResult(true);

    public Task<bool> ReportPostAsync(int postId, CreateReportRequestDto request) => ReportPostHandler(postId, request);
    public Task<bool> ReportCommentAsync(int commentId, CreateReportRequestDto request) => ReportCommentHandler(commentId, request);
    public Task<bool> ReportUserAsync(string userId, CreateReportRequestDto request) => ReportUserHandler(userId, request);
    public Task<bool> ReportProjectAsync(int projectId, CreateReportRequestDto request) => ReportProjectHandler(projectId, request);
    public Task<ApiResult<PagedResult<ReportQueueItemDto>?>> GetQueueAsync(ReportQueueQueryDto query) => GetQueueHandler(query);
    public Task<bool> ResolveAsync(long reportId, ResolveReportRequestDto request) => ResolveHandler(reportId, request);
}

internal sealed class StubAdminService : IAdminService
{
    public Func<AdminInboxQueryDto, Task<ApiResult<PagedResult<AdminInboxItemDto>?>>> GetInboxHandler { get; set; } = query =>
        Task.FromResult(new ApiResult<PagedResult<AdminInboxItemDto>?>(true, HttpStatusCode.OK, new PagedResult<AdminInboxItemDto>
        {
            Items = Array.Empty<AdminInboxItemDto>(),
            PageNumber = query.Page,
            PageSize = query.PageSize,
            TotalCount = 0
        }));
    public Func<string, string, Task<ApiResult<AdminInboxDetailDto?>>> GetInboxDetailHandler { get; set; } = (_, _) =>
        Task.FromResult(new ApiResult<AdminInboxDetailDto?>(true, HttpStatusCode.OK, null));
    public Func<string, string, AdminInboxReviewRequestDto, Task<bool>> ReviewInboxItemHandler { get; set; } = (_, _, _) => Task.FromResult(true);
    public Func<Task<ApiResult<IReadOnlyList<AdminSiteControlDto>?>>> GetControlsHandler { get; set; } = () =>
        Task.FromResult(new ApiResult<IReadOnlyList<AdminSiteControlDto>?>(true, HttpStatusCode.OK, Array.Empty<AdminSiteControlDto>()));
    public Func<string, UpdateAdminSiteControlRequestDto, Task<ApiResult<AdminSiteControlDto?>>> UpdateControlHandler { get; set; } = (key, request) =>
        Task.FromResult(new ApiResult<AdminSiteControlDto?>(true, HttpStatusCode.OK, new AdminSiteControlDto
        {
            Key = key,
            Enabled = request.Enabled,
            EffectiveEnabled = request.Enabled,
            DisabledUntilUtc = request.DisabledUntilUtc,
            Message = request.Message,
            Reason = request.Reason
        }));
    public Func<int, Task<ApiResult<AdminDashboardStatsDto?>>> GetDashboardHandler { get; set; } = windowHours =>
        Task.FromResult(new ApiResult<AdminDashboardStatsDto?>(true, HttpStatusCode.OK, new AdminDashboardStatsDto
        {
            GeneratedUtc = DateTime.UtcNow,
            WindowHours = windowHours,
            Metrics = Array.Empty<AdminDashboardMetricDto>(),
            Activity = Array.Empty<AdminDashboardActivityPointDto>(),
            Health = Array.Empty<AdminDashboardHealthDto>()
        }));

    public Task<ApiResult<PagedResult<AdminInboxItemDto>?>> GetInboxAsync(AdminInboxQueryDto query) => GetInboxHandler(query);
    public Task<ApiResult<AdminInboxDetailDto?>> GetInboxDetailAsync(string targetType, string targetId) => GetInboxDetailHandler(targetType, targetId);
    public Task<bool> ReviewInboxItemAsync(string targetType, string targetId, AdminInboxReviewRequestDto request) => ReviewInboxItemHandler(targetType, targetId, request);
    public Task<ApiResult<IReadOnlyList<AdminSiteControlDto>?>> GetControlsAsync() => GetControlsHandler();
    public Task<ApiResult<AdminSiteControlDto?>> UpdateControlAsync(string key, UpdateAdminSiteControlRequestDto request) => UpdateControlHandler(key, request);
    public Task<ApiResult<AdminDashboardStatsDto?>> GetDashboardAsync(int windowHours) => GetDashboardHandler(windowHours);
}
