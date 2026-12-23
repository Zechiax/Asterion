using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using Asterion.Common;
using Asterion.Database;
using Asterion.Database.Models;
using Discord;
using Discord.Net;
using Discord.WebSocket;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Asterion.Services.Messages;

/// <summary>What <see cref="BotMessageCleaner.ClearAsync" /> did</summary>
/// <param name="Deleted">Messages deleted</param>
/// <param name="Failed">Messages that matched but could not be deleted</param>
public sealed record ClearResult(int Deleted, int Failed);

/// <summary>
///     Deletes messages the bot sent: older update messages of a project when a new one is sent (the
///     "keep update messages" server setting) and the messages <c>/clear-messages</c> asks for.
///     The bot can always delete its own messages; with Manage Messages, messages younger than 14 days are deleted
///     in bulk, which is a lot faster. Messages older than 14 days are deleted one by one.
/// </summary>
public partial class BotMessageCleaner(
    IServiceProvider services,
    DiscordSocketClient client,
    ILogger<BotMessageCleaner> logger)
{
    /// <summary>Discord only bulk deletes messages younger than 14 days, a margin is kept</summary>
    private static readonly TimeSpan BulkDeleteMaxAge = TimeSpan.FromDays(13.5);

    private const int BulkDeleteBatchSize = 100;
    public const int MaxScanLimit = 1000;

    // Serializes concurrent background cleanups targeting the same channel
    private readonly ConcurrentDictionary<ulong, SemaphoreSlim> _channelLocks = new();

    /// <summary>
    ///     Keeps the newest <paramref name="keep" /> update messages of the project in the channel and deletes the
    ///     older ones the bot remembers sending.
    /// </summary>
    /// <returns>Number of deleted messages</returns>
    public async Task<int> DeleteOldUpdatesAsync(ulong guildId, ulong channelId, string projectId, int keep,
        CancellationToken ct = default)
    {
        var channelLock = _channelLocks.GetOrAdd(channelId, _ => new SemaphoreSlim(1, 1));
        await channelLock.WaitAsync(ct);
        try
        {
            using var scope = services.CreateScope();
            await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

            // Discord snowflakes are monotonically increasing with time, so ordering by MessageId in SQL
            // avoids loading the entire history into memory.
            var old = await db.SentMessages
                .Where(m => m.ChannelId == channelId && m.ProjectId == projectId &&
                            m.Kind == NotificationKind.Update)
                .OrderByDescending(m => m.MessageId)
                .Skip(Math.Max(keep, 1))
                .ToListAsync(ct);

            if (old.Count == 0)
                return 0;

            var channel = await ChannelAccess.GetSendableChannelAsync(client, guildId, channelId);
            if (channel is null)
            {
                logger.LogDebug("Channel {ChannelId} of guild {GuildId} not found, old update messages kept", channelId,
                    guildId);
                return 0;
            }

            var (deleted, _, removableIds) = await DeleteAsync(channel,
                old.Select(m => (m.MessageId, m.SentAt)).ToList(), ct);

            // Only remove rows that were deleted or permanently gone/inaccessible (404/403);
            // transient errors keep the row so a future update can retry cleanup.
            if (removableIds.Count > 0)
            {
                db.SentMessages.RemoveRange(old.Where(m => removableIds.Contains(m.MessageId)));
                await db.SaveChangesAsync(ct);
            }

            return deleted;
        }
        finally
        {
            channelLock.Release();
        }
    }

    /// <summary>
    ///     Deletes the bot's messages among the last <paramref name="scanLimit" /> messages of the channel, and every
    ///     remembered message of the project there when a project is given.
    /// </summary>
    /// <param name="projectId">Only messages about this project, null for all of the bot's messages</param>
    /// <param name="projectSlug">Slug of the project, to recognise messages sent before they were remembered</param>
    public async Task<ClearResult> ClearAsync(ulong guildId, IMessageChannel channel, string? projectId,
        string? projectSlug, int scanLimit, CancellationToken ct = default)
    {
        var channelLock = _channelLocks.GetOrAdd(channel.Id, _ => new SemaphoreSlim(1, 1));
        await channelLock.WaitAsync(ct);
        try
        {
            using var scope = services.CreateScope();
            await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

            var tracked = await db.SentMessages
                .Where(m => m.GuildId == guildId && m.ChannelId == channel.Id &&
                            (projectId == null || m.ProjectId == projectId))
                .ToListAsync(ct);
            var trackedIds = tracked.Select(m => m.MessageId).ToHashSet();

            var targets = new Dictionary<ulong, DateTimeOffset>();

            // Remembered messages of the project, also the ones further back than the scan goes
            if (projectId is not null)
                foreach (var message in tracked)
                    targets[message.MessageId] =
                        new DateTimeOffset(DateTime.SpecifyKind(message.SentAt, DateTimeKind.Utc));

            var botId = client.CurrentUser?.Id;
            var recent = await channel.GetMessagesAsync(Math.Clamp(scanLimit, 1, MaxScanLimit)).FlattenAsync();
            foreach (var message in recent)
            {
                if (message.Author.Id != botId)
                    continue;

                if (projectId is null || trackedIds.Contains(message.Id) ||
                    IsAboutProject(message, projectId, projectSlug))
                    targets[message.Id] = message.Timestamp;
            }

            if (targets.Count == 0)
                return new ClearResult(0, 0);

            var (deleted, failed, removableIds) = await DeleteAsync(channel,
                targets.Select(t => (t.Key, t.Value.UtcDateTime)).ToList(), ct);

            if (removableIds.Count > 0)
            {
                db.SentMessages.RemoveRange(tracked.Where(m => removableIds.Contains(m.MessageId)));
                await db.SaveChangesAsync(ct);
            }

            return new ClearResult(deleted, failed);
        }
        finally
        {
            channelLock.Release();
        }
    }

    /// <summary>
    ///     If the message is about the project: one of its links (embed or button) points to the project's page or
    ///     to one of its versions
    /// </summary>
    public static bool IsAboutProject(IMessage message, string projectId, string? projectSlug)
    {
        var urls = message.Embeds.Select(e => e.Url)
            .Concat(message.Embeds.Select(e => e.Author?.Url))
            .Concat(ExtractButtonUrls(message.Components));

        return urls.Any(url => IsProjectUrl(url, projectId, projectSlug));
    }

    private static IEnumerable<string?> ExtractButtonUrls(IEnumerable<IMessageComponent> components)
    {
        foreach (var component in components)
        {
            switch (component)
            {
                case ButtonComponent button:
                    yield return button.Url;
                    break;
                case ActionRowComponent row:
                    foreach (var url in ExtractButtonUrls(row.Components))
                        yield return url;
                    break;
                case ContainerComponent container:
                    foreach (var url in ExtractButtonUrls(container.Components))
                        yield return url;
                    break;
                case SectionComponent section:
                    if (section.Accessory is ButtonComponent accessoryButton)
                        yield return accessoryButton.Url;
                    break;
            }
        }
    }

    /// <summary>
    ///     If the URL is a Modrinth page of the project: <c>modrinth.com/{type}/{slug or id}</c>, also with a path
    ///     after it (e.g. <c>/version/…</c>). User and organization pages are never project pages.
    /// </summary>
    public static bool IsProjectUrl(string? url, string projectId, string? projectSlug)
    {
        if (string.IsNullOrEmpty(url))
            return false;

        var match = ModrinthProjectUrl().Match(url);
        if (!match.Success)
            return false;

        var key = match.Groups["key"].Value;
        return string.Equals(key, projectId, StringComparison.OrdinalIgnoreCase) ||
               (!string.IsNullOrEmpty(projectSlug) &&
                string.Equals(key, projectSlug, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Whether an exception from Discord's delete endpoint indicates the message is permanently gone or
    ///     inaccessible (so its tracking row can be removed), as opposed to a transient failure.
    /// </summary>
    public static bool IsPermanentDeleteFailure(Exception ex)
    {
        return ex is HttpException http &&
               http.HttpCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden;
    }

    /// <summary>
    ///     Deletes the messages: young ones in bulk when the bot has Manage Messages, the rest one by one.
    /// </summary>
    private async Task<(int Deleted, int Failed, HashSet<ulong> RemovableIds)> DeleteAsync(IMessageChannel channel,
        IReadOnlyCollection<(ulong Id, DateTime SentAtUtc)> messages, CancellationToken ct)
    {
        var deleted = 0;
        var failed = 0;
        var removableIds = new HashSet<ulong>();
        var remaining = messages.Select(m => m.Id).ToList();

        if (channel is ITextChannel textChannel && CanBulkDelete(textChannel))
        {
            var cutoff = DateTime.UtcNow - BulkDeleteMaxAge;
            var young = messages.Where(m => m.SentAtUtc > cutoff).Select(m => m.Id).ToList();

            foreach (var batch in young.Chunk(BulkDeleteBatchSize))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (batch.Length == 1)
                        await textChannel.DeleteMessageAsync(batch[0]);
                    else
                        await textChannel.DeleteMessagesAsync(batch);

                    deleted += batch.Length;
                    foreach (var id in batch)
                        removableIds.Add(id);
                    remaining.RemoveAll(id => batch.Contains(id));
                }
                catch (Exception ex)
                {
                    // Deleted one by one below
                    logger.LogDebug(ex, "Bulk delete in channel {ChannelId} failed", channel.Id);
                }
            }
        }

        foreach (var id in remaining)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await channel.DeleteMessageAsync(id);
                deleted++;
                removableIds.Add(id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (IsPermanentDeleteFailure(ex))
                    removableIds.Add(id);

                logger.LogDebug(ex, "Could not delete message {MessageId} in channel {ChannelId}", id, channel.Id);
                failed++;
            }
        }

        return (deleted, failed, removableIds);
    }

    private static bool CanBulkDelete(ITextChannel channel)
    {
        return channel is SocketGuildChannel guildChannel &&
               guildChannel.Guild.CurrentUser.GetPermissions(guildChannel).ManageMessages;
    }

    [GeneratedRegex(@"^https?://(?:www\.)?modrinth\.com/(?!user/|organization/)[a-z]+/(?<key>[A-Za-z0-9_.\-]+)(?:[/?#]|$)",
        RegexOptions.IgnoreCase)]
    private static partial Regex ModrinthProjectUrl();
}
