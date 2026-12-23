using Asterion.Attributes;
using Asterion.Common;
using Asterion.ComponentBuilders;
using Asterion.Interfaces;
using Asterion.Services.Modrinth;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using Modrinth;

namespace Asterion.Modules;

/// <summary>
///     The game version modals of the subscription, follow and channel settings. Kept apart from their panels'
///     modules: <see cref="DoUserCheck" /> only works for buttons and menus, so the owner in the modal's custom ID
///     (<c>{id}:{ownerId}:…</c>) is checked here.
/// </summary>
[RequireContext(ContextType.Guild)]
[RequireUserPermission(GuildPermission.Administrator, Group = "ManageSubs")]
[DoManageSubsRoleCheck(Group = "ManageSubs")]
// ReSharper disable once ClassNeverInstantiated.Global
public class FilterModalInteractionModule(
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
    [ModalInteraction(EntryInteractionModule.GameVersionModalId + ":*:*:*")]
    public async Task HandleEntryGameVersionsAsync(ulong ownerId, string projectId, string listPage, RawModal _)
    {
        var filter = await DeferAndReadFilterAsync(ownerId);
        if (filter is null)
            return;

        var list = ListPosition.Parse(listPage);
        var entry = await subscriptionService.UpdateSubscriptionAsync(Context.Guild.Id, projectId,
            e => e.GameVersionFilter = filter.Filter);
        if (entry is null)
        {
            await ShowListAsync(ownerId, ManageTab.Projects, list, Loc("entry-not-found"));
            return;
        }

        var panel = await EntryInteractionModule.BuildSettingsPanelAsync(entry, ownerId, list, guildService,
            modrinthClient, LocalizationService, CommandCultureInfo, channelSettingsService: channelSettingsService);
        await ModifyOriginalResponseAsync(msg => msg.Components = panel);
    }

    [ModalInteraction(FollowComponentBuilder.GameVersionModalId + ":*:*:*")]
    public async Task HandleFollowGameVersionsAsync(ulong ownerId, int followId, string listPage, RawModal _)
    {
        var filter = await DeferAndReadFilterAsync(ownerId);
        if (filter is null)
            return;

        var list = ListPosition.Parse(listPage);
        var follow = await followService.UpdateSettingsAsync(Context.Guild.Id, followId,
            f => f.GameVersionFilter = filter.Filter);
        if (follow is null)
        {
            await ShowListAsync(ownerId, ManageTab.Creators, list, Loc("follow-not-found"));
            return;
        }

        var panel = await FollowInteractionModule.BuildSettingsPanelAsync(followService, guildService, follow,
            ownerId, list, LocalizationService, CommandCultureInfo, channelSettingsService: channelSettingsService);
        await ModifyOriginalResponseAsync(msg => msg.Components = panel);
    }

    [ModalInteraction(ChannelSettingsPanelBuilder.GameVersionModalId + ":*:*")]
    public async Task HandleChannelGameVersionsAsync(ulong ownerId, ulong channelId, RawModal _)
    {
        var filter = await DeferAndReadFilterAsync(ownerId);
        if (filter is null)
            return;

        await channelSettingsService.UpdateAsync(Context.Guild.Id, channelId, c => c.GameVersionFilter = filter.Filter);
        await ShowListAsync(ownerId, ManageTab.Channel, new ListPosition(0, channelId));
    }

    /// <summary>
    ///     Checks the owner, defers the modal interaction before calling Modrinth, and parses the typed game versions.
    ///     Tells the user what is wrong and returns null if the modal can't be saved.
    /// </summary>
    private async Task<SettingsPanelBuilder.GameVersionInput?> DeferAndReadFilterAsync(ulong ownerId)
    {
        if (Context.User.Id != ownerId)
        {
            await SendStatusAsync(Errors.NotPanelOwner);
            return null;
        }

        await DeferAsync();

        var input = await ParseGameVersionsAsync(modrinthService,
            ((SocketModal)Context.Interaction).GetText(SettingsPanelBuilder.GameVersionInputId));
        if (input.Invalid.Count > 0)
        {
            await SendStatusAsync(Errors.GameVersionsInvalid(input.Invalid, SettingsPanelBuilder.MaxGameVersions));
            return null;
        }

        if (input.TooMany)
        {
            await SendStatusAsync(Errors.GameVersionsTooMany(SettingsPanelBuilder.MaxGameVersions));
            return null;
        }

        return input;
    }

    /// <summary>Parses the typed game versions, checked against the game versions Modrinth knows when available</summary>
    public static async Task<SettingsPanelBuilder.GameVersionInput> ParseGameVersionsAsync(
        ModrinthService modrinthService, string? text)
    {
        string[]? known = null;
        try
        {
            known = (await modrinthService.GetGameVersions())?.Select(v => v.Version).ToArray();
        }
        catch (Exception)
        {
            // Modrinth unavailable, only the format is checked then
        }

        return SettingsPanelBuilder.ParseGameVersionInput(text, known);
    }

    private async Task ShowListAsync(ulong ownerId, ManageTab tab, ListPosition list, string? notice = null)
    {
        var scope = await ManageScope.ResolveAsync(Context.Guild, list.Channel, channelSettingsService);
        var components = await ManageInteractionModule.BuildPanelAsync(subscriptionService, guildService,
            followService, Context.Guild.Id, ownerId, tab, list.Page, CanManageServerHere, LocalizationService,
            CommandCultureInfo, notice, scope, channelSettingsService);

        await ModifyOriginalResponseAsync(msg => msg.Components = components);
    }

    private string Loc(string key)
    {
        return LocalizationService.Get(key, CommandCultureInfo);
    }
}
