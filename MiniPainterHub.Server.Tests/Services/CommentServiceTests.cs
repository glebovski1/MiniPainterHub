using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.Server.Entities;
using MiniPainterHub.Server.Exceptions;
using MiniPainterHub.Server.Services;
using MiniPainterHub.Server.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.Server.Tests.Services;

public class CommentServiceTests
{
    private static CommentService CreateService(MiniPainterHub.Server.Data.AppDbContext context) =>
        new(context, new CommentMarkService(context));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task CreateAsync_WhenUserIdIsMissing_ThrowsUnauthorizedAccessException(string? userId)
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var act = async () => await service.CreateAsync(userId!, post.Id, new MiniPainterHub.Common.DTOs.CreateCommentDto
        {
            Text = "Test"
        });

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("User must be authenticated to create comments.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_WhenCommentTextIsBlank_ThrowsDomainValidationException(string text)
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var act = async () => await service.CreateAsync(user.Id, post.Id, new MiniPainterHub.Common.DTOs.CreateCommentDto
        {
            Text = text
        });

        var exception = await act.Should().ThrowAsync<DomainValidationException>()
            .WithMessage("Comment data is invalid.");

        exception.Which.Errors.Should().ContainKey("text")
            .WhoseValue.Should().Contain("Comment text is required.");
        context.Comments.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAndRead_ReturnTheSameCommentAuthorWithCurrentProfilePhoto()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("writer");
        user.AvatarUrl = "/account.jpg";
        var post = TestData.CreatePost(1, user.Id);
        var profile = TestData.CreateProfile(user.Id, "Test Painter");
        profile.AvatarUrl = "/profile.jpg";
        context.AddRange(user, profile, post);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var created = await service.CreateAsync(user.Id, post.Id, new CreateCommentDto { Text = "Try another layer." });
        var page = await service.GetByPostIdAsync(post.Id);

        created.AuthorName.Should().Be(profile.DisplayName);
        created.AuthorAvatarUrl.Should().Be("/profile.jpg");
        page.Items.Should().ContainSingle().Which.Should().BeEquivalentTo(created);

        profile.AvatarUrl = null;
        await context.SaveChangesAsync();
        (await service.GetByIdAsync(created.Id)).AuthorAvatarUrl.Should().Be("/account.jpg");
    }

    [Fact]
    public async Task CreateAsync_WhenPostIsMissing_ThrowsNotFoundException()
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var act = async () => await service.CreateAsync("user-1", 99, new MiniPainterHub.Common.DTOs.CreateCommentDto { Text = "Test" });

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Post not found.");
    }

    [Theory]
    [InlineData(0, 10, "page", "Page number must be at least 1.")]
    [InlineData(-1, 5, "page", "Page number must be at least 1.")]
    [InlineData(1, 0, "pageSize", "Page size must be between 1 and 100.")]
    [InlineData(2, -3, "pageSize", "Page size must be between 1 and 100.")]
    [InlineData(1, 101, "pageSize", "Page size must be between 1 and 100.")]
    public async Task GetByPostIdAsync_WhenPaginationIsInvalid_ThrowsDomainValidationException(
        int page,
        int pageSize,
        string expectedKey,
        string expectedMessage)
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var act = async () => await service.GetByPostIdAsync(1, page, pageSize);

        var exception = await act.Should().ThrowAsync<DomainValidationException>()
            .WithMessage("Pagination parameters are invalid.");

        exception.Which.Errors.Should().ContainKey(expectedKey)
            .WhoseValue.Should().Contain(expectedMessage);
    }

    [Fact]
    public async Task GetByPostIdAsync_WhenPageAndPageSizeInvalid_ThrowsDomainValidationExceptionWithAllErrors()
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var act = async () => await service.GetByPostIdAsync(1, 0, 0);

        var exception = await act.Should().ThrowAsync<DomainValidationException>()
            .WithMessage("Pagination parameters are invalid.");

        exception.Which.Errors.Should()
            .ContainKey("page").WhoseValue.Should().Contain("Page number must be at least 1.");
        exception.Which.Errors.Should()
            .ContainKey("pageSize").WhoseValue.Should().Contain("Page size must be between 1 and 100.");
    }

    [Fact]
    public async Task GetByPostIdAsync_WhenPageSizeIsMaximum_IsAccepted()
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var result = await service.GetByPostIdAsync(1, 1, 100);

        result.PageSize.Should().Be(100);
    }

    [Fact]
    public async Task DeleteAsync_WhenCommentNotOwnedAndNotAdmin_ThrowsNotFoundException()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var otherUser = TestData.CreateUser("user-2");
        var post = TestData.CreatePost(1, user.Id);
        var comment = TestData.CreateComment(1, post.Id, otherUser.Id);
        await context.Users.AddRangeAsync(user, otherUser);
        await context.Posts.AddAsync(post);
        await context.Comments.AddAsync(comment);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var act = async () => await service.DeleteAsync(comment.Id, user.Id, isAdmin: false);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Comment not found.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task DeleteAsync_WhenUserIdIsMissing_ThrowsUnauthorizedAccessException(string? userId)
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        var comment = TestData.CreateComment(1, post.Id, user.Id);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.Comments.AddAsync(comment);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var act = async () => await service.DeleteAsync(comment.Id, userId!, isAdmin: false);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("User must be authenticated to delete comments.");
    }

    [Fact]
    public async Task UpdateAsync_WhenCommentExistsForUser_UpdatesContent()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        var comment = TestData.CreateComment(1, post.Id, user.Id);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.Comments.AddAsync(comment);
        await context.SaveChangesAsync();
        var service = CreateService(context);
        var dto = new MiniPainterHub.Common.DTOs.UpdateCommentDto { Content = "Updated" };

        var result = await service.UpdateAsync(comment.Id, user.Id, dto);

        result.Should().BeTrue();
        (await context.Comments.SingleAsync()).Text.Should().Be("Updated");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task UpdateAsync_WhenUserIdIsMissing_ThrowsUnauthorizedAccessException(string? userId)
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        var comment = TestData.CreateComment(1, post.Id, user.Id);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.Comments.AddAsync(comment);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var act = async () => await service.UpdateAsync(comment.Id, userId!, new MiniPainterHub.Common.DTOs.UpdateCommentDto
        {
            Content = "Updated"
        });

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("User must be authenticated to update comments.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task UpdateAsync_WhenCommentTextIsBlank_ThrowsDomainValidationException(string content)
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1");
        var post = TestData.CreatePost(1, user.Id);
        var comment = TestData.CreateComment(1, post.Id, user.Id);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.Comments.AddAsync(comment);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var act = async () => await service.UpdateAsync(comment.Id, user.Id, new MiniPainterHub.Common.DTOs.UpdateCommentDto
        {
            Content = content
        });

        var exception = await act.Should().ThrowAsync<DomainValidationException>()
            .WithMessage("Comment data is invalid.");

        exception.Which.Errors.Should().ContainKey("content")
            .WhoseValue.Should().Contain("Comment text is required.");
        (await context.Comments.SingleAsync()).Text.Should().Be("Comment 1");
    }

    [Fact]
    public async Task GetByIdAsync_WhenCommentExists_ReturnsComment()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1", "commenter");
        var post = TestData.CreatePost(1, user.Id);
        var comment = TestData.CreateComment(7, post.Id, user.Id);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.Comments.AddAsync(comment);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.GetByIdAsync(comment.Id);

        result.Id.Should().Be(comment.Id);
        result.PostId.Should().Be(post.Id);
        result.AuthorId.Should().Be(user.Id);
        result.AuthorName.Should().Be(user.UserName);
        result.Content.Should().Be(comment.Text);
        result.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task GetByIdAsync_WhenCommentMissing_ThrowsNotFoundException()
    {
        await using var context = AppDbContextFactory.Create();
        var service = CreateService(context);

        var act = async () => await service.GetByIdAsync(777);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Comment not found.");
    }

    [Fact]
    public async Task GetByPostIdAsync_WhenIncludeDeletedTrue_ReturnsVisibleAndHiddenComments()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1", "commenter");
        var post = TestData.CreatePost(1, user.Id);
        var visibleComment = TestData.CreateComment(20, post.Id, user.Id, isDeleted: false);
        var hiddenComment = TestData.CreateComment(21, post.Id, user.Id, isDeleted: true);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.Comments.AddRangeAsync(visibleComment, hiddenComment);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.GetByPostIdAsync(post.Id, 1, 20, includeDeleted: true, deletedOnly: false);

        result.Items.Should().HaveCount(2);
        result.Items.Should().Contain(item => item.Id == visibleComment.Id && !item.IsDeleted);
        result.Items.Should().Contain(item => item.Id == hiddenComment.Id && item.IsDeleted);
    }

    [Fact]
    public async Task GetByPostIdAsync_WhenDeletedOnlyTrue_ReturnsOnlyHiddenComments()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1", "commenter");
        var post = TestData.CreatePost(2, user.Id);
        var visibleComment = TestData.CreateComment(30, post.Id, user.Id, isDeleted: false);
        var hiddenComment = TestData.CreateComment(31, post.Id, user.Id, isDeleted: true);
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.Comments.AddRangeAsync(visibleComment, hiddenComment);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.GetByPostIdAsync(post.Id, 1, 20, includeDeleted: true, deletedOnly: true);

        result.Items.Should().ContainSingle();
        result.Items.Single().Id.Should().Be(hiddenComment.Id);
        result.Items.Single().IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_WhenDraftMarkProvided_PersistsCommentMarkSummary()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1", "commenter");
        var post = TestData.CreatePost(3, user.Id);
        var image = new PostImage { Id = 44, PostId = post.Id, ImageUrl = "https://img/mark", Width = 1200, Height = 900 };
        await context.Users.AddAsync(user);
        await context.Posts.AddAsync(post);
        await context.PostImages.AddAsync(image);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.CreateAsync(user.Id, post.Id, new CreateCommentDto
        {
            Text = "Pinned note",
            Mark = new ViewerMarkDraftDto
            {
                PostImageId = image.Id,
                NormalizedX = 0.4m,
                NormalizedY = 0.6m
            }
        });

        result.HasViewerMark.Should().BeTrue();
        result.MarkedPostImageId.Should().Be(image.Id);

        var savedMark = await context.CommentImageMarks.SingleAsync();
        savedMark.CommentId.Should().Be(result.Id);
        savedMark.PostImageId.Should().Be(image.Id);
        savedMark.NormalizedX.Should().Be(0.4m);
        savedMark.NormalizedY.Should().Be(0.6m);
    }

    [Fact]
    public async Task CreateAsync_WhenDraftMarkTargetsDifferentPost_ThrowsDomainValidationException()
    {
        await using var context = AppDbContextFactory.Create();
        var user = TestData.CreateUser("user-1", "commenter");
        var post = TestData.CreatePost(4, user.Id);
        var otherPost = TestData.CreatePost(5, user.Id);
        var otherImage = new PostImage { Id = 45, PostId = otherPost.Id, ImageUrl = "https://img/other", Width = 1200, Height = 900 };
        await context.Users.AddAsync(user);
        await context.Posts.AddRangeAsync(post, otherPost);
        await context.PostImages.AddAsync(otherImage);
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var act = async () => await service.CreateAsync(user.Id, post.Id, new CreateCommentDto
        {
            Text = "Pinned note",
            Mark = new ViewerMarkDraftDto
            {
                PostImageId = otherImage.Id,
                NormalizedX = 0.4m,
                NormalizedY = 0.6m
            }
        });

        var exception = await act.Should().ThrowAsync<DomainValidationException>()
            .WithMessage("Viewer mark data is invalid.");

        exception.Which.Errors.Should().ContainKey("Mark.PostImageId");
    }
}
