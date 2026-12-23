using System.Globalization;
using Asterion.Attributes;
using Asterion.Common;
using Asterion.ComponentBuilders;
using Asterion.Database.Models;
using Asterion.Interfaces;
using Discord;
using Discord.Interactions;
using Modrinth;
using Modrinth.Models;

namespace Asterion.Modules
{
    /// <summary>
    ///     The subscription settings panel. The panel replaces the manage panel it was opened from,
    ///     the list page in the custom IDs lets it go back.
    /// </summary>
    [RequireUserPermission(GuildPermission.Administrator, Group = "ManageSubs")]
    [DoManageSubsRoleCheck(Group = "ManageSubs")]
    public class EntryInteractionModule(
        ILocalizationService localizationService,
        IGuildCultureProvider cultureProvider,
        IGuildService guildService,
        ISubscriptionService subscriptionService,
        IFollowService followService,
        IModrinthClient modrinthClient)
        : AsterionInteractionModuleBase(localizationService, cultureProvider)
    {
        // Panel IDs are "{id}:{ownerId}:{projectId}:{listPage}". Only the owner (who ran the command) can use
        // the panel, the list page lets the panel go back to the list
        public const string OpenButtonId = "entry-open";
        public const string ChannelMenuId = "entry_channel";
        public const string PingRoleMenuId = "entry_ping";
        public const string ReleaseMenuId = "release_filter";
        public const string LoaderMenuId = "loader_filter";
        public const string GameVersionButtonId = "entry-gv";
        public const string GameVersionModalId = "entry-gv-modal";
        public const string MilestoneChannelMenuId = "entry_mschannel";
        public const string MilestoneToggleButtonId = "entry-ms-toggle";
        public const string UnsubscribeButtonId = "entry-unsub";
        public const string UnsubscribeConfirmButtonId = "entry-unsub-confirm";
        public const string UnsubscribeCancelButtonId = "entry-unsub-cancel";

        /// <summary>
        ///     Settings panel of a subscription, send it with <see cref="MessageFlags.ComponentsV2" />
        /// </summary>
        /// <param name="listPage">List page (and channel scope) the panel was opened from</param>
        /// <param name="ownerId">The only user who can use the panel</param>
        /// <param name="notice">Short note under the title, e.g. "Subscribed to X"</param>
        /// <param name="channelSettingsService">For the defaults of the subscription's channel, optional</param>
        public static async Task<MessageComponent> BuildSettingsPanelAsync(ModrinthEntry entry, ulong ownerId,
            ListPosition listPage, IGuildService guildService, IModrinthClient modrinthClient,
            ILocalizationService loc, CultureInfo? culture, string? notice = null,
            IChannelSettingsService? channelSettingsService = null)
        {
            string Id(string prefix) => $"{prefix}:{ownerId}:{entry.ProjectId}:{listPage}";

            // Only needed for the loader options, the panel works without them
            Project? project = null;
            try
            {
                project = await modrinthClient.Project.GetAsync(entry.ProjectId);
            }
            catch (Exception)
            {
                // Modrinth API unavailable
            }

            var guild = await guildService.GetGuildAsync(entry.GuildId);
            if (guild is null)
                return SettingsPanelBuilder.BuildMessage(loc.Get("error-internal", culture),
                    SettingsPanelBuilder.SubscriptionAccent);

            var title = Format.Sanitize(project?.Title ?? entry.Project?.Title ?? entry.ProjectId);
            var guildSettings = guild.GuildSettings;
            var channelDefaults = await GetChannelDefaultsAsync(channelSettingsService, entry.GuildId,
                entry.CustomUpdateChannel);
            var serverMilestones = guildSettings.MilestonesEnabled;

            var fields = new List<SettingsField>
            {
                new(loc.Get("settings-channel", culture),
                    SettingsPanelBuilder.ChannelPicker(Id(ChannelMenuId), entry.CustomUpdateChannel,
                        loc.Get("settings-channel-placeholder", culture))),
                new(loc.Get("settings-ping-role", culture),
                    SettingsPanelBuilder.RolePicker(Id(PingRoleMenuId), entry.CustomPingRole,
                        loc.Get("settings-ping-role-placeholder", culture)))
            };

            // The channel does nothing while the server or this subscription has milestones off
            if (serverMilestones && entry.NotifyMilestones)
                fields.Add(new SettingsField(loc.Get("settings-milestone-channel", culture),
                    SettingsPanelBuilder.ChannelPicker(Id(MilestoneChannelMenuId), entry.MilestoneChannel,
                        loc.Get("settings-milestone-channel-placeholder", culture), optional: true)));

            fields.Add(SettingsPanelBuilder.ReleaseFilterField(Id(ReleaseMenuId), entry.ReleaseFilter, guildSettings,
                loc, culture, channelDefaults));
            if (SettingsPanelBuilder.LoaderFilterField(Id(LoaderMenuId), project?.Loaders ?? [], entry.LoaderFilter,
                    guildSettings, loc, culture, channelDefaults) is { } loaderField)
                fields.Add(loaderField);

            var gameVersionSetting = SettingsPanelBuilder.GameVersionSetting(Id(GameVersionButtonId),
                entry.GameVersionFilter, SettingsPanelBuilder.InheritedGameVersions(guildSettings, channelDefaults),
                loc, culture);

            var buttons = new[]
            {
                ManageInteractionModule.BackButton(ownerId, ManageTab.Projects, listPage, loc, culture),
                MilestoneButton(entry.NotifyMilestones, serverMilestones, Id(MilestoneToggleButtonId), loc, culture),
                new ButtonBuilder(loc.Get("button-unsubscribe", culture), Id(UnsubscribeButtonId), ButtonStyle.Danger)
            };

            return SettingsPanelBuilder.Build(
                loc.Get("settings-subscription-title", culture, new { title, id = entry.ProjectId }),
                SettingsPanelBuilder.SubscriptionAccent, fields, buttons, notice, [gameVersionSetting]);
        }

        /// <summary>The default filters of the channel, null without a channel, service or defaults</summary>
        public static async Task<IReleaseFilterable?> GetChannelDefaultsAsync(
            IChannelSettingsService? channelSettingsService, ulong guildId, ulong? channelId)
        {
            if (channelSettingsService is null || channelId is null)
                return null;

            try
            {
                return await channelSettingsService.GetEffectiveDefaultsAsync(guildId, channelId.Value);
            }
            catch (Exception)
            {
                // The panel works without them, the placeholders show the server's defaults then
                return null;
            }
        }

        /// <summary>
        ///     Toggle of the subscription's milestones, disabled while the server has them off
        /// </summary>
        private static ButtonBuilder MilestoneButton(bool enabled, bool serverEnabled, string customId,
            ILocalizationService loc, CultureInfo? culture)
        {
            if (!serverEnabled)
                return new ButtonBuilder(loc.Get("button-milestones-server-off", culture), customId,
                    ButtonStyle.Secondary, isDisabled: true);

            return new ButtonBuilder(loc.Get(enabled ? "button-milestones-on" : "button-milestones-off", culture),
                customId, enabled ? ButtonStyle.Success : ButtonStyle.Secondary);
        }

        [DoUserCheck]
        [ComponentInteraction(OpenButtonId + ":*:*:*")]
        public Task HandleOpenAsync(ulong ownerId, string projectId, string listPage)
        {
            return UpdateAsync(ownerId, projectId, listPage);
        }

        [DoUserCheck]
        [ComponentInteraction(UnsubscribeButtonId + ":*:*:*")]
        public async Task HandleUnsubscribeAsync(ulong ownerId, string projectId, string listPage)
        {
            await DeferAsync();

            var entry = await subscriptionService.GetSubscriptionAsync(Context.Guild.Id, projectId);
            if (entry == null)
            {
                await ShowResultAsync(ownerId, listPage, LocalizationService.Get("entry-not-found", CommandCultureInfo));
                return;
            }

            var question = LocalizationService.Get("entry-unsub-confirm-question", CommandCultureInfo,
                new { title = Format.Sanitize(entry.Project?.Title ?? projectId), id = projectId });

            await ModifyOriginalResponseAsync(msg => msg.Components = SettingsPanelBuilder.BuildMessage(question,
                SettingsPanelBuilder.SubscriptionAccent,
                new ButtonBuilder(LocalizationService.Get("button-confirm", CommandCultureInfo),
                    $"{UnsubscribeConfirmButtonId}:{ownerId}:{projectId}:{listPage}", ButtonStyle.Danger),
                new ButtonBuilder(LocalizationService.Get("button-cancel", CommandCultureInfo),
                    $"{UnsubscribeCancelButtonId}:{ownerId}:{projectId}:{listPage}", ButtonStyle.Secondary)));
        }

        [DoUserCheck]
        [ComponentInteraction(UnsubscribeConfirmButtonId + ":*:*:*")]
        public async Task HandleUnsubscribeConfirmAsync(ulong ownerId, string projectId, string listPage)
        {
            await DeferAsync();

            // Also removes the shared project state if nothing else uses it
            var removed = await subscriptionService.RemoveSubscriptionAsync(Context.Guild.Id, projectId);
            if (removed is null)
            {
                await ShowResultAsync(ownerId, listPage, LocalizationService.Get("entry-not-found", CommandCultureInfo));
                return;
            }

            await ShowResultAsync(ownerId, listPage, LocalizationService.Get("entry-unsubscribed", CommandCultureInfo,
                new { title = Format.Sanitize(removed.Project?.Title ?? projectId), id = projectId }));
        }

        [DoUserCheck]
        [ComponentInteraction(UnsubscribeCancelButtonId + ":*:*:*")]
        public Task HandleUnsubscribeCancelAsync(ulong ownerId, string projectId, string listPage)
        {
            return UpdateAsync(ownerId, projectId, listPage);
        }

        [DoUserCheck]
        [ComponentInteraction(ChannelMenuId + ":*:*:*")]
        public async Task HandleChannelSelectionAsync(ulong ownerId, string projectId, string listPage, string[] selectedValues)
        {
            // The picker requires a channel, redraw the saved state in case nothing was selected
            var channelId = SettingsPanelBuilder.ParseSelectedId(selectedValues);
            if (channelId is null)
            {
                await UpdateAsync(ownerId, projectId, listPage);
                return;
            }

            if (!await BotCanSendInAsync(channelId.Value))
            {
                // Show the panel again, so the picker goes back to the saved channel
                await UpdateAsync(ownerId, projectId, listPage);
                await SendStatusAsync(Warnings.BotCannotSend(MentionUtils.MentionChannel(channelId.Value)));
                return;
            }

            await UpdateAsync(ownerId, projectId, listPage, e => e.CustomUpdateChannel = channelId);
        }

        [DoUserCheck]
        [ComponentInteraction(MilestoneChannelMenuId + ":*:*:*")]
        public async Task HandleMilestoneChannelSelectionAsync(ulong ownerId, string projectId, string listPage,
            string[] selectedValues)
        {
            // Deselecting sends milestones to the server's milestone channel again
            var channelId = SettingsPanelBuilder.ParseSelectedId(selectedValues);

            if (channelId is not null && !await BotCanSendInAsync(channelId.Value))
            {
                // Show the panel again, so the picker goes back to the saved channel
                await UpdateAsync(ownerId, projectId, listPage);
                await SendStatusAsync(Warnings.BotCannotSend(MentionUtils.MentionChannel(channelId.Value)));
                return;
            }

            await UpdateAsync(ownerId, projectId, listPage, e => e.MilestoneChannel = channelId);
        }

        [DoUserCheck]
        [ComponentInteraction(MilestoneToggleButtonId + ":*:*:*")]
        public Task HandleMilestoneToggleAsync(ulong ownerId, string projectId, string listPage)
        {
            return UpdateAsync(ownerId, projectId, listPage, e => e.NotifyMilestones = !e.NotifyMilestones);
        }

        [DoUserCheck]
        [ComponentInteraction(PingRoleMenuId + ":*:*:*")]
        public Task HandlePingRoleSelectionAsync(ulong ownerId, string projectId, string listPage, string[] selectedValues)
        {
            var roleId = SettingsPanelBuilder.ParseSelectedId(selectedValues);
            return UpdateAsync(ownerId, projectId, listPage, e => e.CustomPingRole = roleId);
        }

        [DoUserCheck]
        [ComponentInteraction(ReleaseMenuId + ":*:*:*")]
        public Task HandleReleaseFilterSelectionAsync(ulong ownerId, string projectId, string listPage, string[] selectedValues)
        {
            var releaseFilter = SettingsPanelBuilder.ParseReleaseFilter(selectedValues);
            return UpdateAsync(ownerId, projectId, listPage, e => e.ReleaseFilter = releaseFilter);
        }

        [DoUserCheck]
        [ComponentInteraction(LoaderMenuId + ":*:*:*")]
        public Task HandleLoaderFilterSelectionAsync(ulong ownerId, string projectId, string listPage, string[] selectedValues)
        {
            var loaderFilter = SettingsPanelBuilder.ParseLoaderFilter(selectedValues);
            return UpdateAsync(ownerId, projectId, listPage, e => e.LoaderFilter = loaderFilter);
        }

        [DoUserCheck]
        [ComponentInteraction(GameVersionButtonId + ":*:*:*")]
        public async Task HandleGameVersionButtonAsync(ulong ownerId, string projectId, string listPage)
        {
            var entry = await subscriptionService.GetSubscriptionAsync(Context.Guild.Id, projectId);
            if (entry == null)
            {
                await DeferAsync();
                await ShowResultAsync(ownerId, listPage, LocalizationService.Get("entry-not-found", CommandCultureInfo));
                return;
            }

            await RespondWithModalAsync(SettingsPanelBuilder.BuildGameVersionModal(
                $"{GameVersionModalId}:{ownerId}:{projectId}:{listPage}", entry.GameVersionFilter, false,
                LocalizationService, CommandCultureInfo));
        }

        /// <summary>
        ///     Applies a change to the guild's entry of the project and shows the panel with the saved state
        /// </summary>
        /// <param name="update">The change, null to only show the panel</param>
        private async Task UpdateAsync(ulong ownerId, string projectId, string listPage,
            Action<ModrinthEntry>? update = null)
        {
            await DeferAsync();

            var entry = update is null
                ? await subscriptionService.GetSubscriptionAsync(Context.Guild.Id, projectId)
                : await subscriptionService.UpdateSubscriptionAsync(Context.Guild.Id, projectId, update);

            if (entry == null)
            {
                await ShowResultAsync(ownerId, listPage, LocalizationService.Get("entry-not-found", CommandCultureInfo));
                return;
            }

            var panel = await BuildSettingsPanelAsync(entry, ownerId, ListPosition.Parse(listPage), guildService,
                modrinthClient, LocalizationService, CommandCultureInfo,
                channelSettingsService: ChannelSettingsService);

            await ModifyOriginalResponseAsync(msg => msg.Components = panel);
        }

        /// <summary>
        ///     Goes back to the list with the text as a note
        /// </summary>
        private async Task ShowResultAsync(ulong ownerId, string listPage, string text)
        {
            var list = ListPosition.Parse(listPage);
            var scope = await ManageScope.ResolveAsync(Context.Guild, list.Channel, ChannelSettingsService);
            var components = await ManageInteractionModule.BuildPanelAsync(subscriptionService, guildService, followService,
                Context.Guild.Id, ownerId, ManageTab.Projects, list.Page, CanManageServerHere, LocalizationService,
                CommandCultureInfo, text, scope, ChannelSettingsService);

            await ModifyOriginalResponseAsync(msg => msg.Components = components);
        }
    }
}
