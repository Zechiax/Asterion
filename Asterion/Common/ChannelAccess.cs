using Discord;
using Discord.WebSocket;

namespace Asterion.Common;

/// <summary>Where the bot can send messages: text and announcement channels, threads and forum posts</summary>
public static class ChannelAccess
{
    /// <summary>
    ///     Channel types the channel pickers offer: text and announcement channels, threads and forum posts
    ///     (forum posts are public threads)
    /// </summary>
    public static readonly ChannelType[] SendableChannelTypes =
    [
        ChannelType.Text, ChannelType.News, ChannelType.PublicThread, ChannelType.PrivateThread,
        ChannelType.NewsThread
    ];

    /// <summary>Channel types for choosing whose subscriptions to show and whose defaults to set</summary>
    public static readonly ChannelType[] ScopeChannelTypes =
    [
        ChannelType.Text, ChannelType.News, ChannelType.Forum, ChannelType.PublicThread,
        ChannelType.PrivateThread, ChannelType.NewsThread
    ];

    /// <summary>The text or forum channel a thread or forum post belongs to, null for other channels</summary>
    public static ulong? ParentOf(IChannel channel)
    {
        return channel switch
        {
            SocketThreadChannel socketThread => socketThread.ParentChannel?.Id,
            IThreadChannel thread => thread.CategoryId,
            _ => null
        };
    }

    /// <summary>
    ///     Returns the sendable message channel from the guild cache, falling back to a REST fetch for uncached
    ///     (archived) threads and forum posts belonging to the guild.
    /// </summary>
    public static async Task<IMessageChannel?> GetSendableChannelAsync(DiscordSocketClient client, ulong guildId,
        ulong channelId)
    {
        var guild = client.GetGuild(guildId);
        if (guild is null)
            return null;

        if (guild.GetTextChannel(channelId) is { } cached)
            return cached;

        try
        {
            return await client.Rest.GetChannelAsync(channelId) is IThreadChannel thread && thread.GuildId == guildId
                ? thread
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     If the bot can see the cached channel or thread and send messages in it. Archived threads are not cached,
    ///     use <see cref="BotCanSendInAsync" /> for them.
    /// </summary>
    public static bool BotCanSendIn(SocketGuild guild, ulong channelId)
    {
        var channel = guild.GetTextChannel(channelId);
        return channel is not null && CanSend(guild.CurrentUser, channel);
    }

    /// <summary>
    ///     Like <see cref="BotCanSendIn" />, but fetches threads and forum posts that are not cached (archived ones).
    ///     The bot needs the permissions in the thread's parent channel; sending unarchives the thread.
    /// </summary>
    /// <returns>If the bot can send, and the parent channel of a thread</returns>
    public static async Task<(bool CanSend, ulong? ParentId)> BotCanSendInAsync(DiscordSocketClient client,
        SocketGuild guild, ulong channelId)
    {
        if (guild.GetTextChannel(channelId) is { } cached)
            return (CanSend(guild.CurrentUser, cached), ParentOf(cached));

        var fetched = await GetSendableChannelAsync(client, guild.Id, channelId);
        if (fetched is not IThreadChannel thread ||
            ParentOf(thread) is not { } parentId || guild.GetChannel(parentId) is not { } parent)
            return (false, null);

        var permissions = guild.CurrentUser.GetPermissions(parent);
        return (permissions.ViewChannel && permissions.SendMessagesInThreads, parentId);
    }

    /// <summary>If the bot can view and send messages in the given cached text channel or thread</summary>
    public static bool CanSend(SocketGuildUser bot, SocketTextChannel channel)
    {
        var permissions = bot.GetPermissions(channel);
        return channel is SocketThreadChannel
            ? permissions.ViewChannel && permissions.SendMessagesInThreads
            : permissions.ViewChannel && permissions.SendMessages;
    }
}
