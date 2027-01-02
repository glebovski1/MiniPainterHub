using Bunit;
using FluentAssertions;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.WebApp.Pages;
using MiniPainterHub.WebApp.Tests.Infrastructure;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace MiniPainterHub.WebApp.Tests.Pages;

public class MessagesTests : BunitContext
{
    public MessagesTests()
    {
        JSInterop.Setup<bool>("domHelpers.wideInbox").SetResult(true);
        JSInterop.SetupVoid("domHelpers.latestMessage", _ => true).SetVoidResult();
    }

    [Fact]
    public void ComposerWaitsForConversationAndMessages()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        var inbox = new TaskCompletionSource<IReadOnlyList<ConversationSummaryDto>>();
        var messages = new TaskCompletionSource<PagedResult<DirectMessageDto>>();
        this.AddConversationStub(new StubConversationService
        {
            GetConversationsHandler = _ => inbox.Task,
            GetMessagesHandler = (_, _, _) => messages.Task
        });

        var cut = Render<Messages>(parameters => parameters.Add(p => p.ConversationId, 5));
        void AssertDisabled(bool disabled)
        {
            cut.Find("#message").HasAttribute("disabled").Should().Be(disabled);
            cut.Find("button[type='submit']").HasAttribute("disabled").Should().Be(disabled);
        }

        cut.WaitForAssertion(() => AssertDisabled(true));
        inbox.SetResult(new[] { new ConversationSummaryDto { Id = 5, OtherUser = new UserListItemDto { DisplayName = "Other Painter" } } });
        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Other Painter");
            AssertDisabled(true);
        });
        messages.SetResult(new PagedResult<DirectMessageDto> { Items = System.Array.Empty<DirectMessageDto>() });
        cut.WaitForAssertion(() => AssertDisabled(false));
    }

    [Fact]
    public void RendersConversationAndSendsMessage()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddConversationStub(new StubConversationService
        {
            GetConversationsHandler = _ => Task.FromResult<IReadOnlyList<ConversationSummaryDto>>(new[]
            {
                new ConversationSummaryDto
                {
                    Id = 5,
                    OtherUser = new UserListItemDto
                    {
                        UserId = "other-user",
                        UserName = "other",
                        DisplayName = "Other Painter"
                    },
                    LatestMessagePreview = "Earlier message",
                    UnreadCount = 1
                }
            }),
            GetMessagesHandler = (_, _, _) => Task.FromResult(new PagedResult<DirectMessageDto>
            {
                Items = new[]
                {
                    new DirectMessageDto
                    {
                        Id = 1,
                        ConversationId = 5,
                        SenderUserId = "other-user",
                        SenderDisplayName = "Other Painter",
                        Body = "Earlier message",
                        SentUtc = System.DateTime.UtcNow.AddMinutes(-5),
                        IsMine = false
                    }
                },
                PageNumber = 1,
                PageSize = 50,
                TotalCount = 1
            }),
            SendMessageHandler = (conversationId, dto) => Task.FromResult(new DirectMessageDto
            {
                Id = 2,
                ConversationId = conversationId,
                SenderUserId = "viewer-user",
                SenderDisplayName = "viewer",
                Body = dto.Body,
                SentUtc = System.DateTime.UtcNow,
                IsMine = true
            })
        });

        var cut = Render<Messages>(parameters => parameters.Add(p => p.ConversationId, 5));
        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Other Painter");
            cut.Find(".message-conversation-list__content").Should().NotBeNull();
            cut.Find(".message-conversation-list__preview").Should().NotBeNull();
            cut.Find(".message-bubble__body").Should().NotBeNull();
        });

        cut.Find("input.form-control").Change("New message");
        cut.Find("button[type='submit']").Click();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("New message"));
    }

    [Fact]
    public void RealtimeStartupFailure_DoesNotBlockConversationList()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddConversationStub(new StubConversationService
        {
            EnsureRealtimeHandler = () => throw new System.InvalidOperationException("hub unavailable"),
            GetConversationsHandler = _ => Task.FromResult<IReadOnlyList<ConversationSummaryDto>>(new[]
            {
                new ConversationSummaryDto
                {
                    Id = 5,
                    OtherUser = new UserListItemDto
                    {
                        UserId = "other-user",
                        UserName = "other",
                        DisplayName = "Other Painter"
                    },
                    LatestMessagePreview = "Earlier message"
                }
            })
        });

        var cut = Render<Messages>();

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Other Painter");
            cut.Markup.Should().NotContain("Conversations didn't load");
        });
    }

    [Fact]
    public void OpeningConversation_JoinsThreadAndMarksItRead()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");

        var joinedConversationIds = new List<int>();
        var markedReadConversationIds = new List<int>();

        this.AddConversationStub(new StubConversationService
        {
            GetConversationsHandler = _ => Task.FromResult<IReadOnlyList<ConversationSummaryDto>>(new[]
            {
                new ConversationSummaryDto
                {
                    Id = 5,
                    OtherUser = new UserListItemDto
                    {
                        UserId = "other-user",
                        UserName = "other",
                        DisplayName = "Other Painter"
                    }
                }
            }),
            JoinConversationHandler = conversationId =>
            {
                joinedConversationIds.Add(conversationId);
                return Task.CompletedTask;
            },
            MarkReadHandler = conversationId =>
            {
                markedReadConversationIds.Add(conversationId);
                return Task.CompletedTask;
            }
        });

        var cut = Render<Messages>(parameters => parameters.Add(p => p.ConversationId, 5));

        cut.WaitForAssertion(() =>
        {
            joinedConversationIds.Should().Contain(5);
            markedReadConversationIds.Should().Contain(5);
            cut.Markup.Should().Contain("Other Painter");
        });
    }

    [Fact]
    public void RealtimeJoinFailure_DoesNotBlockThreadMessages()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddConversationStub(new StubConversationService
        {
            GetConversationsHandler = _ => Task.FromResult<IReadOnlyList<ConversationSummaryDto>>(new[]
            {
                new ConversationSummaryDto
                {
                    Id = 5,
                    OtherUser = new UserListItemDto
                    {
                        UserId = "other-user",
                        UserName = "other",
                        DisplayName = "Other Painter"
                    }
                }
            }),
            JoinConversationHandler = _ => throw new System.InvalidOperationException("hub join failed"),
            GetMessagesHandler = (_, _, _) => Task.FromResult(new PagedResult<DirectMessageDto>
            {
                Items = new[]
                {
                    new DirectMessageDto
                    {
                        Id = 1,
                        ConversationId = 5,
                        SenderUserId = "other-user",
                        SenderDisplayName = "Other Painter",
                        Body = "Existing message",
                        SentUtc = System.DateTime.UtcNow.AddMinutes(-2),
                        IsMine = false
                    }
                },
                PageNumber = 1,
                PageSize = 50,
                TotalCount = 1
            })
        });

        var cut = Render<Messages>(parameters => parameters.Add(p => p.ConversationId, 5));

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Existing message");
            cut.Markup.Should().NotContain("This conversation didn't load");
        });
    }

    [Fact]
    public void IncomingRealtimeMessage_AppendsToActiveThread()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");

        var markedReadConversationIds = new List<int>();
        var stub = this.AddConversationStub(new StubConversationService
        {
            GetConversationsHandler = _ => Task.FromResult<IReadOnlyList<ConversationSummaryDto>>(new[]
            {
                new ConversationSummaryDto
                {
                    Id = 5,
                    OtherUser = new UserListItemDto
                    {
                        UserId = "other-user",
                        UserName = "other",
                        DisplayName = "Other Painter"
                    }
                }
            }),
            GetMessagesHandler = (_, _, _) => Task.FromResult(new PagedResult<DirectMessageDto>
            {
                Items = new[]
                {
                    new DirectMessageDto
                    {
                        Id = 1,
                        ConversationId = 5,
                        SenderUserId = "other-user",
                        SenderDisplayName = "Other Painter",
                        Body = "Existing message",
                        SentUtc = System.DateTime.UtcNow.AddMinutes(-2),
                        IsMine = false
                    }
                },
                PageNumber = 1,
                PageSize = 50,
                TotalCount = 1
            }),
            MarkReadHandler = conversationId =>
            {
                markedReadConversationIds.Add(conversationId);
                return Task.CompletedTask;
            }
        });

        var cut = Render<Messages>(parameters => parameters.Add(p => p.ConversationId, 5));
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Existing message"));

        stub.RaiseMessageReceived(new DirectMessageDto
        {
            Id = 2,
            ConversationId = 5,
            SenderUserId = "other-user",
            SenderDisplayName = "Other Painter",
            Body = "Live message",
            SentUtc = System.DateTime.UtcNow,
            IsMine = false
        });

        cut.WaitForAssertion(() =>
        {
            cut.Markup.Should().Contain("Live message");
            markedReadConversationIds.Should().Contain(5);
        });
    }

    [Fact]
    public void ThreadLoadFailure_ShowsRecoverableErrorState()
    {
        this.SetAuthenticatedUser("viewer-user", "viewer");
        this.AddConversationStub(new StubConversationService
        {
            GetConversationsHandler = _ => Task.FromResult<IReadOnlyList<ConversationSummaryDto>>(new[]
            {
                new ConversationSummaryDto
                {
                    Id = 5,
                    OtherUser = new UserListItemDto
                    {
                        UserId = "other-user",
                        UserName = "other",
                        DisplayName = "Other Painter"
                    }
                }
            }),
            GetMessagesHandler = (_, _, _) => throw new System.InvalidOperationException("boom")
        });

        var cut = Render<Messages>(parameters => parameters.Add(p => p.ConversationId, 5));

        cut.WaitForAssertion(() =>
        {
            cut.Find("[data-testid='messages-thread-error']").TextContent.Should().Contain("This conversation didn't load");
        });
    }
}
