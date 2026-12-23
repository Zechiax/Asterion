using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace Asterion.Database.Models;

/// <summary>
///     A guild following a target (a Modrinth user, later also an organization).
///     Updates are sent for every project of the target, including projects published later.
/// </summary>
[Table("ModrinthFollows")]
public class ModrinthFollow : IReleaseFilterable
{
    [Key] public int Id { get; set; }

    [Required] public ulong GuildId { get; set; }
    public virtual Guild Guild { get; set; } = null!;

    [Required] public FollowTargetType TargetType { get; set; }

    /// <summary>Modrinth ID of the target (never the username, it can change).</summary>
    [Required] public string TargetId { get; set; } = null!;

    /// <summary>Display name of the target, refreshed on each sync.</summary>
    [Required] public string TargetName { get; set; } = null!;

    [Required] public FollowEvents Events { get; set; } = FollowEvents.All;

    public ulong? CustomUpdateChannel { get; set; }

    /// <summary>Channel for new project messages, falls back to <see cref="CustomUpdateChannel" />.</summary>
    public ulong? NewProjectChannel { get; set; }

    /// <summary>Ping role for update messages.</summary>
    public ulong? CustomPingRole { get; set; }

    /// <summary>Ping role for new project messages, falls back to <see cref="CustomPingRole" />.</summary>
    public ulong? NewProjectPingRole { get; set; }

    /// <summary>Channel for milestone messages, falls back to the server's milestone channel</summary>
    public ulong? MilestoneChannel { get; set; }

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

    [Required] public DateTime Created { get; set; }
    public DateTime? LastSyncedAt { get; set; }
    public string? LastSyncError { get; set; }

    public virtual ICollection<FollowProject> Projects { get; set; } = new List<FollowProject>();
}

public enum FollowTargetType
{
    User = 0,
    Organization = 1
}

[Flags]
public enum FollowEvents
{
    None = 0,
    ProjectUpdate = 1,
    NewProject = 2,
    DownloadMilestone = 4,
    All = ProjectUpdate | NewProject | DownloadMilestone
}
