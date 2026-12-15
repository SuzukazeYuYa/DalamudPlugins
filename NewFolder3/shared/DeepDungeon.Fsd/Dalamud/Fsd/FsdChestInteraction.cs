using System;
using System.Collections.Generic;
using System.Numerics;
using global::Dalamud.Game.ClientState.Conditions;
using global::Dalamud.Game.ClientState.Objects.Types;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud.Runtime;
using DeepDungeon.Fsd.Dalamud.Runtime.Floor;
using DeepDungeon.Fsd.Dalamud.Runtime.Search;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Runtime;

namespace DeepDungeon.Fsd.Dalamud
{
    internal sealed class FsdChestInteraction(FsdSettings configuration, IRunOptionsProvider options)
    {
        // Known Deep Dungeon treasure object DataIds
        private const uint SilverCoffer = 0x1EA13D;
        private const uint GoldCoffer = 0x1EA13E;
        private const uint BandedCoffer = 0x1EA1F7;

        // Bronze variants by territory (from BossMod)
        private static readonly HashSet<uint> BronzeChestIDs = new()
        {
            // PotD
            782, 783, 784, 785, 786, 787, 788, 789, 790, 802, 803, 804, 805,
            // HoH
            1036, 1037, 1038, 1039, 1040, 1041, 1042, 1043, 1044, 1045, 1046, 1047, 1048, 1049,
            // EO
            1541, 1542, 1543, 1544, 1545, 1546, 1547, 1548, 1549, 1550, 1551, 1552, 1553, 1554,
            // PT
            1881, 1882, 1883, 1884, 1885, 1886, 1887, 1888, 1889, 1890, 1891, 1892, 1893, 1906, 1907, 1908
        };

		internal static bool IsGold(IGameObject obj) => obj.BaseId == GoldCoffer;
		internal static bool IsSilver(IGameObject obj) => obj.BaseId == SilverCoffer;
		internal static bool IsBanded(IGameObject obj) => obj.BaseId == BandedCoffer;
		internal static bool IsBronze(IGameObject obj) => BronzeChestIDs.Contains(obj.BaseId);
		internal static bool TryClassify(IGameObject obj, out FloorChestKind kind)
		{
			if (IsGold(obj))
			{
				kind = FloorChestKind.Gold;
				return true;
			}
			if (IsSilver(obj))
			{
				kind = FloorChestKind.Silver;
				return true;
			}
			if (IsBronze(obj))
			{
				kind = FloorChestKind.Bronze;
				return true;
			}

			kind = default;
			return false;
		}

#if NEWFOLDER3_U_MODULE
        internal Func<bool>? AllowEurekaBandedDispatch { get; set; }
#endif

        internal NavigationRange Range => new(Math.Clamp(configuration.NecromancerChestInteractDistance, 0.5f, 2f));
        internal static bool SilverSafe => Service.LocalPlayer is { } player &&
#if NEWFOLDER3_U_MODULE
            (EurekaSilverAccess() ?? (player.CurrentHp >= player.MaxHp * 0.85));

        private static unsafe bool? EurekaSilverAccess()
        {
            if (!DeepDungeon.Fsd.Core.EurekaOrthos.EurekaRuntime.Enabled ||
                Service.ClientState.TerritoryType is < 1099 or > 1108) return null;
            var framework = FFXIVClientStructs.FFXIV.Client.Game.Event.EventFramework.Instance();
            var dd = framework == null ? null : framework->GetInstanceContentDeepDungeon();
            return dd == null ? null : DeepDungeon.Fsd.Core.EurekaOrthos.EurekaHeightPolicy.SilverAccess(
                dd->DeepDungeonId, Service.ClientState.TerritoryType, dd->Floor,
                Runtime.Navigation.CombatPositionNavigation.CurrentYOffset);
        }
#else
            player.CurrentHp >= player.MaxHp * 0.85;
#endif

        internal static bool IsAllowedChest(FloorChestKind? kind, RunOptions opts) => !opts.DiscoveryOnly && kind switch
        {
            FloorChestKind.Bronze => opts.OpenBronze,
            FloorChestKind.Silver => opts.OpenSilver,
            FloorChestKind.Gold => opts.OpenGold,
            null => true,
            _ => false
        };

        internal bool TryDispatch(FloorObjectEvidence target, FloorChestKind? kind, DateTime now, ref DateTime lastDispatch)
        {
#if NEWFOLDER3_U_MODULE
            if (EurekaSilverAccess() == false) return false; // +14 cannot reach any coffer.
            if (kind == null && GameState.DungeonCatalog.TryGetByTerritoryId(Service.ClientState.TerritoryType, out var dungeon) &&
                dungeon.DutyDungeonId == 3 && AllowEurekaBandedDispatch?.Invoke() != true) return false;
#endif
            var opts = options.Current;
            bool aggressive = opts.LocalAggressiveChestInteraction ?? configuration.AggressiveChestInteraction;
            if (now - lastDispatch < InteractionTiming.GetRetryInterval(aggressive) ||
                !DeepDungeonHelper.IsInDeepDungeon() || Service.Condition[ConditionFlag.BetweenAreas] ||
                Service.Condition[ConditionFlag.BetweenAreas51] || (!aggressive && Service.Condition[ConditionFlag.Casting]) ||
                Service.LocalPlayer is not { IsDead: false } player) return false;
            bool allowed = IsAllowedChest(kind, opts) &&
                (kind != FloorChestKind.Silver || SilverSafe);
            var obj = Service.GameObjects[target.ObjectIndex];
            if (!allowed || obj is not { IsTargetable: true } || (kind == null && !IsBanded(obj)) ||
                obj.GameObjectId != target.GameObjectId ||
                obj.EntityId != target.EntityId || obj.BaseId != target.BaseId ||
                !Range.Contains(player.Position, obj.Position) ||
                Runtime.Navigation.CombatPositionNavigation.Sight(player.Position, obj.Position, 0f, out _) !=
                    Runtime.Navigation.CombatSight.Clear) return false;
            GameInteraction.InteractWith(obj, Range.Radius,
                kind == null, out _, out bool dispatched, out _);
            if (dispatched) lastDispatch = now;
            return dispatched;
        }
    }
}
