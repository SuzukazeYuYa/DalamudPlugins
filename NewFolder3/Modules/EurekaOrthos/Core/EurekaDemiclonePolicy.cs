namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public readonly record struct EurekaDemicloneDecision(bool Wait, byte Stone);

/// <summary>One entry decision per observed floor, never an exploration overflow rule.</summary>
public sealed class EurekaDemiclonePolicy(bool acceptFirstFloor)
{
    private (uint Territory, int Floor)? identity;
    private long enteredAt, stableAt, nextAttempt;
    private (int Unei, int Doga, int Onion)? inventory;
    private bool done;
    private byte selected;
    private int countBefore;

    public EurekaDemicloneDecision Update(uint dungeon, uint territory, int floor, long now,
        bool ready, bool permitted, int unei, int doga, int onion)
    {
        if (!ready || !EurekaFloorPolicy.Matches(dungeon, territory, floor)) return default;
        var current = (territory, floor);
        if (identity != current)
        {
            bool first = identity == null;
            identity = current;
            enteredAt = stableAt = now;
            inventory = null;
            selected = 0;
            done = first && !acceptFirstFloor || floor == 100;
        }
        if (done) return default;
        if (!permitted || now < enteredAt || now - enteredAt > 15000)
        { done = true; return default; }
        if (unei is < 0 or > 3 || doga is < 0 or > 3 || onion is < 0 or > 3 || unei + doga + onion > 3)
            return new(true, 0);
        int Count(byte id) => id switch { 1 => unei, 2 => doga, 3 => onion, _ => 0 };
        int total = unei + doga + onion;
        bool accelerate = floor is >= 95 and <= 98;
        if (selected != 0)
        {
            if (Count(selected) < countBefore || (accelerate && total <= 1)) { done = true; return default; }
            return new(true, now >= nextAttempt ? selected : (byte)0);
        }
        var observed = (unei, doga, onion);
        if (inventory != observed) { inventory = observed; stableAt = now; }
        // Do not treat the first native zero/partial frame as the entry inventory.
        if (now - enteredAt < 1000 || now - stableAt < 500) return new(true, 0);
        bool boss = floor % 10 == 0 || floor == 99;
        // On the final normal floors keep one clone for 99, preferably Onion.
        int minimum = boss ? 1 : accelerate ? 2 : 3;
        if (total < minimum)
        { done = true; return default; }
        selected = boss ? onion > 0 ? (byte)3 : unei > 0 ? (byte)1 : (byte)2
            : doga > 0 ? (byte)2 : unei > 0 ? (byte)1 : (byte)3;
        countBefore = Count(selected);
        return new(true, selected);
    }

    public void Attempted(long now) => nextAttempt = now + 1000;
    public void Skip() => done = true;
}
