using System.Globalization;
using Asterion.Database.Models;
using Asterion.Interfaces;
using Discord;

namespace Asterion.ComponentBuilders;

/// <summary>
///     The channel tab of the manage panel (<c>/manage channel:</c>): default filters of one channel.
///     Custom IDs are <c>{id}:{ownerId}:{channelId}</c>, only the owner can use them.
/// </summary>
public static class ChannelSettingsPanelBuilder
{
    public static readonly Color Accent = Color.Teal;

    public const string ReleaseMenuId = "chan_rel";
    public const string LoaderMenuId = "chan_ldr";
    public const string GameVersionButtonId = "chan_gv";
    public const string GameVersionModalId = "chan_gv_modal";
    public const string ResetButtonId = "chan_reset";

    /// <param name="settings">The channel's row, null if it has none</param>
    /// <param name="parentDefaults">Defaults of the parent channel for threads and forum posts, null if none</param>
    /// <param name="parentChannelId">Parent channel of a thread or forum post, null for other channels</param>
    /// <param name="subscriptionCount">Subscriptions and follows that send to the channel (and its threads)</param>
    /// <param name="extraButtons">Buttons after the reset button, e.g. back to all channels</param>
    public static ContainerBuilder Build(ulong channelId, ChannelSettings? settings, IReleaseFilterable? parentDefaults,
        ulong? parentChannelId, GuildSettings guildSettings, int subscriptionCount, ulong ownerId,
        ILocalizationService loc, CultureInfo? culture, string? notice = null,
        IEnumerable<ButtonBuilder>? extraButtons = null)
    {
        string Id(string prefix) => $"{prefix}:{ownerId}:{channelId}";

        var description = loc.Get("channel-settings-description", culture, new { count = subscriptionCount });
        if (parentChannelId is { } parentId)
            description += "\n-# " + loc.Get("channel-settings-parent-hint", culture,
                new { channel = MentionUtils.MentionChannel(parentId) });
        if (!string.IsNullOrEmpty(notice))
            description += "\n" + notice;

        var fields = new List<SettingsField>
        {
            // The placeholders show what applies without a channel default: the parent's, then the server's
            SettingsPanelBuilder.ReleaseFilterField(Id(ReleaseMenuId), settings?.ReleaseFilter, guildSettings, loc,
                culture, parentDefaults)
        };

        if (SettingsPanelBuilder.LoaderFilterField(Id(LoaderMenuId), SettingsPanelBuilder.MainLoaders,
                settings?.LoaderFilter, guildSettings, loc, culture, parentDefaults) is { } loaderField)
            fields.Add(loaderField);

        var gameVersions = SettingsPanelBuilder.GameVersionSetting(Id(GameVersionButtonId),
            settings?.GameVersionFilter, SettingsPanelBuilder.InheritedGameVersions(guildSettings, parentDefaults),
            loc, culture);

        var buttons = new List<ButtonBuilder>
        {
            new(loc.Get("channel-settings-reset", culture), Id(ResetButtonId), ButtonStyle.Danger,
                isDisabled: settings is not { HasFilters: true })
        };
        buttons.AddRange(extraButtons ?? []);

        var title = loc.Get("channel-settings-title", culture,
            new { channel = MentionUtils.MentionChannel(channelId) });

        return SettingsPanelBuilder.BuildContainer(title, Accent, fields, buttons, description, [gameVersions]);
    }
}
