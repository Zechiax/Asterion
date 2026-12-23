using Asterion.Interfaces;
using Discord.WebSocket;

namespace Asterion.Common;

/// <summary>
///     The channel <c>/manage channel:</c> was limited to: the channel itself and its threads and forum posts
///     (the ones in the bot's cache and the ones it has sent messages to before)
/// </summary>
public sealed record ManageScope(ulong ChannelId, IReadOnlySet<ulong> ChannelIds)
{
    /// <summary>If messages sent to the channel belong to the scope</summary>
    public bool Contains(ulong? channelId)
    {
        return channelId is { } id && ChannelIds.Contains(id);
    }

    /// <summary>The scope of the channel, null without a channel</summary>
    public static async Task<ManageScope?> ResolveAsync(SocketGuild guild, ulong? channelId,
        IChannelSettingsService? channelSettingsService)
    {
        if (channelId is not { } scopeId)
            return null;

        var ids = new HashSet<ulong> { scopeId };
        foreach (var thread in guild.ThreadChannels)
            if (thread.ParentChannel?.Id == scopeId)
                ids.Add(thread.Id);

        if (channelSettingsService is not null)
        {
            try
            {
                foreach (var id in await channelSettingsService.GetKnownChildChannelsAsync(guild.Id, scopeId))
                    ids.Add(id);
            }
            catch (Exception)
            {
                // Archived threads are left out then, the cached ones are still in
            }
        }

        return new ManageScope(scopeId, ids);
    }
}
