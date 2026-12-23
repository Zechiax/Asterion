using Asterion.Database;
using Asterion.Database.Models;
using Asterion.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asterion.Services.Channels;

public class ChannelSettingsService(IServiceProvider services) : IChannelSettingsService
{
    public async Task<ChannelSettings?> GetAsync(ulong guildId, ulong channelId, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        return await db.ChannelSettings.AsNoTracking()
            .FirstOrDefaultAsync(c => c.GuildId == guildId && c.ChannelId == channelId, ct);
    }

    public async Task<IReleaseFilterable?> GetEffectiveDefaultsAsync(ulong guildId, ulong channelId,
        CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        var own = await db.ChannelSettings.AsNoTracking()
            .FirstOrDefaultAsync(c => c.GuildId == guildId && c.ChannelId == channelId, ct);
        if (own is null)
            return null;

        var rows = new Dictionary<ulong, ChannelSettings> { [own.ChannelId] = own };
        if (own.ParentChannelId is { } parentId)
        {
            var parent = await db.ChannelSettings.AsNoTracking()
                .FirstOrDefaultAsync(c => c.GuildId == guildId && c.ChannelId == parentId, ct);
            if (parent is not null)
                rows[parent.ChannelId] = parent;
        }

        return ChannelDefaults.Merge(rows, channelId);
    }

    public async Task<ChannelSettings> UpdateAsync(ulong guildId, ulong channelId, Action<ChannelSettings> update,
        CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        var row = await db.ChannelSettings.FirstOrDefaultAsync(c => c.GuildId == guildId && c.ChannelId == channelId,
            ct);
        if (row is null)
        {
            row = new ChannelSettings { GuildId = guildId, ChannelId = channelId };
            db.ChannelSettings.Add(row);
        }

        update(row);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<bool> ResetAsync(ulong guildId, ulong channelId, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        var row = await db.ChannelSettings.FirstOrDefaultAsync(c => c.GuildId == guildId && c.ChannelId == channelId,
            ct);
        if (row is null || !row.HasFilters)
            return false;

        if (row.ParentChannelId is null)
        {
            db.ChannelSettings.Remove(row);
        }
        else
        {
            // Keep the parent pointer, the parent's defaults still apply to the thread
            row.ReleaseFilter = null;
            row.LoaderFilter = null;
            row.GameVersionFilter = null;
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task RememberThreadParentAsync(ulong guildId, ulong threadId, ulong parentChannelId,
        CancellationToken ct = default)
    {
        if (threadId == parentChannelId)
            return;

        using var scope = services.CreateScope();
        await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        var row = await db.ChannelSettings.FirstOrDefaultAsync(c => c.GuildId == guildId && c.ChannelId == threadId,
            ct);
        if (row is null)
        {
            db.ChannelSettings.Add(new ChannelSettings
            {
                GuildId = guildId, ChannelId = threadId, ParentChannelId = parentChannelId
            });
        }
        else if (row.ParentChannelId == parentChannelId)
        {
            return;
        }
        else
        {
            row.ParentChannelId = parentChannelId;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another notification or click added the row at the same time, it has the same parent
        }
    }

    public async Task<IReadOnlyList<ulong>> GetKnownChildChannelsAsync(ulong guildId, ulong parentChannelId,
        CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        return await db.ChannelSettings.AsNoTracking()
            .Where(c => c.GuildId == guildId && c.ParentChannelId == parentChannelId)
            .Select(c => c.ChannelId)
            .ToListAsync(ct);
    }

    public async Task<int> CountChannelsWithFiltersAsync(ulong guildId, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await using var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        return await db.ChannelSettings.CountAsync(c => c.GuildId == guildId &&
                                                        (c.ReleaseFilter != null ||
                                                         c.SerializedLoaderFilter != null ||
                                                         c.SerializedGameVersionFilter != null), ct);
    }
}
