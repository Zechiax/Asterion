using Asterion.Database.Models;

namespace Asterion.Interfaces;

/// <summary>
///     Default filters per channel (<see cref="ChannelSettings" />) and the parent channels of threads and forum posts
/// </summary>
public interface IChannelSettingsService
{
    /// <summary>The channel's row, null if the channel has no settings</summary>
    public Task<ChannelSettings?> GetAsync(ulong guildId, ulong channelId, CancellationToken ct = default);

    /// <summary>
    ///     The defaults that apply to subscriptions in the channel: the channel's own filters, with the parent
    ///     channel's filters for the ones it doesn't set. Null if neither has any.
    /// </summary>
    public Task<IReleaseFilterable?> GetEffectiveDefaultsAsync(ulong guildId, ulong channelId,
        CancellationToken ct = default);

    /// <summary>Applies the change to the channel's row, creating it if needed, and saves it</summary>
    public Task<ChannelSettings> UpdateAsync(ulong guildId, ulong channelId, Action<ChannelSettings> update,
        CancellationToken ct = default);

    /// <summary>Clears the channel's filters, the parent pointer of a thread is kept</summary>
    /// <returns>If the channel had any filters</returns>
    public Task<bool> ResetAsync(ulong guildId, ulong channelId, CancellationToken ct = default);

    /// <summary>
    ///     Remembers which channel a thread or forum post belongs to, so the parent channel's defaults apply to it
    ///     even while Discord has it archived (archived threads are not in the bot's cache)
    /// </summary>
    public Task RememberThreadParentAsync(ulong guildId, ulong threadId, ulong parentChannelId,
        CancellationToken ct = default);

    /// <summary>Threads and forum posts known to belong to the channel</summary>
    public Task<IReadOnlyList<ulong>> GetKnownChildChannelsAsync(ulong guildId, ulong parentChannelId,
        CancellationToken ct = default);

    /// <summary>Number of channels of the guild that have default filters</summary>
    public Task<int> CountChannelsWithFiltersAsync(ulong guildId, CancellationToken ct = default);
}
