using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MiniPainterHub.Common.DTOs;
using MiniPainterHub.Server.Data;
using MiniPainterHub.Server.Entities;
using MiniPainterHub.Server.Identity;
using MiniPainterHub.Server.Tests.Infrastructure;
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace MiniPainterHub.Server.Tests.Data;

public sealed class HobbyProjectMigrationTests
{
    private readonly ITestOutputHelper _output;

    public HobbyProjectMigrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private const string PreviousMigration = "20260713025842_AddGoogleAuthentication";
    private const string HobbyProjectMigration = "20260713194528_AddHobbyProjects";

    [Fact]
    [Trait("Category", "SqlServer")]
    public async Task AddHobbyProjects_UpgradesWithoutBackfill_EnforcesRelationalIndexes_AndRoundTrips()
    {
        var connectionString = SqlServerTestDatabase.CreateConnectionString("HobbyProjectMigration");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        await using var context = new AppDbContext(options);
        try
        {
            var migrator = context.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            await SqlServerTestDatabase.VerifyAsync(context, _output);
            (await TableExistsAsync(context, "HobbyProjects")).Should().BeFalse();

            var owner = new ApplicationUser
            {
                Id = "migration-owner",
                UserName = "migration-owner",
                NormalizedUserName = "MIGRATION-OWNER",
                Email = "migration-owner@example.test",
                NormalizedEmail = "MIGRATION-OWNER@EXAMPLE.TEST",
                SecurityStamp = Guid.NewGuid().ToString("N"),
                ConcurrencyStamp = Guid.NewGuid().ToString("N")
            };
            context.Users.Add(owner);
            await context.SaveChangesAsync();
            var existingPostId = await InsertPostAsync(context, owner.Id, "Existing post", DateTime.UtcNow.AddDays(-1));

            await migrator.MigrateAsync(HobbyProjectMigration);
            (await TableExistsAsync(context, "HobbyProjects")).Should().BeTrue();
            (await TableExistsAsync(context, "HobbyProjectEntries")).Should().BeTrue();
            (await context.Posts.CountAsync()).Should().Be(1);
            (await context.HobbyProjectEntries.CountAsync()).Should().Be(0, "the migration must not backfill existing posts");

            var secondPostId = await InsertPostAsync(context, owner.Id, "Post 2", DateTime.UtcNow);
            var thirdPostId = await InsertPostAsync(context, owner.Id, "Post 3", DateTime.UtcNow);
            var firstProject = NewProject(owner.Id, "First project");
            var secondProject = NewProject(owner.Id, "Second project");
            context.HobbyProjects.AddRange(firstProject, secondProject);
            await context.SaveChangesAsync();

            context.HobbyProjectEntries.Add(new HobbyProjectEntry
            {
                ProjectId = firstProject.Id,
                PostId = existingPostId,
                LinkedUtc = DateTime.UtcNow
            });
            await context.SaveChangesAsync();

            await using (var duplicateContext = new AppDbContext(options))
            {
                duplicateContext.HobbyProjectEntries.Add(new HobbyProjectEntry
                {
                    ProjectId = secondProject.Id,
                    PostId = existingPostId,
                    LinkedUtc = DateTime.UtcNow
                });
                await FluentActions.Invoking(async () => await duplicateContext.SaveChangesAsync())
                    .Should().ThrowAsync<DbUpdateException>("one post may belong to only one project");
            }

            context.HobbyProjectEntries.AddRange(
                new HobbyProjectEntry { ProjectId = firstProject.Id, PostId = secondPostId, LinkedUtc = DateTime.UtcNow },
                new HobbyProjectEntry { ProjectId = firstProject.Id, PostId = thirdPostId, LinkedUtc = DateTime.UtcNow });
            await context.SaveChangesAsync();
            var showcaseEntries = await context.HobbyProjectEntries
                .Where(entry => entry.ProjectId == firstProject.Id && entry.PostId != existingPostId)
                .OrderBy(entry => entry.PostId)
                .ToListAsync();
            showcaseEntries[0].ShowcaseOrder = 1;
            await context.SaveChangesAsync();
            showcaseEntries[1].ShowcaseOrder = 1;
            await FluentActions.Invoking(async () => await context.SaveChangesAsync())
                .Should().ThrowAsync<DbUpdateException>("non-null showcase order is unique within a project");
            context.ChangeTracker.Clear();

            await migrator.MigrateAsync(PreviousMigration);
            (await TableExistsAsync(context, "HobbyProjectEntries")).Should().BeFalse();
            (await TableExistsAsync(context, "HobbyProjects")).Should().BeFalse();
            (await context.Posts.CountAsync()).Should().Be(3, "downgrade must leave existing posts untouched");

            await migrator.MigrateAsync(HobbyProjectMigration);
            (await TableExistsAsync(context, "HobbyProjects")).Should().BeTrue();
            (await context.HobbyProjectEntries.CountAsync()).Should().Be(0);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    private static HobbyProject NewProject(string ownerUserId, string title) =>
        new()
        {
            OwnerUserId = ownerUserId,
            Title = title,
            Description = "Migration test project.",
            Kind = HobbyProjectKinds.Miniature,
            Status = HobbyProjectStatuses.Planning,
            CreatedUtc = DateTime.UtcNow,
            UpdatedUtc = DateTime.UtcNow
        };

    // Seed only columns present in both historical schemas under test.
    private static async Task<int> InsertPostAsync(AppDbContext context, string ownerId, string title, DateTime createdUtc)
    {
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Posts (CreatedById, Title, Content, CreatedUtc, UpdatedUtc, IsDeleted)
            VALUES ({ownerId}, {title}, N'Migration constraint check.', {createdUtc}, {createdUtc}, 0)
            """);
        return await context.Posts.Where(p => p.Title == title).Select(p => p.Id).SingleAsync();
    }

    private static async Task<bool> TableExistsAsync(AppDbContext context, string tableName)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CASE WHEN OBJECT_ID(@qualifiedName, N'U') IS NULL THEN 0 ELSE 1 END";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@qualifiedName";
        parameter.Value = $"[dbo].[{tableName}]";
        command.Parameters.Add(parameter);
        return Convert.ToInt32(await command.ExecuteScalarAsync()) == 1;
    }
}
