using Asterion.Attributes;
using Asterion.AutocompleteHandlers;
using Asterion.Common;
using Asterion.ComponentBuilders;
using Asterion.Interfaces;
using Asterion.Services.Messages;
using Asterion.Services.Modrinth;
using Discord;
using Discord.Interactions;
using Discord.Net;
using Discord.WebSocket;
using Microsoft.Extensions.Logging;

namespace Asterion.Modules;

/// <summary>
///     <c>/clear-messages</c>: deletes messages the bot sent in a channel, all of them or only the ones about one
///     project. Asks for confirmation first; the confirm button carries everything needed
///     (<c>clear-ok:{ownerId}:{channelId}:{projectId or -}:{limit}</c>).
/// </summary>
[RequireContext(ContextType.Guild)]
[RequireUserPermission(GuildPermission.Administrator, Group = "ManageSubs")]
[DoManageSubsRoleCheck(Group = "ManageSubs")]
// ReSharper disable once ClassNeverInstantiated.Global
public class ClearMessagesModule(
    ILocalizationService localizationService,
    IGuildCultureProvider cultureProvider,
    ModrinthService modrinthService,
    BotMessageCleaner cleaner,
    ILogger<ClearMessagesModule> logger)
    : AsterionInteractionModuleBase(localizationService, cultureProvider)
{
    public const string ConfirmButtonId = "clear-ok";
    public const string CancelButtonId = "clear-no";
    public const int DefaultLimit = 100;
    private const string NoProject = "-";

    private static readonly Color Accent = Color.DarkRed;

    [SlashCommand("clear-messages", "Delete messages the bot sent in a channel, all of them or only about one project")]
    public async Task ClearMessagesAsync(
        [Summary("channel", "Channel, thread or forum post to clean up, this channel if not set")]
        [ChannelTypes(ChannelType.Text, ChannelType.News, ChannelType.PublicThread, ChannelType.PrivateThread,
            ChannelType.NewsThread)]
        IGuildChannel? channel = null,
        [Summary("project", "Only delete messages about this project (ID, slug or link)")]
        [Autocomplete(typeof(SubscribedIdAutocompletionHandler))]
        string? project = null,
        [Summary("limit", "How many of the latest messages of the channel to look through, 100 if not set")]
        [MinValue(1)] [MaxValue(BotMessageCleaner.MaxScanLimit)]
        int limit = DefaultLimit)
    {
        await DeferAsync(true);

        var channelId = channel?.Id ?? Context.Channel.Id;
        var target = await ChannelAccess.GetSendableChannelAsync(Context.Client, Context.Guild.Id, channelId);
        if (target is null || !CanRead(target))
        {
            await SendStatusAsync(Errors.ClearNoPermission(MentionUtils.MentionChannel(channelId)));
            return;
        }

        string? projectId = null;
        string? title = null;
        if (!string.IsNullOrWhiteSpace(project))
        {
            var query = Subscriptions.ParseProjectInput(project);
            var found = await modrinthService.GetProject(query);
            if (found is null)
            {
                await SendStatusAsync(Errors.ProjectNotFound(query));
                return;
            }

            projectId = found.Id;
            title = found.Title;
        }

        var mention = MentionUtils.MentionChannel(channelId);
        var question = projectId is null
            ? Loc("clear-confirm-all", new { channel = mention, limit })
            : Loc("clear-confirm-project", new { channel = mention, limit, title = Format.Sanitize(title) });

        var ids = $"{Context.User.Id}:{channelId}:{projectId ?? NoProject}:{limit}";
        await FollowupAsync(components: SettingsPanelBuilder.BuildMessage(question, Accent,
                new ButtonBuilder(Loc("button-delete"), $"{ConfirmButtonId}:{ids}", ButtonStyle.Danger),
                new ButtonBuilder(Loc("button-cancel"), $"{CancelButtonId}:{ids}", ButtonStyle.Secondary)),
            ephemeral: true, flags: MessageFlags.ComponentsV2 | MessageFlags.Ephemeral);
    }

    [DoUserCheck]
    [ComponentInteraction(ConfirmButtonId + ":*:*:*:*", runMode: RunMode.Async)]
    public async Task HandleConfirmAsync(ulong ownerId, ulong channelId, string projectId, int limit)
    {
        await DeferAsync();

        var target = await ChannelAccess.GetSendableChannelAsync(Context.Client, Context.Guild.Id, channelId);
        if (target is null || !CanRead(target))
        {
            await TryShowAsync(Errors.ClearNoPermission(MentionUtils.MentionChannel(channelId))
                .Text(LocalizationService, CommandCultureInfo));
            return;
        }

        await TryShowAsync(Loc("clear-running"));

        var id = projectId == NoProject ? null : projectId;
        string? slug = null;
        if (id is not null)
            slug = (await modrinthService.GetProject(id))?.Slug;

        try
        {
            var result = await cleaner.ClearAsync(Context.Guild.Id, target, id, slug, limit);
            await TryShowAsync(result.Failed == 0
                ? Loc("clear-done", new { count = result.Deleted, channel = MentionUtils.MentionChannel(channelId) })
                : Loc("clear-done-failed", new
                {
                    count = result.Deleted, failed = result.Failed, channel = MentionUtils.MentionChannel(channelId)
                }));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to clear messages in channel {ChannelId} of guild {GuildId}", channelId,
                Context.Guild.Id);
            await TryShowAsync(Errors.Internal.Text(LocalizationService, CommandCultureInfo));
        }
    }

    [DoUserCheck]
    [ComponentInteraction(CancelButtonId + ":*:*:*:*")]
    public async Task HandleCancelAsync(ulong ownerId, ulong channelId, string projectId, int limit)
    {
        await DeferAsync();
        await TryShowAsync(Loc("clear-cancelled"));
    }

    /// <summary>
    ///     Updates the ephemeral response. Deleting many messages older than 14 days can outlive Discord's 15-minute
    ///     interaction token window, so token-expiry errors are swallowed instead of crashing the command.
    /// </summary>
    private async Task TryShowAsync(string text)
    {
        try
        {
            await ModifyOriginalResponseAsync(msg => msg.Components = SettingsPanelBuilder.BuildMessage(text, Accent));
        }
        catch (HttpException ex)
        {
            logger.LogDebug(ex, "Could not update /clear-messages status response (interaction token may have expired)");
        }
    }

    /// <summary>If the bot can read the channel's history, the messages are found there</summary>
    private bool CanRead(IMessageChannel channel)
    {
        // Threads that are not cached are checked in their parent channel
        var guildChannel = channel as SocketGuildChannel ??
                           (ChannelAccess.ParentOf(channel) is { } parentId ? Context.Guild.GetChannel(parentId) : null);
        if (guildChannel is null)
            return false;

        var permissions = Context.Guild.CurrentUser.GetPermissions(guildChannel);
        return permissions.ViewChannel && permissions.ReadMessageHistory;
    }

    private string Loc(string key)
    {
        return LocalizationService.Get(key, CommandCultureInfo);
    }

    private string Loc(string key, object args)
    {
        return LocalizationService.Get(key, CommandCultureInfo, args);
    }
}
