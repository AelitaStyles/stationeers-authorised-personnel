// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Items;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Restraints;

/// <summary>
/// Harmony patches enforcing timed cuffing, movement slowdown, jump/jetpack blocking,
/// escort following, uncuffing, and hand lockout for handcuffed players.
/// </summary>
[HarmonyPatch]
internal static class HandcuffPatches {
	/// <summary>Handles applying handcuffs, toggling escort, uncuffing, and blocking cuffed attackers.</summary>
	[HarmonyPatch(typeof(Human), nameof(Human.AttackWith))]
	[HarmonyPrefix]
	[HarmonyPriority(Priority.High)]
	private static bool Human_AttackWith_Prefix(
		Human __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (!__instance.IsAlive()) {
			return true;
		}
		return TryHandleHumanAttack(__instance, in attack, doAction, ref __result);
	}

	/// <summary>Blocks cuffed players from attacking or using items on any target.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.AttackWith))]
	[HarmonyPrefix]
	[HarmonyPriority(Priority.High)]
	private static bool Thing_AttackWith_Prefix(Attack attack, ref Thing.DelayedActionInstance __result) {
		if (!HandcuffManager.HasAnyCuffed) {
			return true;
		}
		Human attacker = ResolveAttacker(in attack);
		if (!HandcuffManager.IsCuffed(attacker)) {
			return true;
		}
		__result = new Thing.DelayedActionInstance().Fail("Cuffed");
		return false;
	}

	/// <summary>Slows ground movement speed while handcuffed and unescorted.</summary>
	[HarmonyPatch(typeof(MovementController), nameof(MovementController.GetDesiredGroundVelocity))]
	[HarmonyPostfix]
	private static void MovementController_GetDesiredGroundVelocity_Postfix(MovementController __instance, ref Vector3 __result) {
		if (!HandcuffManager.HasAnyCuffed || __instance == null) {
			return;
		}
		if (HandcuffManager.TryGetRecord(__instance.parentEntity, out HandcuffRecord rec) && rec.EscortHumanId <= 0L) {
			__result *= HandcuffManager.CuffedSpeedScale;
		}
	}

	/// <summary>Prevents jumping while handcuffed and until the slip-out Space hold is released.</summary>
	[HarmonyPatch(typeof(MovementController), nameof(MovementController.HandleJump))]
	[HarmonyPrefix]
	private static bool MovementController_HandleJump_Prefix(MovementController __instance) =>
		HandcuffManager.ShouldAllowJump(__instance);

	/// <summary>Prevents jetpack thrust while handcuffed.</summary>
	[HarmonyPatch(typeof(MovementController), nameof(MovementController.HandleJetpack))]
	[HarmonyPrefix]
	private static bool MovementController_HandleJetpack_Prefix(MovementController __instance) =>
		!HandcuffManager.HasAnyCuffed || __instance == null || !HandcuffManager.IsCuffed(__instance.parentEntity);

	/// <summary>Blocks cuffed players from moving items into slots via their own inventory UI.</summary>
	[HarmonyPatch(typeof(Slot), nameof(Slot.PlayerMoveToSlot))]
	[HarmonyPrefix]
	private static bool Slot_PlayerMoveToSlot_Prefix() => !IsLocalPlayerCuffed();

	/// <summary>Blocks cuffed players from swapping slots via their own inventory UI.</summary>
	[HarmonyPatch(typeof(Slot), nameof(Slot.PlayerSwapToSlot))]
	[HarmonyPrefix]
	private static bool Slot_PlayerSwapToSlot_Prefix() => !IsLocalPlayerCuffed();

	/// <summary>Blocks cuffed players from swapping slots with world items.</summary>
	[HarmonyPatch(typeof(Slot), nameof(Slot.PlayerSwapToWorld))]
	[HarmonyPrefix]
	private static bool Slot_PlayerSwapToWorld_Prefix() => !IsLocalPlayerCuffed();

	/// <summary>Blocks cuffed players from dropping their own items via inventory controls.</summary>
	[HarmonyPatch(typeof(Slot), nameof(Slot.PlayerMoveToWorld))]
	[HarmonyPrefix]
	private static bool Slot_PlayerMoveToWorld_Prefix() => !IsLocalPlayerCuffed();

	/// <summary>Blocks cuffed players from inserting items into containers via inventory UI.</summary>
	[HarmonyPatch(typeof(Slot), nameof(Slot.PlayerInsertToFreeSlot))]
	[HarmonyPrefix]
	private static bool Slot_PlayerInsertToFreeSlot_Prefix() => !IsLocalPlayerCuffed();

	/// <summary>Blocks cuffed players from merging stacks via inventory UI.</summary>
	[HarmonyPatch(typeof(Slot), nameof(Slot.PlayerMergeToSlot))]
	[HarmonyPrefix]
	private static bool Slot_PlayerMergeToSlot_Prefix() => !IsLocalPlayerCuffed();

	/// <summary>Blocks cuffed players from smart-stowing items.</summary>
	[HarmonyPatch(typeof(InventoryManager), nameof(InventoryManager.SmartStow))]
	[HarmonyPrefix]
	private static bool InventoryManager_SmartStow_Prefix() => !IsLocalPlayerCuffed();

	/// <summary>Displays frisk and uncuff hints on cuffed players' passive tooltips.</summary>
	[HarmonyPatch(typeof(Human), nameof(Human.GetPassiveTooltip))]
	[HarmonyPostfix]
	private static void Human_GetPassiveTooltip_Postfix(Human __instance, ref PassiveTooltip __result) {
		if (!HandcuffManager.HasAnyCuffed || !__instance.IsAlive() || __instance == Human.LocalHuman || __instance.IsDead) {
			return;
		}
		if (!HandcuffManager.IsCuffed(__instance)) {
			return;
		}
		InteractionHelper.AppendPassiveTooltipLine(ref __result, "Hold RMB: Frisk | Shift+LMB: Uncuff");
	}

	/// <summary>Drives escorted handcuffed players to follow in front of their escort.</summary>
	[HarmonyPatch(typeof(MovementController), nameof(MovementController.PhysicsUpdate))]
	[HarmonyPostfix]
	private static void MovementController_PhysicsUpdate_Postfix(MovementController __instance) {
		if (!HandcuffManager.HasAnyCuffed || __instance == null || __instance.controllingBody == null) {
			return;
		}
		Human target = __instance.parentEntity;
		if (!HandcuffManager.TryGetRecord(target, out HandcuffRecord rec) || rec.EscortHumanId <= 0L) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(rec.EscortHumanId, out Human escort) || escort.IsDead) {
			return;
		}

		Vector3 flatForward = Vector3.ProjectOnPlane(escort.EntityRotation * Vector3.forward, Vector3.up);
		if (flatForward.sqrMagnitude < 0.001f) {
			flatForward = escort.transform.forward;
		}
		flatForward.Normalize();

		Vector3 desiredPos = escort.Position + flatForward * HandcuffManager.EscortFollowDistanceMeters;
		Vector3 delta = desiredPos - target.Position;
		delta.y = 0f;

		Rigidbody rb = __instance.controllingBody;
		Vector3 desiredVel = delta.magnitude > 0.12f
			? Vector3.ClampMagnitude(delta * 5.0f, 5.5f)
			: Vector3.zero;
		rb.velocity = new Vector3(desiredVel.x, rb.velocity.y, desiredVel.z);
	}

	/// <summary>Intercepts attacks on a <see cref="Human"/> to block cuffed attackers, apply cuffs, uncuff, or toggle escort.</summary>
	private static bool TryHandleHumanAttack(
		Human target,
		in Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance result
	) {
		Human attacker = ResolveAttacker(in attack);
		if (HandcuffManager.IsCuffed(attacker)) {
			result = new Thing.DelayedActionInstance().Fail("Cuffed");
			return false;
		}

		if (attack.SourceItem is Handcuffs cuffs && attacker.IsAlive() && attacker != target) {
			result = HandleApplyCuffs(target, attacker, cuffs, attack, doAction);
			return false;
		}

		if (HandcuffManager.IsCuffed(target) && attacker.IsAlive() && attacker != target) {
			result = HandleCuffedTargetInteract(target, attacker, attack);
			return false;
		}

		return true;
	}

	/// <summary>Validates range, claim rules, and target state before starting or committing a timed cuff application.</summary>
	private static Thing.DelayedActionInstance HandleApplyCuffs(Human target, Human attacker, Handcuffs cuffs, in Attack attack, bool doAction) {
		Thing.DelayedActionInstance action = new() {
			ActionMessage = "Handcuff",
			Duration = HandcuffManager.CuffApplyDurationSeconds
		};
		if (target.IsDead) {
			return action.Fail("Dead");
		}
		if (HandcuffManager.IsCuffed(target)) {
			return action.Fail("Already cuffed");
		}
		if (Vector3.Distance(attacker.Position, target.Position) > HandcuffManager.MaxApplyDistanceMeters) {
			return action.Fail("Out of reach");
		}
		if (!AreaClaimRegistry.CanUseWeaponAt(target.Position, attacker) || !AreaClaimRegistry.CanUseWeaponAt(attacker.Position, attacker)) {
			return action.Fail("Claimed area");
		}
		if (doAction) {
			// Human.AttackWithAllowIncomplete is true for suit repair; reject early mouse releases.
			if (attack.CompletedRatio < 0.99f) {
				return action.Fail("Cancelled");
			}
			if (GameManager.RunSimulation) {
				HandcuffManager.CuffServer(target, cuffs);
			} else if (NetworkManager.IsClient && AttackInteractionHelper.IsLocalAttacker(attack)) {
				HandcuffManager.RequestCuff(target, cuffs);
			}
		}
		return action.Succeed();
	}

	/// <summary>Dispatches hover tooltips for Shift+Interact uncuffing or empty-hand escort on a cuffed <paramref name="target"/>.</summary>
	private static Thing.DelayedActionInstance HandleCuffedTargetInteract(
		Human target,
		Human attacker,
		in Attack attack
	) {
		if (Vector3.Distance(attacker.Position, target.Position) > HandcuffManager.MaxApplyDistanceMeters) {
			return new Thing.DelayedActionInstance().Fail("Out of reach");
		}

		bool isLocalAttacker = AttackInteractionHelper.IsLocalAttacker(attack);
		if (isLocalAttacker && KeyLabelFormatter.IsShiftHeld()) {
			return BuildUncuffAction();
		}

		if (attack.SourceItem != null) {
			return new Thing.DelayedActionInstance().Fail("Empty hand required");
		}

		return BuildEscortAction(target, attacker);
	}

	/// <summary>Builds the timed uncuff action descriptor shown on the hold progress bar.</summary>
	internal static Thing.DelayedActionInstance BuildUncuffAction() =>
		new Thing.DelayedActionInstance {
			ActionMessage = "Uncuff",
			Duration = HandcuffManager.UncuffDurationSeconds
		}.Succeed();

	/// <summary>Builds the Escort/Release action descriptor for a cuffed target.</summary>
	internal static Thing.DelayedActionInstance BuildEscortAction(Human target, Human attacker) {
		bool alreadyEscorting = HandcuffManager.TryGetRecord(target, out HandcuffRecord rec)
			&& rec.EscortHumanId == attacker.ReferenceId;
		return new Thing.DelayedActionInstance {
			ActionMessage = alreadyEscorting ? "Release" : "Escort",
			Duration = 0.2f
		}.Succeed();
	}

	/// <summary>Resolves the attacking <see cref="Human"/> from the active hand or held source item.</summary>
	private static Human ResolveAttacker(in Attack attack) {
		if (attack.ActiveHand?.Parent is Human handHuman) {
			return handHuman;
		}
		return attack.SourceItem?.RootParentHuman;
	}

	/// <summary>Returns <c>true</c> when the local player is currently handcuffed.</summary>
	private static bool IsLocalPlayerCuffed() =>
		HandcuffManager.HasAnyCuffed && HandcuffManager.IsCuffed(Human.LocalHuman);
}

/// <summary>
/// Local client-side interaction patches enabling empty-hand LMB Escort/Release and Shift+LMB
/// uncuff holds on cuffed players across both singleplayer and multiplayer.
/// </summary>
[HarmonyPatch]
internal static class HandcuffLocalInteractionPatches {
	/// <summary>Executes Shift+LMB uncuffing on the acting client when holding an item over a cuffed target.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.AttackWithCompleteLocal))]
	[HarmonyPostfix]
	private static void Thing_AttackWithCompleteLocal_Postfix(Thing __instance) {
		if (GameManager.IsBatchMode
			|| !HandcuffManager.HasAnyCuffed
			|| __instance is not Human target
			|| !KeyLabelFormatter.IsShiftHeld()) {
			return;
		}
		if (CanCompleteLocalCuffAction(InventoryManager.Instance, target)) {
			HandcuffManager.RequestUncuff(target);
		}
	}

	/// <summary>Handles empty-hand LMB Escort/Release and Shift+LMB Uncuff holds on cuffed players.</summary>
	[HarmonyPatch(typeof(InventoryManager), nameof(InventoryManager.HandlePrimaryUse))]
	[HarmonyPrefix]
	private static bool InventoryManager_HandlePrimaryUse_Prefix(InventoryManager __instance) {
		if (!TryGetEmptyHandCuffedTarget(__instance, out Human target, out Human local)) {
			return true;
		}
		if (KeyManager.GetMouse("Primary")
			&& __instance.ActionCoroutine == null
			&& Vector3.Distance(local.Position, target.Position) <= HandcuffManager.MaxApplyDistanceMeters) {
			StartEmptyHandCuffAction(__instance, target, local);
		}
		return false;
	}

	/// <summary>Returns <c>true</c> when the local unrestrained player has an empty active hand aimed at another cuffed player.</summary>
	private static bool TryGetEmptyHandCuffedTarget(InventoryManager inv, out Human target, out Human local) {
		target = null;
		local = null;
		if (GameManager.IsBatchMode || !HandcuffManager.HasAnyCuffed || inv == null) {
			return false;
		}
		if (inv.ActiveHand?.Slot?.Get() != null || CursorManager.CursorThing is not Human candidate) {
			return false;
		}
		Human actor = InventoryManager.ParentHuman;
		if (!candidate.IsAlive() || !actor.IsAlive() || actor == candidate || HandcuffManager.IsCuffed(actor) || !HandcuffManager.IsCuffed(candidate)) {
			return false;
		}
		target = candidate;
		local = actor;
		return true;
	}

	/// <summary>Starts the native hold progress bar for empty-hand uncuffing or escort toggling.</summary>
	private static void StartEmptyHandCuffAction(InventoryManager inv, Human target, Human actor) {
		bool isUncuff = KeyLabelFormatter.IsShiftHeld();
		Thing.DelayedActionInstance action = isUncuff
			? HandcuffPatches.BuildUncuffAction()
			: HandcuffPatches.BuildEscortAction(target, actor);
		inv.ActionCoroutine = inv.StartCoroutine(
			inv.WaitUntilDone(() => CompleteEmptyHandCuffAction(inv, target, isUncuff), action, 0, 0)
		);
	}

	/// <summary>Commits an empty-hand uncuff or escort toggle once the hold bar reaches completion.</summary>
	private static void CompleteEmptyHandCuffAction(InventoryManager inv, Human target, bool isUncuff) {
		if (!CanCompleteLocalCuffAction(inv, target)) {
			return;
		}
		if (isUncuff) {
			HandcuffManager.RequestUncuff(target);
		} else {
			HandcuffManager.RequestToggleEscort(target, Human.LocalHuman);
		}
	}

	/// <summary>Verifies full hold completion, alive target, unrestrained actor, and reach before committing a cuff action.</summary>
	private static bool CanCompleteLocalCuffAction(InventoryManager inv, Human target) {
		Human local = Human.LocalHuman;
		return inv != null
			&& inv.LastCompletedRatio >= 0.99f
			&& target.IsAlive()
			&& local.IsAlive()
			&& local != target
			&& !HandcuffManager.IsCuffed(local)
			&& HandcuffManager.IsCuffed(target)
			&& Vector3.Distance(local.Position, target.Position) <= HandcuffManager.MaxApplyDistanceMeters;
	}
}
