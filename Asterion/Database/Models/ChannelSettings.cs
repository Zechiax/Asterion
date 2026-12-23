using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace Asterion.Database.Models;

/// <summary>
///     Default filters of one channel (a text channel, a forum or a forum post / thread). They sit between the
///     server's defaults and a subscription's or follow's own overrides: subscription → channel → parent channel
///     (for threads and forum posts) → server.
/// </summary>
[Table("ChannelSettings")]
public class ChannelSettings : IReleaseFilterable
{
    [Key] public int Id { get; set; }

    [Required] public ulong GuildId { get; set; }

    /// <summary>The channel, thread or forum post these settings are for</summary>
    [Required] public ulong ChannelId { get; set; }

    /// <summary>
    ///     For threads and forum posts: the text or forum channel they belong to, so the parent's defaults apply
    ///     to them as well. Null for normal channels or while unknown.
    /// </summary>
    public ulong? ParentChannelId { get; set; }

    /// <summary>Release type filter, null = inherit the parent channel's or the server's default</summary>
    public ReleaseType? ReleaseFilter { get; set; }

    /// <summary>
    ///     Loader filter: null = inherit, empty array = explicitly allow all loaders, non-empty = only those loaders.
    /// </summary>
    [NotMapped]
    public string[]? LoaderFilter
    {
        get => SerializedLoaderFilter == null
            ? null
            : JsonSerializer.Deserialize<string[]>(SerializedLoaderFilter);
        set => SerializedLoaderFilter = value == null
            ? null
            : JsonSerializer.Serialize(value);
    }

    public string? SerializedLoaderFilter { get; private set; }

    /// <summary>
    ///     Game version filter: null = inherit, empty array = explicitly allow all game versions,
    ///     non-empty = only those versions (patterns like <c>1.21.x</c> are allowed).
    /// </summary>
    [NotMapped]
    public string[]? GameVersionFilter
    {
        get => SerializedGameVersionFilter == null
            ? null
            : JsonSerializer.Deserialize<string[]>(SerializedGameVersionFilter);
        set => SerializedGameVersionFilter = value == null
            ? null
            : JsonSerializer.Serialize(value);
    }

    public string? SerializedGameVersionFilter { get; private set; }

    /// <summary>If any filter is set, rows with only a parent pointer have none</summary>
    [NotMapped]
    public bool HasFilters => ReleaseFilter != null || SerializedLoaderFilter != null ||
                              SerializedGameVersionFilter != null;
}
