using Asterion.Database.Models;
using Asterion.Services.Notifications;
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
}
