namespace DeepDungeon.Fsd.Dalamud;

internal partial class FsdEngine
{
    private bool HoldingForClone => _ddHost?.Context is { } ctx &&
        ctx.CloneHoldUntil > Environment.TickCount64 && ctx.Duty.DungeonId == 3 &&
        ctx.Duty.IsInDuty && !ctx.Duty.IsTransitioning && !ctx.AttemptAborted;

    partial void RestrictOptionalRotation(ref bool suppressOutput)
    {
        suppressOutput |= EurekaGazePolicy.Holds(_ddHost?.Context) || HoldingForClone;
        if (_ddHost?.Context is { } ctx)
            ctx.CloneOutputStopped = HoldingForClone && !_rotationControl.DesiredEnabled &&
                ReadRotationState(EffectiveRotation.Provider) == DeepDungeon.Fsd.Runtime.FsdRotationState.Off;
    }
    partial void SuspendOptionalGcdProtection(ref bool hold) =>
        hold |= EurekaGazePolicy.Holds(_ddHost?.Context) || HoldingForClone || (IsRunActive && UseEurekaRotation);
}
