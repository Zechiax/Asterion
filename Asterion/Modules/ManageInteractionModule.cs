using System.Globalization;
using Asterion.Attributes;
using Asterion.Common;
using Asterion.ComponentBuilders;
using Asterion.Database.Models;
using Asterion.EmbedBuilders;
using Asterion.Interfaces;
using Asterion.Services.Modrinth;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using Modrinth;

namespace Asterion.Modules;

public enum ManageTab
{
    Projects,
    Creators,
    General,
    Notifications,

    /// <summary>Default filters of the channel the panel is limited to, only shown with <c>/manage channel:</c></summary>
    Channel
}

/// <summary>
///     The <c>/manage</c> panel: tabs with the subscribed projects, the followed creators and the server settings.
///     The panel is ephemeral, the owner's ID (who ran the command) is still the first part of every custom ID
///     (<c>list:{owner}:{tab}:{page}:{action}</c>) for <see cref="DoUserCheck" />.
///     With <c>/manage channel:</c> the lists only show what sends to that channel (and its threads and forum posts),
///     and a channel tab has the channel's default filters; the channel rides along in the tab part of the custom IDs
///     (<c>p.{channelId}</c>), in <see cref="OwnerScope" />, and in the list position of the settings panels.
///     All state is in the custom IDs, so the buttons survive restarts.
///     The server tabs are only for administrators, everything else also for the manage role.
/// </summary>
[RequireContext(ContextType.Guild)]
[RequireUserPermission(GuildPermission.Administrator, Group = "ManageSubs")]
[DoManageSubsRoleCheck(Group = "ManageSubs")]
// ReSharper disable once ClassNeverInstantiated.Global
public class ManageInteractionModule(
    ILocalizationService localizationService,
    IGuildCultureProvider cultureProvider,
    IGuildService guildService,
    ISubscriptionService subscriptionService,
    IFollowService followService,
    IModrinthClient modrinthClient,
    ModrinthService modrinthService,
    IChannelSettingsService channelSettingsService)
    : AsterionInteractionModuleBase(localizationService, cultureProvider)
{
    // "list" as the panel started as the /list command, kept so its messages keep working
    public const string PanelButtonId = "list";
    public const string AddProjectButtonId = "manage-add-project";
    public const string AddFollowButtonId = "manage-add-follow";
    public const string AddProjectModalId = "manage-add-project-modal";
    public const string AddFollowModalId = "manage-add-follow-modal";

    private const string ProjectInputId = "project";
    private const string UsernameInputId = "username";
    private const string ChannelInputId = "channel";
    private const string NewProjectChannelInputId = "new_project_channel";
    private const string EventsInputId = "events";

    /// <param name="list">Page of the list to go back to, with the channel the list was limited to</param>
    public static ButtonBuilder BackButton(ulong ownerId, ManageTab tab, ListPosition list, ILocalizationService loc,
        CultureInfo? culture)
    {
        return new ButtonBuilder(loc.Get("button-back", culture),
            PanelButtonCustomId(ownerId, tab, list.Page, "back", list.Channel), ButtonStyle.Secondary);
    }

    /// <summary>
    ///     Custom ID of a button that shows the tab's page of the panel
    /// </summary>
    /// <param name="scopeChannel">Channel the panel is limited to, null for the whole server</param>
    public static string PanelButtonCustomId(ulong ownerId, ManageTab tab, int page, string action,
        ulong? scopeChannel = null)
    {
        return $"{PanelButtonId}:{ownerId}:{TabId(tab, scopeChannel)}:{page}:{action}";
    }

    /// <summary>
    ///     Builds the panel. Without a tab, it opens on projects, or on creators if there are no projects.
    ///     The server tabs fall back to projects for users who can't manage the server.
    /// </summary>
    /// <param name="ownerId">The only user who can use the panel's buttons</param>
    /// <param name="canManageServer">If the owner may open the server tabs (is an administrator)</param>
    /// <param name="notice">Short note under the header, e.g. "Stopped following X"</param>
    /// <param name="scope">Channel the lists are limited to (<c>/manage channel:</c>), null for the whole server</param>
    /// <param name="channelSettingsService">Needed for the channel tab, which is only shown with a scope</param>
    public static async Task<MessageComponent> BuildPanelAsync(ISubscriptionService subscriptionService,
        IGuildService guildService, IFollowService followService, ulong guildId, ulong ownerId, ManageTab? tab,
        int page, bool canManageServer, ILocalizationService loc, CultureInfo? culture, string? notice = null,
        ManageScope? scope = null, IChannelSettingsService? channelSettingsService = null)
    {
        var allEntries = await subscriptionService.GetSubscriptionsAsync(guildId);
        var entries = allEntries
            .Where(e => scope is null || scope.Contains(e.CustomUpdateChannel))
            .OrderBy(e => e.Project.Title ?? e.ProjectId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.ProjectId)
            .ToList();

        // Follows with their projects are only loaded for the creators tab or a scope, otherwise the count is enough
        IList<ModrinthFollow>? scopedFollows = scope is null
            ? null
            : (await followService.GetFollowsAsync(guildId))
            .Where(f => scope.Contains(f.CustomUpdateChannel) || scope.Contains(f.NewProjectChannel))
            .ToList();
        var followCount = scopedFollows?.Count ?? await followService.CountFollowsAsync(guildId);

        var shownTab = tab ?? (entries.Count == 0 && followCount > 0 ? ManageTab.Creators : ManageTab.Projects);
        if (!canManageServer && shownTab is ManageTab.General or ManageTab.Notifications)
            shownTab = ManageTab.Projects;
        if (scope is null && shownTab == ManageTab.Channel)
            shownTab = ManageTab.Projects;

        var scopeChannel = scope?.ChannelId;
        var ownerScope = new OwnerScope(ownerId, scopeChannel);

        ButtonBuilder TabButton(ManageTab buttonTab, string label, bool enabled = true)
        {
            return new ButtonBuilder(label, PanelButtonCustomId(ownerId, buttonTab, 0, "tab", scopeChannel),
                buttonTab == shownTab ? ButtonStyle.Primary : ButtonStyle.Secondary,
                isDisabled: buttonTab == shownTab || !enabled);
        }

        var tabList = new List<ButtonBuilder>
        {
            TabButton(ManageTab.Projects, loc.Get("list-tab-projects", culture, new { count = entries.Count })),
            TabButton(ManageTab.Creators, loc.Get("list-tab-creators", culture, new { count = followCount }))
        };
        if (scope is not null)
            tabList.Add(TabButton(ManageTab.Channel, loc.Get("manage-tab-channel", culture)));
        tabList.Add(TabButton(ManageTab.General, loc.Get("manage-tab-general", culture), canManageServer));
        tabList.Add(TabButton(ManageTab.Notifications, loc.Get("manage-tab-notifications", culture),
            canManageServer));
        var tabs = tabList.ToArray();

        // Limited lists say so under their description
        string ListDescription(string key)
        {
            var description = loc.Get(key, culture);
            return scope is null
                ? description
                : description + "\n-# " + loc.Get("manage-scope-note", culture,
                    new { channel = MentionUtils.MentionChannel(scope.ChannelId) });
        }

        switch (shownTab)
        {
            case ManageTab.Channel:
            {
                var guild = await guildService.GetGuildAsync(guildId);
                if (guild is null || scope is null)
                    return SettingsPanelBuilder.BuildMessage(loc.Get("error-internal", culture),
                        ServerSettingsPanelBuilder.Accent);

                ChannelSettings? settings = null;
                IReleaseFilterable? parentDefaults = null;
                if (channelSettingsService is not null)
                {
                    settings = await channelSettingsService.GetAsync(guildId, scope.ChannelId);
                    if (settings?.ParentChannelId is { } parentId)
                        parentDefaults = await channelSettingsService.GetEffectiveDefaultsAsync(guildId, parentId);
                }

                var allChannels = new ButtonBuilder(loc.Get("button-all-channels", culture),
                    PanelButtonCustomId(ownerId, ManageTab.Projects, 0, "all"), ButtonStyle.Secondary);
                var container = ChannelSettingsPanelBuilder.Build(scope.ChannelId, settings, parentDefaults,
                    settings?.ParentChannelId, guild.GuildSettings, entries.Count + followCount, ownerId, loc,
                    culture, notice, [allChannels]);

                return new ComponentBuilderV2()
                    .AddComponent(new ActionRowBuilder().AddComponents(tabs))
                    .AddComponent(container)
                    .Build();
            }
            case ManageTab.General or ManageTab.Notifications:
            {
                var guild = await guildService.GetGuildAsync(guildId);
                if (guild is null)
                    return SettingsPanelBuilder.BuildMessage(loc.Get("error-internal", culture),
                        ServerSettingsPanelBuilder.Accent);

                // The danger zone removes everything of the server, not only what the scope shows
                var totalFollows = scope is null ? followCount : await followService.CountFollowsAsync(guildId);
                var container = shownTab == ManageTab.General
                    ? ServerSettingsPanelBuilder.BuildGeneral(guild, ownerScope, allEntries.Count, totalFollows,
                        loc.AvailableLocales, loc, culture, notice)
                    : ServerSettingsPanelBuilder.BuildNotifications(guild.GuildSettings, ownerScope, loc, culture,
                        notice);

                return new ComponentBuilderV2()
                    .AddComponent(new ActionRowBuilder().AddComponents(tabs))
                    .AddComponent(container)
                    .Build();
            }
            case ManageTab.Creators:
                return BuildPage(scopedFollows ?? await followService.GetFollowsAsync(guildId), page, ownerId,
                    ManageTab.Creators, scopeChannel,
                    loc.Get("follow-list-title", culture),
                    ListDescription("follow-list-description"),
                    SettingsPanelBuilder.FollowAccent,
                    follow => FollowEmbedBuilder.FormatListEntry(follow, loc, culture),
                    (follow, shownPage) =>
                        $"{FollowComponentBuilder.OpenButtonId}:{ownerId}:{follow.Id}:{new ListPosition(shownPage, scopeChannel)}",
                    new ButtonBuilder(loc.Get("button-follow-creator", culture), $"{AddFollowButtonId}:{ownerScope}",
                        ButtonStyle.Success),
                    loc.Get("follow-list-empty", culture),
                    loc, culture, notice, tabs);
            default:
                return BuildPage(entries, page, ownerId, ManageTab.Projects, scopeChannel,
                    loc.Get("list-subscriptions-title", culture),
                    ListDescription("list-subscriptions-description"),
                    SettingsPanelBuilder.SubscriptionAccent,
                    entry => FormatSubscriptionEntry(entry, loc, culture),
                    (entry, shownPage) =>
                        $"{EntryInteractionModule.OpenButtonId}:{ownerId}:{entry.ProjectId}:{new ListPosition(shownPage, scopeChannel)}",
                    new ButtonBuilder(loc.Get("button-add-project", culture), $"{AddProjectButtonId}:{ownerScope}",
                        ButtonStyle.Success),
                    loc.Get("list-subscriptions-empty", culture),
                    loc, culture, notice, tabs);
        }
    }

    [SlashCommand("manage", "Manage subscribed projects, followed creators and server settings")]
    public async Task ManageAsync(
        [Summary("channel", "Only show what is sent to this channel or forum, and set its default filters")]
        [ChannelTypes(ChannelType.Text, ChannelType.News, ChannelType.Forum, ChannelType.PublicThread,
            ChannelType.PrivateThread, ChannelType.NewsThread)]
        IGuildChannel? channel = null)
    {
        await DeferAsync(true);

        // Threads of the channel the bot can see now are remembered, so the channel's defaults apply to them
        if (channel is not null)
            await RememberThreadsAsync(channel);

        var scope = await ManageScope.ResolveAsync(Context.Guild, channel?.Id, channelSettingsService);
        var components = await BuildPanelAsync(subscriptionService, guildService, followService, Context.Guild.Id,
            Context.User.Id, null, 0, CanManageServerHere, LocalizationService, CommandCultureInfo, scope: scope,
            channelSettingsService: channelSettingsService);

        await FollowupAsync(components: components, ephemeral: true,
            flags: MessageFlags.ComponentsV2 | MessageFlags.Ephemeral);
    }

    [DoUserCheck]
    [ComponentInteraction(PanelButtonId + ":*:*:*:*")]
    public async Task HandlePanelAsync(ulong ownerId, string tab, int page, string _)
    {
        await DeferAsync();
        var (parsedTab, scopeChannel) = ParseTab(tab);
        await ShowPanelAsync(ownerId, parsedTab, page, scopeChannel: scopeChannel);
    }

    [DoUserCheck]
    [ComponentInteraction(ChannelSettingsPanelBuilder.ReleaseMenuId + ":*:*")]
    public Task HandleChannelReleaseFilterAsync(ulong ownerId, ulong channelId, string[] selectedValues)
    {
        var filter = SettingsPanelBuilder.ParseReleaseFilter(selectedValues);
        return UpdateChannelAsync(ownerId, channelId, c => c.ReleaseFilter = filter);
    }

    [DoUserCheck]
    [ComponentInteraction(ChannelSettingsPanelBuilder.LoaderMenuId + ":*:*")]
    public Task HandleChannelLoaderFilterAsync(ulong ownerId, ulong channelId, string[] selectedValues)
    {
        var filter = SettingsPanelBuilder.ParseLoaderFilter(selectedValues);
        return UpdateChannelAsync(ownerId, channelId, c => c.LoaderFilter = filter);
    }

    [DoUserCheck]
    [ComponentInteraction(ChannelSettingsPanelBuilder.GameVersionButtonId + ":*:*")]
    public async Task HandleChannelGameVersionAsync(ulong ownerId, ulong channelId)
    {
        var settings = await channelSettingsService.GetAsync(Context.Guild.Id, channelId);

        await RespondWithModalAsync(SettingsPanelBuilder.BuildGameVersionModal(
            $"{ChannelSettingsPanelBuilder.GameVersionModalId}:{ownerId}:{channelId}", settings?.GameVersionFilter,
            false, LocalizationService, CommandCultureInfo));
    }

    [DoUserCheck]
    [ComponentInteraction(ChannelSettingsPanelBuilder.ResetButtonId + ":*:*")]
    public async Task HandleChannelResetAsync(ulong ownerId, ulong channelId)
    {
        await DeferAsync();

        var reset = await channelSettingsService.ResetAsync(Context.Guild.Id, channelId);
        await ShowPanelAsync(ownerId, ManageTab.Channel, 0, reset ? Loc("channel-settings-reset-done") : null,
            channelId);
    }

    /// <summary>
    ///     Applies a change to the channel's default filters and shows the channel tab with the saved state
    /// </summary>
    private async Task UpdateChannelAsync(ulong ownerId, ulong channelId, Action<ChannelSettings> update)
    {
        await DeferAsync();
        await channelSettingsService.UpdateAsync(Context.Guild.Id, channelId, update);
        await ShowPanelAsync(ownerId, ManageTab.Channel, 0, scopeChannel: channelId);
    }

    /// <summary>Remembers the parent of the channel's cached threads, or of the channel itself if it is a thread</summary>
    private async Task RememberThreadsAsync(IGuildChannel channel)
    {
        try
        {
            if (channel is IThreadChannel && ChannelAccess.ParentOf(channel) is { } parentId)
                await channelSettingsService.RememberThreadParentAsync(Context.Guild.Id, channel.Id, parentId);

            var entryChannels = (await subscriptionService.GetSubscriptionsAsync(Context.Guild.Id))
                .Select(e => e.CustomUpdateChannel)
                .OfType<ulong>();
            var followChannels = (await followService.GetFollowsAsync(Context.Guild.Id))
                .SelectMany(f => new[] { f.CustomUpdateChannel, f.NewProjectChannel })
                .OfType<ulong>();
            var usedChannels = entryChannels.Concat(followChannels).ToHashSet();

            foreach (var thread in Context.Guild.ThreadChannels)
                if (thread.ParentChannel?.Id == channel.Id && usedChannels.Contains(thread.Id))
                    await channelSettingsService.RememberThreadParentAsync(Context.Guild.Id, thread.Id, channel.Id);
        }
        catch (Exception)
        {
            // Only an optimisation, the panel works without it
        }
    }

    [DoUserCheck]
    [ComponentInteraction(AddProjectButtonId + ":*")]
    public Task HandleAddProjectAsync(string ownerScope)
    {
        var scopeChannel = OwnerScope.Parse(ownerScope).Channel;
        var modalId = scopeChannel is { } ch ? $"{AddProjectModalId}:{ch}" : AddProjectModalId;

        var modal = new ModalBuilder()
            .WithTitle(Loc("manage-add-project-title"))
            .WithCustomId(modalId)
            .AddLabel(Loc("manage-add-project-input"), new TextInputBuilder()
                .WithCustomId(ProjectInputId)
                .WithStyle(TextInputStyle.Short)
                .WithPlaceholder(Loc("manage-add-project-placeholder"))
                .WithMaxLength(200)
                .WithRequired(true))
            .AddLabel(Loc("settings-channel"), ChannelInput(scopeChannel));

        return RespondWithModalAsync(modal.Build());
    }

    [DoUserCheck]
    [ComponentInteraction(AddFollowButtonId + ":*")]
    public Task HandleAddFollowAsync(string ownerScope)
    {
        var scopeChannel = OwnerScope.Parse(ownerScope).Channel;
        var modalId = scopeChannel is { } ch ? $"{AddFollowModalId}:{ch}" : AddFollowModalId;

        var events = FollowComponentBuilder.AddEventOptions(
            new SelectMenuBuilder().WithCustomId(EventsInputId).WithMinValues(1), FollowEvents.All,
            LocalizationService, CommandCultureInfo);

        var modal = new ModalBuilder()
            .WithTitle(Loc("manage-add-follow-title"))
            .WithCustomId(modalId)
            .AddLabel(Loc("manage-add-follow-input"), new TextInputBuilder()
                .WithCustomId(UsernameInputId)
                .WithStyle(TextInputStyle.Short)
                .WithPlaceholder(Loc("manage-add-follow-placeholder"))
                .WithMaxLength(200)
                .WithRequired(true))
            .AddLabel(Loc("settings-channel"), ChannelInput(scopeChannel))
            .AddLabel(Loc("settings-new-project-channel"),
                SettingsPanelBuilder.ChannelPicker(NewProjectChannelInputId, null,
                    Loc("settings-new-project-channel-placeholder"), optional: true).WithRequired(false))
            .AddLabel(Loc("settings-events"), events);

        return RespondWithModalAsync(modal.Build());
    }

    [ModalInteraction(AddProjectModalId)]
    public Task HandleAddProjectSubmitAsync(RawModal modal) => SubmitAddProjectAsync(null);

    [ModalInteraction(AddProjectModalId + ":*")]
    public Task HandleAddProjectSubmitScopedAsync(string scopeChannel, RawModal modal) =>
        SubmitAddProjectAsync(OwnerScope.ParseChannel(scopeChannel));

    private async Task SubmitAddProjectAsync(ulong? scopeChannel)
    {
        await DeferAsync();

        var modal = (SocketModal)Context.Interaction;
        var query = Subscriptions.ParseProjectInput(modal.GetText(ProjectInputId) ?? string.Empty);
        var channelId = SettingsPanelBuilder.ParseSelectedId(modal.GetSelected(ChannelInputId));

        if (channelId is null || !await BotCanSendInAsync(channelId.Value))
        {
            await ShowPanelAsync(Context.User.Id, ManageTab.Projects, 0, ChannelError(channelId), scopeChannel);
            return;
        }

        var result = await Subscriptions.SubscribeAsync(modrinthService, subscriptionService, Context.Guild.Id, query,
            channelId.Value);

        var notice = result.Status switch
        {
            SubscribeStatus.Subscribed => Loc("manage-subscribed", new
            {
                title = Format.Sanitize(result.Project!.Title), channel = MentionUtils.MentionChannel(channelId.Value)
            }),
            SubscribeStatus.AlreadySubscribed => Loc("manage-already-subscribed",
                new { title = Format.Sanitize(result.Project!.Title) }),
            SubscribeStatus.ProjectNotFound => Errors.ProjectNotFound(query).Text(LocalizationService, CommandCultureInfo),
            _ => Loc("error-internal")
        };

        // Open the project's settings, so the new subscription can be set up right away
        var entry = result.Project is null
            ? null
            : await subscriptionService.GetSubscriptionAsync(Context.Guild.Id, result.Project.Id);
        if (entry is null)
        {
            await ShowPanelAsync(Context.User.Id, ManageTab.Projects, 0, notice, scopeChannel);
            return;
        }

        var panel = await EntryInteractionModule.BuildSettingsPanelAsync(entry, Context.User.Id,
            new ListPosition(0, scopeChannel), guildService, modrinthClient, LocalizationService, CommandCultureInfo,
            notice, channelSettingsService);
        await ModifyOriginalResponseAsync(msg => msg.Components = panel);
    }

    [ModalInteraction(AddFollowModalId)]
    public Task HandleAddFollowSubmitAsync(RawModal modal) => SubmitAddFollowAsync(null);

    [ModalInteraction(AddFollowModalId + ":*")]
    public Task HandleAddFollowSubmitScopedAsync(string scopeChannel, RawModal modal) =>
        SubmitAddFollowAsync(OwnerScope.ParseChannel(scopeChannel));

    private async Task SubmitAddFollowAsync(ulong? scopeChannel)
    {
        await DeferAsync();

        var modal = (SocketModal)Context.Interaction;
        var query = modal.GetText(UsernameInputId) ?? string.Empty;
        var channelId = SettingsPanelBuilder.ParseSelectedId(modal.GetSelected(ChannelInputId));
        var newProjectChannelId = SettingsPanelBuilder.ParseSelectedId(modal.GetSelected(NewProjectChannelInputId));

        var events = FollowEvents.None;
        foreach (var value in modal.GetSelected(EventsInputId))
            if (int.TryParse(value, out var flag))
                events |= (FollowEvents)flag;

        if (channelId is null || !await BotCanSendInAsync(channelId.Value))
        {
            await ShowPanelAsync(Context.User.Id, ManageTab.Creators, 0, ChannelError(channelId), scopeChannel);
            return;
        }

        if (newProjectChannelId is not null && !await BotCanSendInAsync(newProjectChannelId.Value))
        {
            await ShowPanelAsync(Context.User.Id, ManageTab.Creators, 0, ChannelError(newProjectChannelId), scopeChannel);
            return;
        }

        var user = Subscriptions.ParseUserInput(query);
        if (user is null)
        {
            await ShowPanelAsync(Context.User.Id, ManageTab.Creators, 0,
                Errors.InputIsProject.Text(LocalizationService, CommandCultureInfo), scopeChannel);
            return;
        }

        var (search, result) = await Subscriptions.FollowUserAsync(modrinthService, followService, Context.Guild.Id,
            user, channelId.Value, events == FollowEvents.None ? FollowEvents.ProjectUpdate : events,
            newProjectChannelId);
        if (result is null)
        {
            await ShowPanelAsync(Context.User.Id, ManageTab.Creators, 0,
                Errors.FromSearch(search).Text(LocalizationService, CommandCultureInfo), scopeChannel);
            return;
        }

        var notice = FollowEmbedBuilder.DescribeAddResult(result, search.Payload.User.Username,
            MentionUtils.MentionChannel(channelId.Value), LocalizationService, CommandCultureInfo);

        // Open the follow's settings, so the new follow can be set up right away
        if (result.Follow is null)
        {
            await ShowPanelAsync(Context.User.Id, ManageTab.Creators, 0, notice, scopeChannel);
            return;
        }

        var follow = await followService.GetFollowAsync(Context.Guild.Id, result.Follow.Id) ?? result.Follow;
        var panel = await FollowInteractionModule.BuildSettingsPanelAsync(followService, guildService, follow,
            Context.User.Id, new ListPosition(0, scopeChannel), LocalizationService, CommandCultureInfo, notice,
            channelSettingsService);
        await ModifyOriginalResponseAsync(msg => msg.Components = panel);
    }

    private async Task ShowPanelAsync(ulong ownerId, ManageTab tab, int page, string? notice = null,
        ulong? scopeChannel = null)
    {
        var scope = await ManageScope.ResolveAsync(Context.Guild, scopeChannel, channelSettingsService);
        var components = await BuildPanelAsync(subscriptionService, guildService, followService, Context.Guild.Id,
            ownerId, tab, page, CanManageServerHere, LocalizationService, CommandCultureInfo, notice, scope,
            channelSettingsService);

        await ModifyOriginalResponseAsync(msg => msg.Components = components);
    }

    /// <summary>
    ///     Channel picker for the modals, preferring the scoped channel (if sendable) then the current channel
    /// </summary>
    private SelectMenuBuilder ChannelInput(ulong? scopeChannel = null)
    {
        ulong? current = scopeChannel is { } scoped && Context.Guild.GetTextChannel(scoped) is not null
            ? scoped
            : Context.Channel is ITextChannel
                ? Context.Channel.Id
                : null;

        return SettingsPanelBuilder.ChannelPicker(ChannelInputId, current, Loc("settings-channel-placeholder"));
    }

    private string ChannelError(ulong? channelId)
    {
        var card = channelId is null
            ? Errors.InvalidChannel
            : Warnings.BotCannotSend(MentionUtils.MentionChannel(channelId.Value));

        return card.Text(LocalizationService, CommandCultureInfo);
    }

    private string Loc(string key)
    {
        return LocalizationService.Get(key, CommandCultureInfo);
    }

    private string Loc(string key, object args)
    {
        return LocalizationService.Get(key, CommandCultureInfo, args);
    }

    private static MessageComponent BuildPage<T>(IList<T> items, int page, ulong ownerId, ManageTab tab,
        ulong? scopeChannel, string title, string description, Color accent, Func<T, string> rowText,
        Func<T, int, string> settingsButtonId, ButtonBuilder addButton, string emptyText, ILocalizationService loc,
        CultureInfo? culture, string? notice, IEnumerable<ButtonBuilder> tabs)
    {
        // Clamp here too, the settings buttons need the page actually shown to come back to it
        var shownPage = Math.Clamp(page, 0, ListPageBuilder.GetPageCount(items.Count) - 1);

        return ListPageBuilder.Build(items, shownPage, title, description, accent,
            $"{PanelButtonId}:{ownerId}:{TabId(tab, scopeChannel)}",
            rowText,
            item => new ButtonBuilder(loc.Get("button-settings", culture), settingsButtonId(item, shownPage),
                ButtonStyle.Secondary),
            emptyText, loc, culture, notice, [addButton], tabs).Components;
    }

    private static string FormatSubscriptionEntry(ModrinthEntry entry, ILocalizationService loc, CultureInfo? culture)
    {
        var title = Format.Sanitize(entry.Project.Title ?? entry.ProjectId);
        var since = TimestampTag.FromDateTime(entry.Created, TimestampTagStyles.ShortDate).ToString();

        if (entry.CustomUpdateChannel is not { } channelId)
            return loc.Get("list-subscription-entry-no-channel", culture,
                new { title, id = entry.ProjectId, since });

        return loc.Get("list-subscription-entry", culture, new
        {
            title,
            id = entry.ProjectId,
            channel = MentionUtils.MentionChannel(channelId),
            since
        });
    }

    /// <summary>The tab part of the panel's custom IDs: <c>p</c>, or <c>p.{channelId}</c> with a scope</summary>
    private static string TabId(ManageTab tab, ulong? scopeChannel = null)
    {
        var id = tab switch
        {
            ManageTab.Creators => "c",
            ManageTab.General => "g",
            ManageTab.Notifications => "n",
            ManageTab.Channel => "h",
            _ => "p"
        };

        return scopeChannel is { } channel ? $"{id}.{channel}" : id;
    }

    private static (ManageTab Tab, ulong? ScopeChannel) ParseTab(string tabId)
    {
        var separator = tabId.IndexOf('.');
        var id = separator < 0 ? tabId : tabId[..separator];
        ulong? scopeChannel = separator >= 0 && ulong.TryParse(tabId[(separator + 1)..], out var channel)
            ? channel
            : null;

        var tab = id switch
        {
            "c" => ManageTab.Creators,
            "g" => ManageTab.General,
            "n" => ManageTab.Notifications,
            "h" => ManageTab.Channel,
            _ => ManageTab.Projects
        };

        return (tab, scopeChannel);
    }
}
