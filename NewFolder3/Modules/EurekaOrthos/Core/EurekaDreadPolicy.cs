namespace DeepDungeon.Fsd.Core.EurekaOrthos;

public enum EurekaDreadCommand { None, Approach, Finish, Complete, Abort }

/// <summary>One finisher after confirmed floor-wide Storms. A recovered elite is never pursued.</summary>
public sealed class EurekaDreadPolicy
{
    private const int StormObservationMs = 4000;
    private const int FinisherObservationMs = 1500;
    private long? stormAt, finisherAt;
    public ulong Target { get; private set; }
    public bool Active => Target != 0;

    public void StormDispatched(long now) => stormAt = now;

    public bool CanObserveStorm(long now) =>
        stormAt is { } start && now >= start && now - start <= StormObservationMs;

    public bool Begin(bool noNaturalRecovery, bool stormConfirmed, ulong target,
        uint? hpBefore, uint hp, long now, bool floorNotice = false)
    {
        if (Active || !noNaturalRecovery || !stormConfirmed || !CanObserveStorm(now) ||
            target == 0 || !CanIdentifyCollapsedElite(hpBefore, hp, floorNotice)) return false;
        Target = target;
        // Keep the original window, including the time already spent waiting for the item.
        finisherAt = null;
        return true;
    }

    public EurekaDreadCommand Update(long now, ulong target, uint hp, bool dead, bool canFinish)
    {
        if (!Active) return EurekaDreadCommand.None;
        if (target != Target) return EurekaDreadCommand.Abort;
        if (dead || hp == 0) return EurekaDreadCommand.Complete;
        if (!IsCollapsed(hp)) return EurekaDreadCommand.Abort;
        if (finisherAt is { } fired)
            return now < fired || now - fired > FinisherObservationMs ? EurekaDreadCommand.Abort : EurekaDreadCommand.None;
        if (!CanObserveStorm(now)) return EurekaDreadCommand.Abort;
        return canFinish ? EurekaDreadCommand.Finish : EurekaDreadCommand.Approach;
    }

    public static bool CanIdentifyCollapsedElite(uint? hpBefore, uint hp, bool floorNotice) =>
        IsCollapsed(hp) && (hpBefore.HasValue ? hpBefore.Value > 9 : floorNotice);

    public static bool IsCollapsed(uint hp) => hp is > 0 and <= 9;
    public void FinisherDispatched(long now) => finisherAt = now;

    public void End()
    {
        Target = 0;
        stormAt = finisherAt = null;
    }
}
