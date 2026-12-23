using Asterion.Database;
using Asterion.Database.Models;
using Asterion.Services.Channels;
using Asterion.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Modrinth.Models;
using Modrinth.Models.Enums.Project;
using Version = Modrinth.Models.Version;

namespace Asterion.Test.Notifications;

[TestFixture]
public class GameVersionFilterTests
{
    private static ModrinthEntry MakeEntry(string[]? gameVersionFilter = null, ReleaseType? releaseFilter = null,
        ulong? channel = null, ulong entryId = 1, ulong guildId = 1)
    {
        return new ModrinthEntry
        {
            EntryId = entryId,
            ArrayId = 1,
            ProjectId = "project",
            GuildId = guildId,
            Guild = new Guild { GuildId = guildId, GuildSettings = new GuildSettings() },
            Created = DateTime.UtcNow,
            CustomUpdateChannel = channel,
            ReleaseFilter = releaseFilter,
            GameVersionFilter = gameVersionFilter
        };
    }

    private static Version MakeVersion(ProjectVersionType type = ProjectVersionType.Release,
        params string[] gameVersions)
    {
        return new Version
        {
            Id = "version",
            ProjectId = "project",
            ProjectVersionType = type,
            Loaders = ["fabric"],
            GameVersions = gameVersions,
            DatePublished = DateTime.UtcNow
        };
    }

    [TestCase("1.21.1", "1.21.1", true)]
    [TestCase("1.21.1", "1.21.10", false)]
    [TestCase("1.21.x", "1.21", true)]
    [TestCase("1.21.x", "1.21.11", true)]
    [TestCase("1.21.*", "1.21.4", true)]
    [TestCase("1.21.x", "1.210", false)]
    [TestCase("1.21.X", "1.21.1", true)]
    [TestCase("26.3", "26.3", true)]
    [TestCase("26.x", "26.3.1", true)]
    [TestCase("1.20.1", "1.20.10", false)]
    public void MatchesGameVersion(string pattern, string gameVersion, bool expected)
    {
        Assert.That(GameVersionMatcher.Matches(pattern, gameVersion), Is.EqualTo(expected));
    }

    // A version for several game versions is sent when any of them matches
    [TestCase(new[] { "1.20.1" }, new[] { "1.20.1", "1.20.2" }, true)]
    [TestCase(new[] { "1.20.1" }, new[] { "1.21", "1.21.1" }, false)]
    [TestCase(new[] { "1.20.1", "1.21.x" }, new[] { "1.21.1" }, true)]
    // Empty array overrides the defaults to allow all game versions
    [TestCase(new string[0], new[] { "1.12.2" }, true)]
    public void EntryGameVersionFilter(string[] filter, string[] gameVersions, bool expected)
    {
        var settings = new GuildSettings { DefaultGameVersionFilter = ["26.3"] };

        Assert.That(NotificationFilterEvaluator.ShouldNotify(MakeEntry(filter), MakeVersion(gameVersions: gameVersions),
            settings), Is.EqualTo(expected));
    }

    [Test]
    public void ServerDefaultGameVersionsApplyWhenNothingElseIsSet()
    {
        var settings = new GuildSettings { DefaultGameVersionFilter = ["1.20.1"] };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(NotificationFilterEvaluator.ShouldNotify(MakeEntry(), MakeVersion(gameVersions: "1.20.1"),
                settings), Is.True);
            Assert.That(NotificationFilterEvaluator.ShouldNotify(MakeEntry(), MakeVersion(gameVersions: "1.21.1"),
                settings), Is.False);
        }
    }

    [Test]
    public void ChannelDefaultsSitBetweenTheEntryAndTheServer()
    {
        var settings = new GuildSettings
        {
            DefaultGameVersionFilter = ["1.20.1"], DefaultReleaseFilter = GuildSettings.AllReleaseTypes
        };
        var channel = new MergedChannelDefaults(ReleaseType.Release, null, ["1.21.x"]);

        using (Assert.EnterMultipleScope())
        {
            // The channel's game versions win over the server's
            Assert.That(NotificationFilterEvaluator.ShouldNotify(MakeEntry(), MakeVersion(gameVersions: "1.21.1"),
                settings, channel), Is.True);
            Assert.That(NotificationFilterEvaluator.ShouldNotify(MakeEntry(), MakeVersion(gameVersions: "1.20.1"),
                settings, channel), Is.False);
            // The channel only allows releases
            Assert.That(NotificationFilterEvaluator.ShouldNotify(MakeEntry(),
                MakeVersion(ProjectVersionType.Beta, "1.21.1"), settings, channel), Is.False);
            // The entry's own filter wins over the channel's
            Assert.That(NotificationFilterEvaluator.ShouldNotify(MakeEntry(["1.20.1"], ReleaseType.Beta),
                MakeVersion(ProjectVersionType.Beta, "1.20.1"), settings, channel), Is.True);
        }
    }

    [Test]
    public void ThreadsInheritTheFiltersTheyDontSetFromTheirParent()
    {
        var forum = new ChannelSettings { GuildId = 1, ChannelId = 10, ReleaseFilter = ReleaseType.Release };
        forum.GameVersionFilter = ["1.21.1"];
        var post = new ChannelSettings { GuildId = 1, ChannelId = 11, ParentChannelId = 10 };
        post.GameVersionFilter = ["26.3"];
        var rows = new Dictionary<ulong, ChannelSettings> { [10] = forum, [11] = post };

        var merged = ChannelDefaults.Merge(rows, 11);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(merged?.ReleaseFilter, Is.EqualTo(ReleaseType.Release));
            Assert.That(merged?.GameVersionFilter, Is.EqualTo(new[] { "26.3" }));
            Assert.That(merged?.LoaderFilter, Is.Null);
            // A thread with only a parent pointer and a parent without filters has no defaults
            Assert.That(ChannelDefaults.Merge(new Dictionary<ulong, ChannelSettings>
            {
                [11] = new() { GuildId = 1, ChannelId = 11, ParentChannelId = 10 }
            }, 11), Is.Null);
            Assert.That(ChannelDefaults.Merge(rows, 99), Is.Null);
            Assert.That(ChannelDefaults.Merge(rows, null), Is.Null);
        }
    }

    [Test]
    public async Task SchedulerAppliesChannelDefaults()
    {
        await using var provider = InMemoryDb.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        var forum = new ChannelSettings { GuildId = 100, ChannelId = 500 };
        forum.GameVersionFilter = ["1.20.1"];
        db.ChannelSettings.Add(forum);
        db.ChannelSettings.Add(new ChannelSettings { GuildId = 100, ChannelId = 501, ParentChannelId = 500 });
        await db.SaveChangesAsync();

        var project = new Project { Id = "project", Title = "Test Project", Team = "team-1" };
        var version = MakeVersion(gameVersions: "1.21.1");

        // In the forum's post: filtered by the forum's game versions
        var inForumPost = MakeEntry(entryId: 1, guildId: 100, channel: 501);
        // Another channel of the same guild: no channel defaults
        var elsewhere = MakeEntry(entryId: 2, guildId: 100, channel: 600);

        new NotificationScheduler().EnqueueForEntries(db, project, version, [inForumPost, elsewhere]);
        await db.SaveChangesAsync();

        var rows = await db.PendingNotifications.ToListAsync();
        Assert.That(rows.Select(r => r.EntryId), Is.EqualTo(new ulong?[] { 2 }));
    }
}
