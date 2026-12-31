// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Items;
using HarmonyLib;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Patches;

/// <summary>
/// Intercepts <see cref="Human.AttackWith"/> when a player swings a <see cref="SecurityBaton"/>
/// at another <see cref="Human"/> to apply non-lethal stun and light blunt trauma.
/// </summary>
[HarmonyPatch(typeof(Human), nameof(Human.AttackWith))]
internal static class SecurityBatonPatches {
	/// <summary>Intercepts melee attacks on a <see cref="Human"/> when wielding a <see cref="SecurityBaton"/>.</summary>
	[HarmonyPrefix]
	private static bool Human_AttackWith_Prefix(
		Human __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (!__instance.IsAlive()) {
			return true;
		}

#pragma warning disable Harmony003
		DynamicThing sourceItem = attack.SourceItem;
#pragma warning restore Harmony003
		if (sourceItem is not SecurityBaton baton || !baton.IsAlive() || baton.RootParent == __instance) {
			return true;
		}

		__result = ExecuteBatonAttack(__instance, baton, doAction);
		return false;
	}

	/// <summary>Validates baton cooldown and area-claim rules before executing a melee strike on <paramref name="target"/>.</summary>
	private static Thing.DelayedActionInstance ExecuteBatonAttack(Human target, SecurityBaton baton, bool doAction) {
		Thing.DelayedActionInstance action = new() {
			Duration = 0f,
			ActionMessage = "Strike"
		};

		if (baton.IsOnCooldown) {
			action.IsDisabled = true;
			return action;
		}
		Human holder = baton.RootParentHuman;
		if (!AreaClaimRegistry.CanUseWeaponAt(target.Position, holder)
			|| (holder.IsAlive() && !AreaClaimRegistry.CanUseWeaponAt(holder.Position, holder))) {
			return action.Fail("Claimed area");
		}

		if (!doAction) {
			return action;
		}

		baton.ExecuteStrike(target);
		return action.Succeed();
	}
}
