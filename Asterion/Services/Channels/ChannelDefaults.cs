using Asterion.Database.Models;

namespace Asterion.Services.Channels;

/// <summary>Channel defaults merged with the defaults of the parent channel</summary>
public sealed record MergedChannelDefaults(ReleaseType? ReleaseFilter, string[]? LoaderFilter,
    string[]? GameVersionFilter) : IReleaseFilterable;

public static class ChannelDefaults
{
    /// <summary>
    ///     The defaults for subscriptions in <paramref name="channelId" />: each filter from the channel's row, or
    ///     from its parent's row (threads and forum posts) when the channel doesn't set it.
    ///     Null if neither row has a filter.
    /// </summary>
    /// <param name="settingsByChannel">The guild's channel rows by channel ID</param>
    public static IReleaseFilterable? Merge(IReadOnlyDictionary<ulong, ChannelSettings> settingsByChannel,
        ulong? channelId)
    {
        if (channelId is null || !settingsByChannel.TryGetValue(channelId.Value, out var own))
            return null;

        ChannelSettings? parent = null;
        if (own.ParentChannelId is { } parentId && parentId != own.ChannelId)
            settingsByChannel.TryGetValue(parentId, out parent);

        var merged = new MergedChannelDefaults(
            own.ReleaseFilter ?? parent?.ReleaseFilter,
            own.LoaderFilter ?? parent?.LoaderFilter,
            own.GameVersionFilter ?? parent?.GameVersionFilter);

        return merged is { ReleaseFilter: null, LoaderFilter: null, GameVersionFilter: null } ? null : merged;
    }
}
