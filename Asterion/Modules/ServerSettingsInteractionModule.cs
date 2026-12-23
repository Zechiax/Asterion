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

namespace Asterion.Modules;

/// <summary>
///     Menus and buttons of the server tabs of the manage panel, administrators only
/// </summary>
[RequireUserPermission(GuildPermission.Administrator)]
[RequireContext(ContextType.Guild)]
// ReSharper disable once ClassNeverInstantiated.Global
public class ServerSettingsInteractionModule(
    ILocalizationService localizationService,
    IGuildCultureProvider cultureProvider,
    IGuildService guildService,
    ISubscriptionService subscriptionService,
    IFollowService followService,
    ModrinthService modrinthService)
    : AsterionInteractionModuleBase(localizationService, cultureProvider)
{
    private const int ProjectBatchSize = 100;

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.ManageRoleMenuId + ":*")]
    public Task HandleManageRoleAsync(string ownerScope, string[] selectedValues)
    {
        var roleId = SettingsPanelBuilder.ParseSelectedId(selectedValues);
        return UpdateAsync(OwnerScope.Parse(ownerScope), ManageTab.General, guild => guild.ManageRole = roleId);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.PingRoleMenuId + ":*")]
    public Task HandlePingRoleAsync(string ownerScope, string[] selectedValues)
    {
        var roleId = SettingsPanelBuilder.ParseSelectedId(selectedValues);
        return UpdateAsync(OwnerScope.Parse(ownerScope), ManageTab.General, guild => guild.PingRole = roleId);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.LanguageMenuId + ":*")]
    public async Task HandleLanguageAsync(string ownerScope, string[] selectedValues)
    {
        var selected = selectedValues.FirstOrDefault();
        var language = selected is null or ServerSettingsPanelBuilder.DefaultLanguageValue ? null : selected;

        await UpdateAsync(OwnerScope.Parse(ownerScope), ManageTab.General,
            guild => guild.GuildSettings.Language = language, RefreshCultureAsync);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.MessageStyleMenuId + ":*")]
    public Task HandleMessageStyleAsync(string ownerScope, string[] selectedValues)
    {
        return Enum.TryParse<MessageStyle>(selectedValues.FirstOrDefault(), out var style)
            ? UpdateAsync(OwnerScope.Parse(ownerScope), ManageTab.Notifications,
                guild => guild.GuildSettings.MessageStyle = style)
            : DeferAsync();
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.ChangelogStyleMenuId + ":*")]
    public Task HandleChangelogStyleAsync(string ownerScope, string[] selectedValues)
    {
        return Enum.TryParse<ChangelogStyle>(selectedValues.FirstOrDefault(), out var style)
            ? UpdateAsync(OwnerScope.Parse(ownerScope), ManageTab.Notifications,
                guild => guild.GuildSettings.ChangelogStyle = style)
            : DeferAsync();
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.MilestoneToggleId + ":*")]
    public Task HandleMilestoneToggleAsync(string ownerScope)
    {
        return UpdateAsync(OwnerScope.Parse(ownerScope), ManageTab.Notifications,
            guild => guild.GuildSettings.MilestonesEnabled = !guild.GuildSettings.MilestonesEnabled);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.MilestoneLadderMenuId + ":*")]
    public Task HandleMilestoneLadderAsync(string ownerScope, string[] selectedValues)
    {
        return Enum.TryParse<MilestoneLadder>(selectedValues.FirstOrDefault(), out var ladder)
            ? UpdateAsync(OwnerScope.Parse(ownerScope), ManageTab.Notifications,
                guild => guild.GuildSettings.MilestoneLadder = ladder)
            : DeferAsync();
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.MilestoneChannelMenuId + ":*")]
    public async Task HandleMilestoneChannelAsync(string ownerScope, string[] selectedValues)
    {
        var owner = OwnerScope.Parse(ownerScope);
        // Deselecting sends milestones to the channel of each subscription or follow again
        var channelId = SettingsPanelBuilder.ParseSelectedId(selectedValues);

        if (channelId is not null && !await BotCanSendInAsync(channelId.Value))
        {
            // Show the tab again, so the picker goes back to the saved channel
            await UpdateAsync(owner, ManageTab.Notifications);
            await SendStatusAsync(Warnings.BotCannotSend(MentionUtils.MentionChannel(channelId.Value)));
            return;
        }

        await UpdateAsync(owner, ManageTab.Notifications, guild => guild.GuildSettings.MilestoneChannel = channelId);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.MilestonePingRoleMenuId + ":*")]
    public Task HandleMilestonePingRoleAsync(string ownerScope, string[] selectedValues)
    {
        var roleId = SettingsPanelBuilder.ParseSelectedId(selectedValues);
        return UpdateAsync(OwnerScope.Parse(ownerScope), ManageTab.Notifications,
            guild => guild.GuildSettings.MilestonePingRole = roleId);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.DefaultFiltersButtonId + ":*")]
    public async Task HandleDefaultFiltersAsync(string ownerScope)
    {
        await DeferAsync();
        await ShowDefaultFiltersAsync(OwnerScope.Parse(ownerScope));
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.DefaultReleaseMenuId + ":*")]
    public Task HandleDefaultReleaseFilterAsync(string ownerScope, string[] selectedValues)
    {
        var filter = SettingsPanelBuilder.ParseReleaseFilter(selectedValues);
        return UpdateDefaultFiltersAsync(OwnerScope.Parse(ownerScope),
            filter is null ? null : g => g.GuildSettings.DefaultReleaseFilter = filter.Value);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.DefaultLoaderMenuId + ":*")]
    public Task HandleDefaultLoaderFilterAsync(string ownerScope, string[] selectedValues)
    {
        var loaderFilter = selectedValues.Length > 0 ? selectedValues : null;
        return UpdateDefaultFiltersAsync(OwnerScope.Parse(ownerScope),
            g => g.GuildSettings.DefaultLoaderFilter = loaderFilter);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.DefaultGameVersionButtonId + ":*")]
    public async Task HandleDefaultGameVersionsAsync(string ownerScope)
    {
        var owner = OwnerScope.Parse(ownerScope);
        var guild = await guildService.GetGuildAsync(Context.Guild.Id);
        if (guild is null)
        {
            await SendStatusAsync(Errors.Internal);
            return;
        }

        await RespondWithModalAsync(SettingsPanelBuilder.BuildGameVersionModal(
            ModalId(ServerSettingsPanelBuilder.DefaultGameVersionModalId, owner.Channel),
            guild.GuildSettings.DefaultGameVersionFilter, true, LocalizationService, CommandCultureInfo));
    }

    [ModalInteraction(ServerSettingsPanelBuilder.DefaultGameVersionModalId)]
    public Task HandleDefaultGameVersionsSubmitAsync(RawModal modal) => SubmitDefaultGameVersionsAsync(null);

    [ModalInteraction(ServerSettingsPanelBuilder.DefaultGameVersionModalId + ":*")]
    public Task HandleDefaultGameVersionsSubmitScopedAsync(string scopeChannel, RawModal modal) =>
        SubmitDefaultGameVersionsAsync(OwnerScope.ParseChannel(scopeChannel));

    private async Task SubmitDefaultGameVersionsAsync(ulong? scopeChannel)
    {
        await DeferAsync();

        var input = await FilterModalInteractionModule.ParseGameVersionsAsync(modrinthService,
            ((SocketModal)Context.Interaction).GetText(SettingsPanelBuilder.GameVersionInputId));
        if (input.Invalid.Count > 0)
        {
            await SendStatusAsync(Errors.GameVersionsInvalid(input.Invalid, SettingsPanelBuilder.MaxGameVersions));
            return;
        }

        if (input.TooMany)
        {
            await SendStatusAsync(Errors.GameVersionsTooMany(SettingsPanelBuilder.MaxGameVersions));
            return;
        }

        // The server default has nothing to inherit from: empty and "all" both mean all game versions
        var versions = input.Filter is { Length: > 0 } ? input.Filter : null;

        if (await guildService.UpdateGuildAsync(Context.Guild.Id,
                g => g.GuildSettings.DefaultGameVersionFilter = versions) is null)
        {
            await SendStatusAsync(Errors.Internal);
            return;
        }

        // Only the owner of the panel could open the modal
        await ShowDefaultFiltersAsync(new OwnerScope(Context.User.Id, scopeChannel));
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.KeepMessagesButtonId + ":*")]
    public async Task HandleKeepMessagesAsync(string ownerScope)
    {
        var owner = OwnerScope.Parse(ownerScope);
        var guild = await guildService.GetGuildAsync(Context.Guild.Id);
        if (guild is null)
        {
            await SendStatusAsync(Errors.Internal);
            return;
        }

        await RespondWithModalAsync(ServerSettingsPanelBuilder.BuildKeepMessagesModal(
            guild.GuildSettings.KeepUpdateMessages, LocalizationService, CommandCultureInfo,
            ModalId(ServerSettingsPanelBuilder.KeepMessagesModalId, owner.Channel)));
    }

    [ModalInteraction(ServerSettingsPanelBuilder.KeepMessagesModalId)]
    public Task HandleKeepMessagesSubmitAsync(RawModal modal) => SubmitKeepMessagesAsync(null);

    [ModalInteraction(ServerSettingsPanelBuilder.KeepMessagesModalId + ":*")]
    public Task HandleKeepMessagesSubmitScopedAsync(string scopeChannel, RawModal modal) =>
        SubmitKeepMessagesAsync(OwnerScope.ParseChannel(scopeChannel));

    private async Task SubmitKeepMessagesAsync(ulong? scopeChannel)
    {
        var (valid, keep) = ServerSettingsPanelBuilder.ParseKeepMessages(
            ((SocketModal)Context.Interaction).GetText(ServerSettingsPanelBuilder.KeepMessagesInputId));
        if (!valid)
        {
            await SendStatusAsync(Errors.KeepMessagesInvalid(GuildSettings.MaxKeptUpdateMessages));
            return;
        }

        // Only the owner of the panel could open the modal
        await UpdateAsync(new OwnerScope(Context.User.Id, scopeChannel), ManageTab.General,
            guild => guild.GuildSettings.KeepUpdateMessages = keep);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.ResetOverridesButtonId + ":*")]
    public async Task HandleResetOverridesAsync(string ownerScope)
    {
        var owner = OwnerScope.Parse(ownerScope);
        await DeferAsync();

        var count = await guildService.CountFilterOverridesAsync(Context.Guild.Id);
        if (count == 0)
        {
            await ShowDefaultFiltersAsync(owner);
            return;
        }

        var confirm = ServerSettingsPanelBuilder.BuildResetOverridesConfirm(count, owner, LocalizationService,
            CommandCultureInfo);
        await ModifyOriginalResponseAsync(msg => msg.Components = confirm);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.ResetOverridesConfirmButtonId + ":*")]
    public async Task HandleResetOverridesConfirmAsync(string ownerScope)
    {
        var owner = OwnerScope.Parse(ownerScope);
        await DeferAsync();

        var count = await guildService.ResetFilterOverridesAsync(Context.Guild.Id);
        await ShowDefaultFiltersAsync(owner, Loc("server-reset-overrides-done", new { count }));
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.ResetOverridesCancelButtonId + ":*")]
    public async Task HandleResetOverridesCancelAsync(string ownerScope)
    {
        await DeferAsync();
        await ShowDefaultFiltersAsync(OwnerScope.Parse(ownerScope));
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.SubscribeButtonToggleId + ":*")]
    public Task HandleSubscribeButtonToggleAsync(string ownerScope)
    {
        return UpdateAsync(OwnerScope.Parse(ownerScope), ManageTab.General,
            guild => guild.GuildSettings.ShowSubscribeButton = !(guild.GuildSettings.ShowSubscribeButton ?? true));
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.ChangelogLengthButtonId + ":*")]
    public async Task HandleChangelogLengthAsync(string ownerScope)
    {
        var owner = OwnerScope.Parse(ownerScope);
        var guild = await guildService.GetGuildAsync(Context.Guild.Id);
        if (guild is null)
        {
            await SendStatusAsync(Errors.Internal);
            return;
        }

        await RespondWithModalAsync(ServerSettingsPanelBuilder.BuildChangelogLengthModal(
            guild.GuildSettings.ChangeLogMaxLength, LocalizationService, CommandCultureInfo,
            ModalId(ServerSettingsPanelBuilder.ChangelogLengthModalId, owner.Channel)));
    }

    [ModalInteraction(ServerSettingsPanelBuilder.ChangelogLengthModalId)]
    public Task HandleChangelogLengthSubmitAsync(RawModal modal) => SubmitChangelogLengthAsync(null);

    [ModalInteraction(ServerSettingsPanelBuilder.ChangelogLengthModalId + ":*")]
    public Task HandleChangelogLengthSubmitScopedAsync(string scopeChannel, RawModal modal) =>
        SubmitChangelogLengthAsync(OwnerScope.ParseChannel(scopeChannel));

    private async Task SubmitChangelogLengthAsync(ulong? scopeChannel)
    {
        var modal = (SocketModal)Context.Interaction;
        var length = ServerSettingsPanelBuilder.ParseChangelogLength(
            modal.GetText(ServerSettingsPanelBuilder.ChangelogLengthInputId));

        if (length is null)
        {
            await SendStatusAsync(Errors.ChangelogLengthInvalid(ServerSettingsPanelBuilder.MinChangelogLength,
                ServerSettingsPanelBuilder.MaxChangelogLength));
            return;
        }

        // Only the owner of the panel could open the modal
        await UpdateAsync(new OwnerScope(Context.User.Id, scopeChannel), ManageTab.Notifications,
            guild => guild.GuildSettings.ChangeLogMaxLength = length.Value);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.PreviewButtonId + ":*")]
    public async Task HandlePreviewAsync(string ownerScope)
    {
        await DeferAsync();

        var guild = await guildService.GetGuildAsync(Context.Guild.Id);
        if (guild is null)
        {
            await SendStatusAsync(Errors.Internal);
            return;
        }

        await FollowupAsync(embed: SettingsEmbedBuilder.GetViewSettingsEmbed(guild).Build(), ephemeral: true);
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.UnsubscribeAllButtonId + ":*")]
    public async Task HandleUnsubscribeAllAsync(string ownerScope)
    {
        var owner = OwnerScope.Parse(ownerScope);
        var count = (await subscriptionService.GetSubscriptionsAsync(Context.Guild.Id)).Count;

        await RespondWithModalAsync(ServerSettingsPanelBuilder.BuildDangerModal(
            ModalId(ServerSettingsPanelBuilder.UnsubscribeAllModalId, owner.Channel), "server-unsubscribe-all", count,
            LocalizationService, CommandCultureInfo));
    }

    [ModalInteraction(ServerSettingsPanelBuilder.UnsubscribeAllModalId)]
    public Task HandleUnsubscribeAllSubmitAsync(RawModal modal) => SubmitUnsubscribeAllAsync(null);

    [ModalInteraction(ServerSettingsPanelBuilder.UnsubscribeAllModalId + ":*")]
    public Task HandleUnsubscribeAllSubmitScopedAsync(string scopeChannel, RawModal modal) =>
        SubmitUnsubscribeAllAsync(OwnerScope.ParseChannel(scopeChannel));

    private async Task SubmitUnsubscribeAllAsync(ulong? scopeChannel)
    {
        if (!await CheckConfirmedAsync("server-unsubscribe-all"))
            return;

        await DeferAsync();

        var count = await subscriptionService.RemoveAllSubscriptionsAsync(Context.Guild.Id);

        // Only the owner of the panel could open the modal
        await ShowPanelAsync(new OwnerScope(Context.User.Id, scopeChannel), ManageTab.General,
            Loc("server-unsubscribed-all", new { count }));
    }

    [DoUserCheck]
    [ComponentInteraction(ServerSettingsPanelBuilder.UnfollowAllButtonId + ":*")]
    public async Task HandleUnfollowAllAsync(string ownerScope)
    {
        var owner = OwnerScope.Parse(ownerScope);
        var count = await followService.CountFollowsAsync(Context.Guild.Id);

        await RespondWithModalAsync(ServerSettingsPanelBuilder.BuildDangerModal(
            ModalId(ServerSettingsPanelBuilder.UnfollowAllModalId, owner.Channel), "server-unfollow-all", count,
            LocalizationService, CommandCultureInfo));
    }

    [ModalInteraction(ServerSettingsPanelBuilder.UnfollowAllModalId)]
    public Task HandleUnfollowAllSubmitAsync(RawModal modal) => SubmitUnfollowAllAsync(null);

    [ModalInteraction(ServerSettingsPanelBuilder.UnfollowAllModalId + ":*")]
    public Task HandleUnfollowAllSubmitScopedAsync(string scopeChannel, RawModal modal) =>
        SubmitUnfollowAllAsync(OwnerScope.ParseChannel(scopeChannel));

    private async Task SubmitUnfollowAllAsync(ulong? scopeChannel)
    {
        if (!await CheckConfirmedAsync("server-unfollow-all"))
            return;

        await DeferAsync();

        var count = await followService.RemoveAllFollowsAsync(Context.Guild.Id);

        // Only the owner of the panel could open the modal
        await ShowPanelAsync(new OwnerScope(Context.User.Id, scopeChannel), ManageTab.General,
            Loc("server-unfollowed-all", new { count }));
    }

    /// <summary>
    ///     If the confirmation word was typed in the danger modal, otherwise tells the user nothing was removed
    /// </summary>
    private async Task<bool> CheckConfirmedAsync(string keyPrefix)
    {
        var word = Loc($"{keyPrefix}-word");
        var input = ((SocketModal)Context.Interaction).GetText(ServerSettingsPanelBuilder.ConfirmInputId);

        if (ServerSettingsPanelBuilder.IsConfirmed(input, word, CommandCultureInfo))
            return true;

        await SendStatusAsync(Errors.DangerNotConfirmed(word));
        return false;
    }

    /// <summary>
    ///     Applies a change to the guild and shows the tab with the saved state
    /// </summary>
    /// <param name="update">The change, null to only show the tab</param>
    /// <param name="afterSave">Runs after the change is saved, before the panel is built</param>
    private async Task UpdateAsync(OwnerScope owner, ManageTab tab, Action<Guild>? update = null,
        Func<Task>? afterSave = null)
    {
        await DeferAsync();

        if (update is not null && await guildService.UpdateGuildAsync(Context.Guild.Id, update) is null)
        {
            await SendStatusAsync(Errors.Internal);
            return;
        }

        if (afterSave is not null)
            await afterSave();

        await ShowPanelAsync(owner, tab);
    }

    private async Task ShowPanelAsync(OwnerScope owner, ManageTab tab, string? notice = null)
    {
        var scope = await ManageScope.ResolveAsync(Context.Guild, owner.Channel, ChannelSettingsService);
        var components = await ManageInteractionModule.BuildPanelAsync(subscriptionService, guildService,
            followService, Context.Guild.Id, owner.OwnerId, tab, 0, true, LocalizationService, CommandCultureInfo,
            notice, scope, ChannelSettingsService);

        await ModifyOriginalResponseAsync(msg => msg.Components = components);
    }

    private async Task UpdateDefaultFiltersAsync(OwnerScope owner, Action<Guild>? update)
    {
        await DeferAsync();

        if (update is not null && await guildService.UpdateGuildAsync(Context.Guild.Id, update) is null)
        {
            await SendStatusAsync(Errors.Internal);
            return;
        }

        await ShowDefaultFiltersAsync(owner);
    }

    private async Task ShowDefaultFiltersAsync(OwnerScope owner, string? notice = null)
    {
        var guild = await guildService.GetGuildAsync(Context.Guild.Id);
        if (guild is null)
        {
            await SendStatusAsync(Errors.Internal);
            return;
        }

        var loaders = await GetServerLoaderOptionsAsync(Context.Guild.Id);
        var overrideCount = await guildService.CountFilterOverridesAsync(Context.Guild.Id);
        var backButton = ManageInteractionModule.BackButton(owner.OwnerId, ManageTab.Notifications,
            new ListPosition(0, owner.Channel), LocalizationService, CommandCultureInfo);
        var panel = ServerSettingsPanelBuilder.BuildDefaultFilters(guild.GuildSettings, loaders, overrideCount, owner,
            backButton, LocalizationService, CommandCultureInfo, notice);

        await ModifyOriginalResponseAsync(msg => msg.Components = panel);
    }

    private static string ModalId(string baseId, ulong? scopeChannel)
    {
        return scopeChannel is { } ch ? $"{baseId}:{ch}" : baseId;
    }

    /// <summary>
    ///     Collects loader options for the guild's default loader menu in priority order:
    ///     loaders used by the guild's subscriptions and follows first, then all Modrinth loaders.
    /// </summary>
    private async Task<IReadOnlyList<string>> GetServerLoaderOptionsAsync(ulong guildId)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddRange(IEnumerable<string>? names)
        {
            if (names is null)
                return;

            foreach (var name in names)
                if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                    result.Add(name);
        }

        var entries = await subscriptionService.GetSubscriptionsAsync(guildId);
        if (entries.Count > 0)
        {
            foreach (var batch in entries.Select(e => e.ProjectId).Distinct().Chunk(ProjectBatchSize))
            {
                var projects = await modrinthService.GetMultipleProjects(batch);
                if (projects is not null)
                    AddRange(projects.SelectMany(p => p.Loaders ?? []));
            }
        }

        var follows = await followService.GetFollowsAsync(guildId);
        foreach (var follow in follows)
            AddRange(await followService.GetTargetLoadersAsync(follow.TargetType, follow.TargetId));

        AddRange(SettingsPanelBuilder.MainLoaders);

        var allLoaders = await modrinthService.GetLoadersAsync();
        if (allLoaders is not null)
            AddRange(allLoaders.Select(l => l.Name));

        return result;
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

/// <summary>
///     Buttons and menus of messages of the old <c>/settings</c> command, they point to <c>/manage</c> now
/// </summary>
// ReSharper disable once ClassNeverInstantiated.Global
public class LegacySettingsInteractionModule(
    ILocalizationService localizationService,
    IGuildCultureProvider cultureProvider)
    : AsterionInteractionModuleBase(localizationService, cultureProvider)
{
    [ComponentInteraction("settings-main:*")]
    public Task MainScreen(string _) => RespondOutdatedAsync();

    [ComponentInteraction("settings-module-more:*")]
    public Task More(string _) => RespondOutdatedAsync();

    [ComponentInteraction("settings-module-notification-style:*")]
    public Task NotificationStyle(string _) => RespondOutdatedAsync();

    [ComponentInteraction("change-message-style:*")]
    public Task MessageStyle(string _, string[] __) => RespondOutdatedAsync();

    [ComponentInteraction("change-changelog-style:*")]
    public Task ChangelogStyle(string _, string[] __) => RespondOutdatedAsync();

    [ComponentInteraction("settings-message-scan:*;*")]
    public Task MessageScan(string _, string __) => RespondOutdatedAsync();

    [ComponentInteraction("settings-show-subscribe-button:*;*")]
    public Task ShowSubscribeButton(string _, string __) => RespondOutdatedAsync();

    private Task RespondOutdatedAsync()
    {
        return SendStatusAsync(Errors.MenuOutdated);
    }
}
