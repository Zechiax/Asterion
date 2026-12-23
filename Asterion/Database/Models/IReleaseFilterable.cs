namespace Asterion.Database.Models;

/// <summary>
///     Anything that carries release-type, loader and game version filters for version update notifications.
/// </summary>
public interface IReleaseFilterable
{
    ReleaseType? ReleaseFilter { get; }
    string[]? LoaderFilter { get; }

    /// <summary>
    ///     Game version filter: null = inherit, empty array = explicitly allow all game versions,
    ///     non-empty = only versions for these game versions
    /// </summary>
    string[]? GameVersionFilter { get; }
}
