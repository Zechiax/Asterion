using Asterion.Common;
using Asterion.Database.Models;
using Asterion.Interfaces;
using Asterion.Modules;
using Asterion.Services.Localization;
using Discord;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Asterion.Test.Lists;

/// <summary>The manage panel limited to one channel with <c>/manage channel:</c></summary>
[TestFixture]
public class ScopedManagePanelTests
{
    private const ulong GuildId = 1;
    private const ulong Owner = 42;
    private const ulong Channel = 500;
    private const ulong ForumPost = 501;

    private static readonly ILocalizationService Loc = new LocalizationService(
        new FluentBundleStore(NullLogger<FluentBundleStore>.Instance), NullLogger<LocalizationService>.Instance);

    private static readonly ManageScope Scope = new(Channel, new HashSet<ulong> { Channel, ForumPost });

    private static Task<MessageComponent> Build(ManageTab tab, int entries = 20)
    {
        // Every third entry sends somewhere else
        var list = Enumerable.Range(1, entries).Select(i => new ModrinthEntry
        {
            EntryId = (ulong)i,
            ProjectId = $"p{i:D2}",
            GuildId = GuildId,
            Created = DateTime.UtcNow,
            CustomUpdateChannel = i % 3 == 0 ? 999UL : i % 2 == 0 ? ForumPost : Channel,
            Project = new ModrinthProject { ProjectId = $"p{i:D2}", Title = $"Project {i:D2}", LastCheckVersion = "v" }
        }).ToList();

        var subscriptionService = Substitute.For<ISubscriptionService>();
        subscriptionService.GetSubscriptionsAsync(GuildId).Returns(list);

        var guildService = Substitute.For<IGuildService>();
        guildService.GetGuildAsync(GuildId).Returns(new Guild
        {
            GuildId = GuildId, GuildSettings = new GuildSettings { GuildId = GuildId, MilestonesEnabled = true }
        });

        var followService = Substitute.For<IFollowService>();
        followService.GetFollowsAsync(GuildId).Returns(new List<ModrinthFollow>
        {
            new() { Id = 1, GuildId = GuildId, TargetId = "u1", TargetName = "user1", CustomUpdateChannel = Channel },
            new() { Id = 2, GuildId = GuildId, TargetId = "u2", TargetName = "user2", CustomUpdateChannel = 999 }
        });

        var channelSettings = Substitute.For<IChannelSettingsService>();
        channelSettings.GetAsync(GuildId, Channel).Returns(new ChannelSettings
        {
            GuildId = GuildId, ChannelId = Channel, ReleaseFilter = ReleaseType.Release
        });

        return ManageInteractionModule.BuildPanelAsync(subscriptionService, guildService, followService, GuildId,
            Owner, tab, 0, true, Loc, null, scope: Scope, channelSettingsService: channelSettings);
    }

    private static List<IMessageComponent> All(MessageComponent components)
    {
        return ComponentTree.Flatten(components);
    }

    [Test]
    public async Task OnlyListsWhatIsSentToTheChannelAndItsThreads()
    {
        var ids = All(await Build(ManageTab.Projects)).OfType<ButtonComponent>().Select(b => b.CustomId).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ids, Does.Contain($"entry-open:42:p01:0.{Channel}"));
            Assert.That(ids, Does.Contain($"entry-open:42:p02:0.{Channel}"));
            Assert.That(ids, Has.None.StartsWith("entry-open:42:p03:"));
            Assert.That(ids, Does.Contain($"manage-add-project:42;{Channel}"));
        }
    }

    [TestCase(ManageTab.Projects)]
    [TestCase(ManageTab.Creators)]
    [TestCase(ManageTab.Channel)]
    [TestCase(ManageTab.General)]
    [TestCase(ManageTab.Notifications)]
    public async Task EveryTabStaysWithinDiscordLimitsAndKeepsTheScope(ManageTab tab)
    {
        var all = All(await Build(tab));
        var ids = all.OfType<ButtonComponent>().Select(b => b.CustomId)
            .Concat(all.OfType<SelectMenuComponent>().Select(m => m.CustomId))
            .Where(id => id is not null)
            .ToList();
        var tabs = all.OfType<ButtonComponent>().Where(b => b.CustomId?.EndsWith(":tab") == true).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ids.Select(id => id.Split(':')[1].Split(';')[0]), Is.All.EqualTo("42"));
            Assert.That(ids, Is.Unique);
            Assert.That(ids.Select(id => id.Length), Is.All.LessThanOrEqualTo(100));
            Assert.That(all, Has.Count.LessThanOrEqualTo(ComponentTree.MaxComponentsPerMessage));
            Assert.That(all.OfType<ActionRowComponent>().Select(r => r.Components.Count),
                Is.All.LessThanOrEqualTo(5));
            // The channel tab is added and every tab keeps the channel
            Assert.That(tabs, Has.Count.EqualTo(5));
            Assert.That(tabs.Select(t => t.CustomId), Is.All.Contains($".{Channel}:"));
        }
    }
}
