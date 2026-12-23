using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace Asterion.Database.Models;

[Table("ModrinthEntries")]
public class ModrinthEntry : IReleaseFilterable
{
    [Key] public ulong EntryId { get; set; }

    [Required] public ulong ArrayId { get; set; }

    public virtual Array Array { get; set; } = null!;

    public ulong? CustomUpdateChannel { get; set; }
    public ulong? CustomPingRole { get; set; }

    // If set, notifications for this entry are delivered via this webhook instead of the bot client.
    public string? WebhookUrl { get; set; }

    [Required] public string ProjectId { get; set; } = null!;

    public virtual ModrinthProject Project { get; set; } = null!;

    [Required] public ulong GuildId { get; set; }

    public virtual Guild Guild { get; set; } = null!;

    [Required] public DateTime Created { get; set; }
    
    /// <summary>Channel for milestone messages, falls back to the server's milestone channel</summary>
    public ulong? MilestoneChannel { get; set; }

    [Required] public bool NotifyMilestones { get; set; } = true;

    /// <summary>Release type filter override, null = inherit the server's default</summary>
    public ReleaseType? ReleaseFilter { get; set; }

    /// <summary>
    ///     Loader filter override: null = inherit the server's default, empty array = explicitly allow all loaders,
    ///     non-empty = only those loaders.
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
    ///     Game version filter override: null = inherit the channel's or server's default, empty array = explicitly
    ///     allow all game versions, non-empty = only those game versions (patterns like <c>1.21.x</c> are allowed).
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
}


[Flags]
public enum ReleaseType
{
    Alpha = 1,
    Beta = 2,
    Release = 4
}
