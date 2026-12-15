namespace DeepDungeon.Fsd.Dalamud.Runtime.Combat;

internal sealed partial class CombatAssistPolicy
{
    private ulong eurekaSelectedSecondary;

    partial void RestrictOptionalCombatChoice(in CombatTargetRequest request, ref CombatTargetChoice choice)
    {
        if (request.Context is not { Duty.DungeonId: 3 } context) return;
        // Revalidate clearing targets and same-frame choices before issuing an attack target.
        if (choice.Target is { } target && !request.Allowed(target))
        {
            choice = Service.LocalPlayer is { } player ? Choose(request with { SightOrigin = player.Position }) : default;
            if (choice.Target == null) choice = choice with { HoldFire = true };
        }
        // During the approach, do not let the generic nearby fallback pull a different idle enemy.
        if (!request.InCombat && !request.PassageOpen && !request.BossFloor &&
            context.EurekaRoomPriorityId != 0 && context.ClearingTargetId == context.EurekaRoomPriorityId &&
            choice.Target?.GameObjectId != context.EurekaRoomPriorityId &&
            (choice.Target == null || !Floor.EnemyChaseHelper.IsAggroedToPlayer(choice.Target.GameObjectId)))
        {
            choice = new(null, "U room priority approach", HoldFire: true);
            return;
        }
        if (choice.Target is { } selected)
        {
            eurekaSelectedSecondary = EurekaCombatGate.IsSecondaryPull(context, selected) ? selected.GameObjectId : 0;
            return;
        }
        // The passage can open with no replacement target. Release a secondary
        // target that this controller picked if it has not aggroed us.
        if (eurekaSelectedSecondary != 0 &&
            Service.TargetManager.Target is global::Dalamud.Game.ClientState.Objects.Types.IBattleChara previous &&
            previous.GameObjectId == eurekaSelectedSecondary)
        {
            if (request.Allowed(previous)) return;
            choice = choice with { HoldFire = true };
        }
        eurekaSelectedSecondary = 0;
    }
}
