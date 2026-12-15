using System.Collections.Generic;

namespace DeepDungeon.Fsd.Core;

public enum UOrthosSilverChestRelief { Ready, Waiting, Use, Skip }

/// <summary>One bounded recovery window per U Orthos silver chest; a stuck chest is abandoned, not retried forever.</summary>
public sealed class UOrthosSilverChestOvercapPolicy
{
    public const int ReliefWindowMilliseconds = 8000;
    private readonly Dictionary<uint, long> _deadlines = new();
    private readonly HashSet<uint> _abandoned = new();

    public bool IsAbandoned(uint chestId) => _abandoned.Contains(chestId);

    public bool Abandon(uint chestId)
    {
        _deadlines.Remove(chestId);
        return _abandoned.Add(chestId);
    }

    public UOrthosSilverChestRelief Evaluate(uint chestId, long now, int stock, bool itemPending,
        bool eligibleMagicite, bool atChest)
    {
        if (IsAbandoned(chestId)) return UOrthosSilverChestRelief.Skip;
        if (stock is >= 0 and < 3)
        {
            _deadlines.Remove(chestId);
            return UOrthosSilverChestRelief.Ready;
        }
        if (atChest && _deadlines.TryGetValue(chestId, out var deadline) && now >= deadline)
            return UOrthosSilverChestRelief.Skip;
        if (atChest) _deadlines.TryAdd(chestId, now + ReliefWindowMilliseconds);
        if (stock < 0 || itemPending || !eligibleMagicite) return UOrthosSilverChestRelief.Waiting;
        return atChest ? UOrthosSilverChestRelief.Use : UOrthosSilverChestRelief.Waiting;
    }
}
