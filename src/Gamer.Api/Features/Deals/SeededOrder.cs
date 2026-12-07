namespace Gamer.Api.Features.Deals;

/// <summary>A shuffle that stays the same for one seed (so paging is stable) and changes with a new one.</summary>
public static class SeededOrder
{
    public static uint Key(string text, int seed)
    {
        uint hash = 2166136261 ^ (uint)seed;
        foreach (char c in text)
        {
            hash = (hash ^ char.ToLowerInvariant(c)) * 16777619;
        }

        hash ^= hash >> 15;
        hash *= 2246822519;
        hash ^= hash >> 13;
        return hash;
    }
}
