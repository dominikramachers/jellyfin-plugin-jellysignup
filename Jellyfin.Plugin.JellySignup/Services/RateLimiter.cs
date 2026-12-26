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
            return Recent(key).Count >= max;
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

            Recent(key).Add(DateTime.UtcNow);
        }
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
