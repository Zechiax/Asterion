using System.Globalization;

namespace Asterion.Common;

/// <summary>
///     Where a settings panel was opened from: the page of the manage list and the channel the list was limited to
///     (<c>/manage channel:</c>). Carried in custom IDs as <c>{page}</c> or <c>{page}.{channelId}</c>, so panels
///     opened before the channel scope existed keep working.
/// </summary>
public readonly record struct ListPosition(int Page, ulong? Channel = null)
{
    private const char Separator = '.';

    public static implicit operator ListPosition(int page) => new(page);

    public ListPosition WithPage(int page) => this with { Page = page };

    /// <summary>Parses <c>{page}</c> or <c>{page}.{channelId}</c>, invalid parts are ignored</summary>
    public static ListPosition Parse(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return new ListPosition(0);

        var separator = value.IndexOf(Separator);
        var pagePart = separator < 0 ? value : value[..separator];
        var page = int.TryParse(pagePart, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? Math.Max(parsed, 0)
            : 0;

        ulong? channel = null;
        if (separator >= 0 &&
            ulong.TryParse(value[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            channel = id;

        return new ListPosition(page, channel);
    }

    public override string ToString()
    {
        var page = Page.ToString(CultureInfo.InvariantCulture);
        return Channel is { } channel ? $"{page}{Separator}{channel.ToString(CultureInfo.InvariantCulture)}" : page;
    }
}

/// <summary>
///     Panel owner ID paired with an optional channel scope, formatted as <c>{ownerId}</c> or
///     <c>{ownerId};{channelId}</c>. Uses <c>;</c> so <see cref="Asterion.Attributes.DoUserCheck" /> continues to
///     extract <c>ownerId</c> from the first segment without changing existing custom ID routes.
/// </summary>
public readonly record struct OwnerScope(ulong OwnerId, ulong? Channel = null)
{
    private const char Separator = ';';

    public static implicit operator OwnerScope(ulong ownerId) => new(ownerId);

    public static OwnerScope Parse(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return new OwnerScope(0);

        var separator = value.IndexOf(Separator);
        var ownerPart = separator < 0 ? value : value[..separator];
        ulong.TryParse(ownerPart, NumberStyles.None, CultureInfo.InvariantCulture, out var ownerId);

        ulong? channel = null;
        if (separator >= 0 &&
            ulong.TryParse(value[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            channel = id;

        return new OwnerScope(ownerId, channel);
    }

    public static ulong? ParseChannel(string? value)
    {
        return ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
    }

    public override string ToString()
    {
        var owner = OwnerId.ToString(CultureInfo.InvariantCulture);
        return Channel is { } channel ? $"{owner}{Separator}{channel.ToString(CultureInfo.InvariantCulture)}" : owner;
    }
}
