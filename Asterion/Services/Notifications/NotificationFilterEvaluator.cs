using Asterion.Database.Models;
using Modrinth.Models.Enums.Project;
using Version = Modrinth.Models.Version;

namespace Asterion.Services.Notifications;

/// <summary>The filters that apply to one subscription or follow after inheritance is resolved</summary>
/// <param name="Loaders">Null or empty = all loaders</param>
/// <param name="GameVersions">Null or empty = all game versions</param>
public sealed record EffectiveFilters(ReleaseType Releases, string[]? Loaders, string[]? GameVersions);

public static class NotificationFilterEvaluator
{
    /// <param name="channelDefaults">
    ///     Default filters of the subscription's channel (already merged with the defaults of its parent channel for
    ///     threads and forum posts), null if the channel has none
    /// </param>
    public static bool ShouldNotify(IReleaseFilterable entry, Version version, GuildSettings guildSettings,
        IReleaseFilterable? channelDefaults = null)
    {
        var filters = Resolve(entry, guildSettings, channelDefaults);

        switch (version.ProjectVersionType)
        {
            case ProjectVersionType.Alpha when !filters.Releases.HasFlag(ReleaseType.Alpha):
            case ProjectVersionType.Beta when !filters.Releases.HasFlag(ReleaseType.Beta):
            case ProjectVersionType.Release when !filters.Releases.HasFlag(ReleaseType.Release):
                return false;
        }

        if (filters.Loaders is { Length: > 0 } loaders &&
            !(version.Loaders ?? []).Any(l => loaders.Contains(l, StringComparer.OrdinalIgnoreCase)))
            return false;

        if (filters.GameVersions is { Length: > 0 } gameVersions &&
            !GameVersionMatcher.MatchesAny(gameVersions, version.GameVersions ?? []))
            return false;

        return true;
    }

    /// <summary>
    ///     Resolves each filter on its own: the entry's override, then the channel's default, then the server's.
    ///     For loaders and game versions an empty array means "all" and stops the inheritance.
    /// </summary>
    public static EffectiveFilters Resolve(IReleaseFilterable entry, GuildSettings guildSettings,
        IReleaseFilterable? channelDefaults = null)
    {
        var releases = entry.ReleaseFilter ?? channelDefaults?.ReleaseFilter ?? guildSettings.DefaultReleaseFilter;
        var loaders = entry.LoaderFilter ?? channelDefaults?.LoaderFilter ?? guildSettings.DefaultLoaderFilter;
        var gameVersions = entry.GameVersionFilter ?? channelDefaults?.GameVersionFilter ??
                           guildSettings.DefaultGameVersionFilter;

        return new EffectiveFilters(releases, loaders, gameVersions);
    }
}

/// <summary>
///     Matches the game versions of a Modrinth version against a filter. A filter value is either an exact game
///     version (<c>1.21.1</c>, <c>26.3</c>, <c>25w14a</c>) or a pattern ending in <c>.x</c> or <c>.*</c>
///     (<c>1.21.x</c> matches <c>1.21</c>, <c>1.21.1</c>, <c>1.21.11</c>…). Case is ignored.
/// </summary>
public static class GameVersionMatcher
{
    public static bool MatchesAny(IEnumerable<string> filter, IEnumerable<string> versionGameVersions)
    {
        var gameVersions = versionGameVersions as ICollection<string> ?? versionGameVersions.ToList();
        return filter.Any(pattern => gameVersions.Any(gameVersion => Matches(pattern, gameVersion)));
    }

    public static bool Matches(string pattern, string gameVersion)
    {
        pattern = pattern.Trim();
        if (pattern.Length == 0)
            return false;

        if (IsPattern(pattern))
        {
            var prefix = pattern[..^2];
            return string.Equals(gameVersion, prefix, StringComparison.OrdinalIgnoreCase) ||
                   gameVersion.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(pattern, gameVersion, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>If the value is a pattern like <c>1.21.x</c> rather than one game version</summary>
    public static bool IsPattern(string value)
    {
        return value.Length > 2 &&
               (value.EndsWith(".x", StringComparison.OrdinalIgnoreCase) || value.EndsWith(".*", StringComparison.Ordinal));
    }
}
