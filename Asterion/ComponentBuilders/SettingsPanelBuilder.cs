using System.Globalization;
using System.Text.RegularExpressions;
using Asterion.Common;
using Asterion.Database.Models;
using Asterion.EmbedBuilders;
using Asterion.Interfaces;
using Asterion.Services.Notifications;
using Discord;
using Humanizer;

namespace Asterion.ComponentBuilders;

public sealed record SettingsField(string Label, SelectMenuBuilder Menu);

/// <summary>A setting changed with a button (e.g. one that opens a modal): label, current value and the button</summary>
public sealed record ButtonSetting(string Label, string Value, ButtonBuilder Button);

/// <summary>
///     Settings panel shared by subscriptions and follows, as a Components V2 message.
///     Each field gets a label, as a picker with a value hides its placeholder.
/// </summary>
public static partial class SettingsPanelBuilder
{
    public static readonly Color SubscriptionAccent = ModrinthEmbedBuilder.ModrinthColor;
    public static readonly Color FollowAccent = Color.Blue;

    /// <summary>
    ///     Sentinel option value in per-project/follow loader menus that explicitly allows all loaders,
    ///     ignoring the server's default loader filter.
    /// </summary>
    public const string AllLoadersOptionValue = "__all__";

    /// <summary>Text typed in the game version modal that allows all game versions, ignoring the defaults</summary>
    public const string AllGameVersionsInput = "all";

    public const string GameVersionInputId = "game_versions";
    public const int MaxGameVersions = 25;
    public const int MaxGameVersionInputLength = 400;

    // Discord limit of options in one select menu
    private const int MaxSelectOptions = 25;
    private const int MaxSummaryLoadersLength = 60;
    private const int MaxSummaryGameVersionsLength = 60;
    private const int MaxGameVersionLength = 32;

    /// <summary>
    ///     Most common Modrinth loaders, shown at the top of loader menus in this order before other loaders
    /// </summary>
    public static readonly string[] MainLoaders =
    [
        "fabric", "neoforge", "forge", "quilt",
        "paper", "purpur", "spigot", "velocity",
        "datapack", "iris", "optifine"
    ];

    /// <param name="buttons">Buttons under the fields, e.g. back and unfollow</param>
    /// <param name="notice">Short note under the title, e.g. the result of an action</param>
    /// <param name="buttonSettings">Settings changed with a button, shown after the fields</param>
    public static MessageComponent Build(string title, Color accent, IEnumerable<SettingsField> fields,
        IEnumerable<ButtonBuilder> buttons, string? notice = null, IEnumerable<ButtonSetting>? buttonSettings = null)
    {
        return new ComponentBuilderV2()
            .AddComponent(BuildContainer(title, accent, fields, buttons, notice, buttonSettings))
            .Build();
    }

    /// <summary>
    ///     The panel's container, for panels with more components around it (e.g. the manage tabs)
    /// </summary>
    public static ContainerBuilder BuildContainer(string title, Color accent, IEnumerable<SettingsField> fields,
        IEnumerable<ButtonBuilder> buttons, string? notice = null, IEnumerable<ButtonSetting>? buttonSettings = null)
    {
        var header = $"## {title}";
        if (!string.IsNullOrEmpty(notice))
            header += "\n" + notice;

        var container = new ContainerBuilder()
            .WithAccentColor(accent)
            .AddComponent(new TextDisplayBuilder(header));

        foreach (var field in fields)
            AddField(container, field);

        foreach (var setting in buttonSettings ?? [])
            AddButtonSetting(container, setting.Label, setting.Value, setting.Button);

        var buttonArray = buttons.ToArray();
        if (buttonArray.Length > 0)
            container.AddComponent(new ActionRowBuilder().AddComponents(buttonArray));

        return container;
    }

    /// <summary>
    ///     Adds the field's label and menu to the container
    /// </summary>
    public static ContainerBuilder AddField(ContainerBuilder container, SettingsField field)
    {
        return container
            .AddComponent(new TextDisplayBuilder($"**{field.Label}**"))
            .AddComponent(new ActionRowBuilder().AddComponent(field.Menu));
    }

    /// <summary>
    ///     Adds a setting that is changed with a button: its label and current value, with the button next to it
    /// </summary>
    public static ContainerBuilder AddButtonSetting(ContainerBuilder container, string label, string value,
        ButtonBuilder button)
    {
        return container.AddComponent(new SectionBuilder()
            .AddComponent(new TextDisplayBuilder($"**{label}**\n-# {value}"))
            .WithAccessory(button));
    }

    /// <summary>
    ///     A text in the panel's style, for the confirm, done and not found states of a panel
    /// </summary>
    public static MessageComponent BuildMessage(string text, Color accent, params ButtonBuilder[] buttons)
    {
        var container = new ContainerBuilder()
            .WithAccentColor(accent)
            .AddComponent(new TextDisplayBuilder(text));

        if (buttons.Length > 0)
            container.AddComponent(new ActionRowBuilder().AddComponents(buttons));

        return new ComponentBuilderV2().AddComponent(container).Build();
    }

    /// <param name="optional">If the channel can be deselected, e.g. to fall back to another channel</param>
    public static SelectMenuBuilder ChannelPicker(string customId, ulong? current, string placeholder,
        bool optional = false)
    {
        var menu = new SelectMenuBuilder()
            .WithType(ComponentType.ChannelSelect)
            .WithCustomId(customId)
            .WithPlaceholder(placeholder)
            .WithMinValues(optional ? 0 : 1)
            .WithMaxValues(1)
            .WithChannelTypes(ChannelAccess.SendableChannelTypes);

        if (current.HasValue)
            menu.AddDefaultValue(current.Value, SelectDefaultValueType.Channel);

        return menu;
    }

    /// <summary>
    ///     Role picker, deselecting the role removes it
    /// </summary>
    public static SelectMenuBuilder RolePicker(string customId, ulong? current, string placeholder)
    {
        var menu = new SelectMenuBuilder()
            .WithType(ComponentType.RoleSelect)
            .WithCustomId(customId)
            .WithPlaceholder(placeholder)
            .WithMinValues(0)
            .WithMaxValues(1);

        if (current.HasValue)
            menu.AddDefaultValue(current.Value, SelectDefaultValueType.Role);

        return menu;
    }

    /// <param name="optional">If the filter can be deselected to inherit the server default</param>
    public static SelectMenuBuilder ReleaseFilterMenu(string customId, ReleaseType? current, string placeholder,
        bool optional = false)
    {
        return new SelectMenuBuilder()
            .WithCustomId(customId)
            .WithPlaceholder(placeholder)
            .WithMinValues(optional ? 0 : 1)
            .WithMaxValues(3)
            .AddOption("Alpha", ((int)ReleaseType.Alpha).ToString(), isDefault: current?.HasFlag(ReleaseType.Alpha) == true)
            .AddOption("Beta", ((int)ReleaseType.Beta).ToString(), isDefault: current?.HasFlag(ReleaseType.Beta) == true)
            .AddOption("Release", ((int)ReleaseType.Release).ToString(), isDefault: current?.HasFlag(ReleaseType.Release) == true);
    }

    /// <param name="channelDefaults">Default filters of the channel, shown instead of the server's when it sets one</param>
    public static SettingsField ReleaseFilterField(string customId, ReleaseType? current, GuildSettings guildSettings,
        ILocalizationService loc, CultureInfo? culture, IReleaseFilterable? channelDefaults = null)
    {
        var placeholder = channelDefaults?.ReleaseFilter is { } channelReleases
            ? loc.Get("settings-release-placeholder-channel", culture,
                new { value = FormatReleaseFilter(channelReleases) })
            : loc.Get("settings-release-placeholder-default", culture,
                new { value = FormatReleaseFilter(guildSettings.DefaultReleaseFilter) });

        return new SettingsField(loc.Get("settings-release-filter", culture),
            ReleaseFilterMenu(customId, current, placeholder, optional: true));
    }

    /// <param name="channelDefaults">Default filters of the channel, shown instead of the server's when it sets one</param>
    public static SettingsField? LoaderFilterField(string customId, IEnumerable<string> loaders, string[]? current,
        GuildSettings guildSettings, ILocalizationService loc, CultureInfo? culture,
        IReleaseFilterable? channelDefaults = null)
    {
        var channelLoaders = channelDefaults?.LoaderFilter;
        var inherited = channelLoaders ?? guildSettings.DefaultLoaderFilter;
        var hasDefaults = inherited is { Length: > 0 };
        var placeholder = channelLoaders is not null
            ? loc.Get("settings-loader-placeholder-channel", culture,
                new { value = FormatLoaderFilter(channelLoaders, loc, culture) })
            : hasDefaults
                ? loc.Get("settings-loader-placeholder-default", culture,
                    new { value = FormatLoaderFilter(guildSettings.DefaultLoaderFilter, loc, culture) })
                : loc.Get("settings-loader-placeholder", culture);

        var menu = LoaderFilterMenu(customId, loaders, current, placeholder,
            hasDefaults ? loc.Get("settings-loader-all-override", culture) : null);

        return menu is null ? null : new SettingsField(loc.Get("settings-loader-filter", culture), menu);
    }

    /// <summary>
    ///     Loader filter menu, null if there are no loaders to offer
    /// </summary>
    /// <param name="allLoadersOptionLabel">
    ///     When set, prepends an option with value <see cref="AllLoadersOptionValue" /> that overrides the server's
    ///     default loader filter to allow all loaders (selected when <paramref name="current" /> is an empty array).
    /// </param>
    /// <param name="preserveLoaderOrder">
    ///     When true, keeps the caller's priority order of <paramref name="loaders" /> when trimming to Discord's
    ///     25-option cap, then sorts the kept options alphabetically for display.
    /// </param>
    public static SelectMenuBuilder? LoaderFilterMenu(string customId, IEnumerable<string> loaders,
        string[]? current, string placeholder, string? allLoadersOptionLabel = null, bool preserveLoaderOrder = false)
    {
        var hasAllOverride = !string.IsNullOrEmpty(allLoadersOptionLabel);
        var maxLoaderOptions = hasAllOverride ? MaxSelectOptions - 1 : MaxSelectOptions;

        // Loaders of the current filter are kept first, so they stay selectable even past the option limit
        // or when no project uses them anymore; saving the menu would drop them otherwise
        var selected = (current ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var remaining = loaders.Except(selected, StringComparer.OrdinalIgnoreCase)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        if (!preserveLoaderOrder)
            remaining = remaining.Order(StringComparer.OrdinalIgnoreCase);

        var options = selected
            .Concat(remaining)
            .Take(maxLoaderOptions)
            .OrderBy(LoaderSortRank)
            .ThenBy(l => l, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (options.Length == 0 && !hasAllOverride)
            return null;

        var totalOptions = options.Length + (hasAllOverride ? 1 : 0);
        var menu = new SelectMenuBuilder()
            .WithCustomId(customId)
            .WithPlaceholder(placeholder)
            .WithMinValues(0)
            .WithMaxValues(totalOptions);

        if (hasAllOverride)
            menu.AddOption(allLoadersOptionLabel!, AllLoadersOptionValue, isDefault: current is { Length: 0 });

        foreach (var loader in options)
            menu.AddOption(loader, loader, isDefault: selected.Contains(loader, StringComparer.OrdinalIgnoreCase));

        return menu;
    }

    /// <summary>
    ///     Parses the release types selected in a menu, null if nothing was selected (inherit server default)
    /// </summary>
    public static ReleaseType? ParseReleaseFilter(string[] selectedValues)
    {
        ReleaseType filter = 0;
        foreach (var value in selectedValues)
            if (int.TryParse(value, out var flag))
                filter |= (ReleaseType)flag;

        return filter == 0 ? null : filter;
    }

    /// <summary>
    ///     Parses the loaders selected in a per-project/follow menu:
    ///     null = inherit server default, empty array = explicitly allow all loaders, non-empty = specific loaders.
    /// </summary>
    public static string[]? ParseLoaderFilter(string[] selectedValues)
    {
        if (selectedValues.Length == 0)
            return null;

        if (selectedValues.Contains(AllLoadersOptionValue, StringComparer.Ordinal))
            return [];

        return selectedValues;
    }

    public static string FormatReleaseFilter(ReleaseType filter)
    {
        var parts = new List<string>(3);
        if (filter.HasFlag(ReleaseType.Release))
            parts.Add("Release");
        if (filter.HasFlag(ReleaseType.Beta))
            parts.Add("Beta");
        if (filter.HasFlag(ReleaseType.Alpha))
            parts.Add("Alpha");

        return string.Join(", ", parts);
    }

    public static string FormatLoaderFilter(string[]? loaders, ILocalizationService loc, CultureInfo? culture)
    {
        if (loaders is not { Length: > 0 })
            return loc.Get("settings-loader-placeholder", culture);

        return string.Join(", ", loaders).Truncate(MaxSummaryLoadersLength);
    }

    /// <summary>
    ///     The game version setting of a subscription, follow or channel: its value and a button that opens
    ///     <see cref="BuildGameVersionModal" />
    /// </summary>
    /// <param name="current">The override: null = inherit, empty = all game versions, otherwise those versions</param>
    /// <param name="inherited">
    ///     What applies when nothing is set here (the channel's or the server's default) and where it comes from
    /// </param>
    public static ButtonSetting GameVersionSetting(string buttonCustomId, string[]? current,
        (string[]? Versions, bool FromChannel) inherited, ILocalizationService loc, CultureInfo? culture)
    {
        var value = current switch
        {
            null => loc.Get(inherited.FromChannel ? "settings-game-version-channel" : "settings-game-version-default",
                culture, new { value = FormatGameVersionFilter(inherited.Versions, loc, culture) }),
            { Length: 0 } => loc.Get("settings-game-version-all-override", culture),
            _ => FormatGameVersionFilter(current, loc, culture)
        };

        return new ButtonSetting(loc.Get("settings-game-version-filter", culture), value,
            new ButtonBuilder(loc.Get("button-change", culture), buttonCustomId, ButtonStyle.Secondary));
    }

    /// <summary>The game versions that apply when a subscription or follow doesn't set any</summary>
    public static (string[]? Versions, bool FromChannel) InheritedGameVersions(GuildSettings guildSettings,
        IReleaseFilterable? channelDefaults = null)
    {
        return channelDefaults?.GameVersionFilter is { } channelVersions
            ? (channelVersions, true)
            : (guildSettings.DefaultGameVersionFilter, false);
    }

    /// <summary>
    ///     Modal for a game version filter, prefilled with the current one. Modals can't have buttons, so the text
    ///     decides: empty = inherit (or all game versions for the server default), "all" = all game versions.
    /// </summary>
    /// <param name="isServerDefault">The server's default has nothing to inherit, empty means all game versions</param>
    public static Modal BuildGameVersionModal(string customId, string[]? current, bool isServerDefault,
        ILocalizationService loc, CultureInfo? culture)
    {
        var value = current switch
        {
            null => string.Empty,
            { Length: 0 } => AllGameVersionsInput,
            _ => string.Join(", ", current)
        };

        var input = new TextInputBuilder()
            .WithCustomId(GameVersionInputId)
            .WithStyle(TextInputStyle.Short)
            .WithPlaceholder(loc.Get("settings-game-version-modal-placeholder", culture))
            .WithMaxLength(MaxGameVersionInputLength)
            .WithRequired(false);
        if (value.Length > 0)
            input.WithValue(value);

        return new ModalBuilder()
            .WithTitle(loc.Get("settings-game-version-modal-title", culture))
            .WithCustomId(customId)
            .AddLabel(loc.Get("settings-game-version-modal-input", culture), input,
                loc.Get(isServerDefault ? "settings-game-version-modal-hint-server" : "settings-game-version-modal-hint",
                    culture))
            .Build();
    }

    /// <summary>Result of parsing the game version modal</summary>
    /// <param name="Filter">null = inherit / all, empty = all game versions (override), otherwise the versions</param>
    /// <param name="Invalid">Values that are not game versions, the filter is not saved when there are any</param>
    /// <param name="TooMany">True when more than <see cref="MaxGameVersions" /> unique values were provided</param>
    public sealed record GameVersionInput(string[]? Filter, IReadOnlyList<string> Invalid, bool TooMany = false);

    /// <summary>
    ///     Parses the game versions typed in the modal: separated by commas, semicolons or spaces, duplicates removed.
    ///     "all" (or "*") alone allows all game versions. Patterns like <c>1.21.x</c> are kept as they are.
    /// </summary>
    /// <param name="knownVersions">Game versions Modrinth knows, to reject typos; null skips the check</param>
    public static GameVersionInput ParseGameVersionInput(string? input, IReadOnlyCollection<string>? knownVersions)
    {
        var values = (input ?? string.Empty)
            .Split([',', ';', ' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (values.Length == 0)
            return new GameVersionInput(null, []);

        if (values.Length == 1 && (string.Equals(values[0], AllGameVersionsInput, StringComparison.OrdinalIgnoreCase)
                                   || values[0] == "*"))
            return new GameVersionInput([], []);

        var invalid = values.Where(v => !IsValidGameVersion(v, knownVersions)).ToList();
        var tooMany = values.Length > MaxGameVersions;

        return new GameVersionInput(values.Take(MaxGameVersions).ToArray(), invalid, tooMany);
    }

    private static bool IsValidGameVersion(string value, IReadOnlyCollection<string>? knownVersions)
    {
        if (value.Length > MaxGameVersionLength || !GameVersionCharacters().IsMatch(value))
            return false;

        if (knownVersions is null || knownVersions.Count == 0)
            return true;

        // A pattern is valid if any known game version matches it
        return GameVersionMatcher.IsPattern(value)
            ? knownVersions.Any(known => GameVersionMatcher.Matches(value, known))
            : knownVersions.Contains(value, StringComparer.OrdinalIgnoreCase);
    }

    public static string FormatGameVersionFilter(string[]? versions, ILocalizationService loc, CultureInfo? culture)
    {
        if (versions is not { Length: > 0 })
            return loc.Get("settings-game-version-all", culture);

        return string.Join(", ", versions).Truncate(MaxSummaryGameVersionsLength);
    }

    [GeneratedRegex(@"^[A-Za-z0-9._\-+*]+$")]
    private static partial Regex GameVersionCharacters();

    private static int LoaderSortRank(string loader)
    {
        var index = System.Array.FindIndex(MainLoaders, m => string.Equals(m, loader, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index : MainLoaders.Length;
    }

    /// <summary>
    ///     Parses the ID selected in a channel or role picker, null if nothing was selected
    /// </summary>
    public static ulong? ParseSelectedId(string[] selectedValues)
    {
        return selectedValues.Length > 0 && ulong.TryParse(selectedValues[0], out var id) ? id : null;
    }
}
