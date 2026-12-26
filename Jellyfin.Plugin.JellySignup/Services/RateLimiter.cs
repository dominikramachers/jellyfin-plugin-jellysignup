using System.Net;
using System.Net.Sockets;

namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Einfache Begrenzung im Arbeitsspeicher, gleitendes Fenster von einer Stunde.</summary>
public sealed class RateLimiter
{
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);
    private readonly object _lock = new();
    private readonly Dictionary<string, List<DateTime>> _hits = new();

    public bool IsBlocked(string key, int max)
    {
        lock (_lock)
        {
            return Recent(Normalize(key)).Count >= max;
        }
    }

    public void Hit(string key)
    {
        lock (_lock)
        {
            if (_hits.Count > 5000)
            {
                foreach (var old in _hits.Where(p => p.Value.All(t => t < DateTime.UtcNow - Window)).Select(p => p.Key).ToList())
                {
                    _hits.Remove(old);
                }
            }

            Recent(Normalize(key)).Add(DateTime.UtcNow);
        }
    }

    /// <summary>Ein IPv6-Anschluss hat meist ein ganzes /64. Schlüssel der Form "art:adresse" zählen deshalb je /64.</summary>
    private static string Normalize(string key)
    {
        var split = key.IndexOf(':', StringComparison.Ordinal);
        if (split < 0 || !IPAddress.TryParse(key[(split + 1)..], out var address)
            || address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return key;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            return key[..(split + 1)] + address.MapToIPv4();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return key[..(split + 1)] + new IPAddress(bytes);
    }

    private List<DateTime> Recent(string key)
    {
        if (!_hits.TryGetValue(key, out var list))
        {
            list = new List<DateTime>();
            _hits[key] = list;
        }

        list.RemoveAll(t => t < DateTime.UtcNow - Window);
        return list;
    }
}
