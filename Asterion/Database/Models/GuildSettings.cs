using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace Asterion.Database.Models;

[Table("GuildSettings")]
public class GuildSettings
{
    public const ReleaseType AllReleaseTypes = ReleaseType.Alpha | ReleaseType.Beta | ReleaseType.Release;

    [Key] public ulong GuildSettingsId { get; set; }

    [ForeignKey("Guild")] public ulong GuildId { get; set; }

    public virtual Guild Guild { get; set; } = null!;

    /// <summary>
    ///     Whether the channel selection should be hidden after subscribe
    /// </summary>
    public bool? ShowChannelSelection { get; set; } = true;

    /// <summary>
    ///     If all settings should be removed after the bot left the guild
    /// </summary>
    public bool? RemoveOnLeave { get; set; } = true;

    /// <summary>
    ///     Show subscribe button in embeds
    /// </summary>
    public bool? ShowSubscribeButton { get; set; } = true;

    public bool? CheckMessagesForModrinthLink { get; set; } = false;
    public MessageStyle MessageStyle { get; set; } = MessageStyle.Full;

    public ChangelogStyle ChangelogStyle { get; set; } = ChangelogStyle.PlainText;

    public const int DefaultChangeLogMaxLength = 2000;

    public long ChangeLogMaxLength { get; set; } = DefaultChangeLogMaxLength;

    /// <summary>
    ///     Discord locale code chosen by a server admin (e.g. "cs", "de"). Null = follow Discord's own locale.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>
    ///     If messages are sent when a project reaches a download milestone
    /// </summary>
    public bool MilestonesEnabled { get; set; }

    public MilestoneLadder MilestoneLadder { get; set; } = MilestoneLadder.Standard;

    /// <summary>
    ///     Channel for all milestone messages, null = the channel of each subscription or follow
    /// </summary>
    public ulong? MilestoneChannel { get; set; }

    /// <summary>
    ///     Role pinged in milestone messages, null = nobody is pinged
    /// </summary>
    public ulong? MilestonePingRole { get; set; }

    /// <summary>
    ///     Default release types for subscriptions and follows that don't override it
    /// </summary>
    public ReleaseType DefaultReleaseFilter { get; set; } = AllReleaseTypes;

    /// <summary>
    ///     Default loaders for subscriptions and follows that don't override it, null = all loaders
    /// </summary>
    [NotMapped]
    public string[]? DefaultLoaderFilter
    {
        get => SerializedDefaultLoaderFilter == null
            ? null
            : JsonSerializer.Deserialize<string[]>(SerializedDefaultLoaderFilter);
        set => SerializedDefaultLoaderFilter = value is { Length: > 0 }
            ? JsonSerializer.Serialize(value)
            : null;
    }

    public string? SerializedDefaultLoaderFilter { get; private set; }

    /// <summary>
    ///     Default game versions for subscriptions and follows that don't override it, null = all game versions
    /// </summary>
    [NotMapped]
    public string[]? DefaultGameVersionFilter
    {
        get => SerializedDefaultGameVersionFilter == null
            ? null
            : JsonSerializer.Deserialize<string[]>(SerializedDefaultGameVersionFilter);
        set => SerializedDefaultGameVersionFilter = value is { Length: > 0 }
            ? JsonSerializer.Serialize(value)
            : null;
    }

    public string? SerializedDefaultGameVersionFilter { get; private set; }

    public const int MaxKeptUpdateMessages = 50;

    /// <summary>
    ///     How many update messages of a project the bot keeps in a channel, older ones are deleted when a new one is
    ///     sent. Null = keep all messages.
    /// </summary>
    public int? KeepUpdateMessages { get; set; }
}