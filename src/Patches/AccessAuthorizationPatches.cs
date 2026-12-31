// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Printer;
using AuthorisedPersonnel.Structures;
using HarmonyLib;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Patches;

/// <summary>
/// Integrates AuthorisedPersonnel's dual-code MkII locks into vanilla <see cref="Thing.IsAuthorized"/>
/// and protects MkII-locked devices from unauthorised vanilla <see cref="AccessController"/> edits.
/// </summary>
[HarmonyPatch]
internal static class AccessAuthorizationPatches {
	/// <summary>Enforces MkII dual-code rules on access-capable devices before vanilla colour-card checks.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.IsAuthorized))]
	[HarmonyPrefix]
	private static bool Thing_IsAuthorized_Prefix(Thing __instance, Thing thing, ref bool __result) {
		if (!__instance.IsAlive() || !__instance.HasAccessState) {
			return true;
		}

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(__instance);
		if (!rule.HasLock) {
			return true;
		}

		__result = DeviceLockRegistry.CanOperate(__instance, thing);
		return false;
	}

	/// <summary>Blocks vanilla Access Controller scans against MkII-locked devices unless the holder has Admin access.</summary>
	[HarmonyPatch(typeof(AccessController), nameof(AccessController.OnTabletScanned))]
	[HarmonyPrefix]
	private static bool AccessController_OnTabletScanned_Prefix(AccessController __instance, Thing thing) {
		if (!thing.IsAlive() || !DeviceLockRegistry.HasMkIILock(thing)) {
			return true;
		}

		Human holder = __instance.IsAlive() && __instance.Tablet.IsAlive() ? __instance.Tablet.RootParentHuman : null;
		return DeviceLockRegistry.CanAdminister(thing, holder);
	}

	/// <summary>
	/// Rejects vanilla multiplayer colour-access edits on MkII-locked devices.
	/// Vanilla <see cref="AccessChangeFromClient"/> carries no authenticated client sender ID
	/// (Stationeers passes the server host ID), and MkII locks are managed exclusively via
	/// LaunchPadBooster's authenticated <c>SetDeviceRuleMessage</c>.
	/// </summary>
	[HarmonyPatch(typeof(AccessChangeFromClient), nameof(AccessChangeFromClient.Process))]
	[HarmonyPrefix]
	private static bool AccessChangeFromClient_Process_Prefix(AccessChangeFromClient __instance) {
		if (__instance == null) {
			return true;
		}
		return !ThingLifetime.TryFindAlive(__instance.ThingId, out Thing target)
			|| !DeviceLockRegistry.HasMkIILock(target);
	}

	/// <summary>Evicts stored MkII locks and printer configs when a <see cref="Thing"/> is deregistered.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnDeregistered))]
	[HarmonyPostfix]
	private static void Thing_OnDeregistered_Postfix(Thing __instance) {
		if (__instance == null || __instance.ReferenceId <= 0) {
			return;
		}
		DeviceLockRegistry.Remove(__instance.ReferenceId);
		SecurityPrinterConfigStore.Remove(__instance.ReferenceId);
		AreaClaimPlayerExplosiveScopePatches.ForgetThing(__instance.ReferenceId);
		AreaClaimPortableCanisterPatches.ForgetThing(__instance.ReferenceId);
	}
}

/// <summary>
/// Allows Security-exempt or Admin MkII card holders to breach a locked checkpoint Exit door
/// directly via vanilla <see cref="Door.InteractWith"/> (without requiring Delightful Diegetics).
/// </summary>
[HarmonyPatch]
internal static class CheckpointExitOverridePatch {
	/// <summary>Intercepts vanilla door Open interactions on locked checkpoint Exit doors for Security override.</summary>
	[HarmonyPatch(typeof(Door), nameof(Door.InteractWith))]
	[HarmonyPrefix]
	private static bool Door_InteractWith_Prefix(
		Door __instance,
		Interactable interactable,
		Interaction interaction,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) => TryHandleExitOverride(__instance, interactable, in interaction, doAction, ref __result);

	/// <summary>Validates checkpoint Exit override eligibility and opens the door temporarily when triggered.</summary>
	private static bool TryHandleExitOverride(
		Door door,
		Interactable interactable,
		in Interaction interaction,
		bool doAction,
		ref Thing.DelayedActionInstance result
	) {
		if (!door.IsAlive()
			|| !door.IsLocked
			|| door.IsOpen
			|| interactable == null
			|| interactable != door.InteractOpen
			|| interaction.SourceThing is not Human actor
			|| !SecurityCheckpointRegistry.CanSecurityOverrideExit(door, actor)) {
			return true;
		}

		Thing.DelayedActionInstance action = new() {
			ActionMessage = "Security Override"
		};
		if (doAction && (GameManager.RunSimulation || actor == Human.LocalHuman)) {
			SecurityCheckpointNetwork.RequestExitOverride(door, actor);
		}
		result = action.Succeed();
		return false;
	}
}
