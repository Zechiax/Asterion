using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Asterion.Database.Models;

/// <summary>
///     A notification message the bot sent itself (not through a webhook). Kept so old update messages of a project
///     can be deleted again: by the "keep update messages" server setting and by <c>/clear-messages</c>.
/// </summary>
[Table("SentMessages")]
public class SentMessage
{
    [Key] public int Id { get; set; }

    [Required] public ulong GuildId { get; set; }

    [Required] public ulong ChannelId { get; set; }

    [Required] public ulong MessageId { get; set; }

    [Required] public string ProjectId { get; set; } = null!;

    [Required] public NotificationKind Kind { get; set; }

    [Required] public DateTime SentAt { get; set; }
}
