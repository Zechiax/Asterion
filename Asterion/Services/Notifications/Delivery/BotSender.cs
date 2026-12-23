using Asterion.Common;
using Asterion.Interfaces;
using Discord;
using Discord.WebSocket;

namespace Asterion.Services.Notifications.Delivery;

/// <summary>
///     Sender with DiscordSocketClient - to send messages directly to channels, threads and forum posts.
/// </summary>
public class BotSender : INotificationSender
{
    private readonly IChannelSettingsService? _channelSettings;
    private readonly DiscordSocketClient _client;

    public BotSender(DiscordSocketClient client, IChannelSettingsService? channelSettings = null)
    {
        _client = client;
        _channelSettings = channelSettings;
    }

    public bool CanHandle(DeliveryTarget target) => target is BotDeliveryTarget;

    public async Task<ulong?> SendAsync(DeliveryTarget target, NotificationContent content, CancellationToken ct)
    {
        var botTarget = (BotDeliveryTarget)target;

        var channel = await ChannelAccess.GetSendableChannelAsync(_client, botTarget.GuildId, botTarget.ChannelId);
        if (channel is null)
            throw new NotificationSendException(
                $"Channel {botTarget.ChannelId} not found in guild {botTarget.GuildId}");

        IUserMessage message;
        try
        {
            message = await channel.SendMessageAsync(content.PingText, embed: content.Embed,
                components: content.Components);
        }
        catch (Exception ex)
        {
            throw new NotificationSendException($"Failed to send message to channel {botTarget.ChannelId}", ex);
        }

        // Threads and forum posts: remember their channel, so its default filters apply while they are archived
        if (channel is IThreadChannel thread && ChannelAccess.ParentOf(thread) is { } parentId &&
            _channelSettings is not null)
        {
            try
            {
                await _channelSettings.RememberThreadParentAsync(botTarget.GuildId, thread.Id, parentId, ct);
            }
            catch (Exception)
            {
                // Only an optimisation for the filters, the message was sent
            }
        }

        return message.Id;
    }
}
