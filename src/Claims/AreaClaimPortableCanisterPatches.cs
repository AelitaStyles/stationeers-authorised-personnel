// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Tracks custody and origin of portable gas canisters (<see cref="GasCanister"/> and
/// <see cref="DynamicGasCanister"/>) and enforces <see cref="AuthorisedPersonnelConfig.ClaimPortableCanisterPolicy"/>
/// on peaceful-claim bursts, including suppressing the <c>spark: true</c> ignition flag on suppressed canisters.
/// </summary>
[HarmonyPatch]
internal static class AreaClaimPortableCanisterPatches {
	private static readonly Dictionary<long, CanisterProvenance> ProvenanceByCanisterId = new();

	[ThreadStatic]
	private static bool _suppressActiveCanister;

	/// <summary>True on the current thread while a suppressed portable canister burst is executing.</summary>
	internal static bool IsCanisterSuppressed => _suppressActiveCanister;

	/// <summary>Clears all tracked canister provenance records on world teardown.</summary>
	internal static void ClearTracking() => ProvenanceByCanisterId.Clear();

	/// <summary>Removes provenance tracking for a deregistered canister.</summary>
	internal static void ForgetThing(long referenceId) => ProvenanceByCanisterId.Remove(referenceId);

	/// <summary>Records canister provenance whenever a player picks up or stows a portable gas canister.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnChildEnterInventory))]
	[HarmonyPrefix]
	private static void Thing_OnChildEnterInventory_Prefix(Thing __instance, DynamicThing newChild) {
		if (!GameManager.RunSimulation || newChild is not (GasCanister or DynamicGasCanister)) {
			return;
		}
		Human holder = __instance as Human ?? __instance?.RootParentHuman;
		RecordCanisterTouch(newChild, holder);
	}

	/// <summary>Records canister provenance whenever a player drags a portable canister into a slot.</summary>
	[HarmonyPatch(typeof(DynamicThing), nameof(DynamicThing.DragInSlot))]
	[HarmonyPrefix]
	private static void DynamicThing_DragInSlot_Prefix(DynamicThing __instance, Slot destinationSlot) {
		if (!GameManager.RunSimulation || __instance is not (GasCanister or DynamicGasCanister)) {
			return;
		}
		Human dragger = destinationSlot?.Parent as Human ?? destinationSlot?.Parent?.RootParentHuman;
		RecordCanisterTouch(__instance, dragger);
	}

	/// <summary>Enters canister burst suppression if a bursting <see cref="GasCanister"/> violates peaceful claim policy.</summary>
	[HarmonyPatch(typeof(GasCanister), nameof(GasCanister.OnDamageDestroyed))]
	[HarmonyPrefix]
	private static void GasCanister_OnDamageDestroyed_Prefix(GasCanister __instance, out bool __state) =>
		BeginCanisterBurst(__instance, out __state);

	/// <summary>Restores the outer canister suppression flag after a <see cref="GasCanister"/> burst finishes.</summary>
	[HarmonyPatch(typeof(GasCanister), nameof(GasCanister.OnDamageDestroyed))]
	[HarmonyFinalizer]
	private static Exception GasCanister_OnDamageDestroyed_Finalizer(Exception __exception, bool __state) =>
		EndCanisterBurst(__exception, __state);

	/// <summary>Enters canister burst suppression if a bursting <see cref="DynamicGasCanister"/> violates peaceful claim policy.</summary>
	[HarmonyPatch(typeof(DynamicGasCanister), nameof(DynamicGasCanister.OnDamageDestroyed))]
	[HarmonyPrefix]
	private static void DynamicGasCanister_OnDamageDestroyed_Prefix(DynamicGasCanister __instance, out bool __state) =>
		BeginCanisterBurst(__instance, out __state);

	/// <summary>Restores the outer canister suppression flag after a <see cref="DynamicGasCanister"/> burst finishes.</summary>
	[HarmonyPatch(typeof(DynamicGasCanister), nameof(DynamicGasCanister.OnDamageDestroyed))]
	[HarmonyFinalizer]
	private static Exception DynamicGasCanister_OnDamageDestroyed_Finalizer(Exception __exception, bool __state) =>
		EndCanisterBurst(__exception, __state);

	/// <summary>Strips the ignition spark flag when a suppressed canister vents its gas mixture into the atmosphere.</summary>
	[HarmonyPatch(typeof(AtmosphericEventInstance), nameof(AtmosphericEventInstance.CloneGlobalAddGasMix), typeof(WorldGrid), typeof(GasMixture), typeof(bool))]
	[HarmonyPrefix]
	private static void CloneGlobalAddGasMix_Prefix(ref bool spark) {
		if (_suppressActiveCanister && spark) {
			spark = false;
		}
	}

	/// <summary>Updates custody and origin metadata for <paramref name="canister"/> when handled by <paramref name="actor"/>.</summary>
	private static void RecordCanisterTouch(Thing canister, Human actor) {
		if (!canister.IsAlive() || !actor.IsAlive()) {
			return;
		}
		int currentClaimId = 0;
		bool isMember = false;
		if (AreaClaimRegistry.TryFindProtectingClaimAt(canister.Position, out ClaimMotherboard board)) {
			currentClaimId = board.ClaimId;
			isMember = board.IsClaimMember(actor);
		}
		CanisterProvenance? prev = ProvenanceByCanisterId.TryGetValue(canister.ReferenceId, out CanisterProvenance existing)
			? existing
			: null;
		ProvenanceByCanisterId[canister.ReferenceId] = CanisterProvenance.RecordTouch(prev, actor.ReferenceId, currentClaimId, isMember);
	}

	/// <summary>Saves the prior thread-local suppression flag and activates suppression when <paramref name="canister"/> is blocked.</summary>
	private static void BeginCanisterBurst(Thing canister, out bool previousState) {
		previousState = _suppressActiveCanister;
		if (!GameManager.RunSimulation || !AreaClaimRegistry.HasProtectingClaims || !canister.IsAlive()) {
			return;
		}
		if (ShouldSuppressCanister(canister)) {
			_suppressActiveCanister = true;
		}
	}

	/// <summary>Restores <paramref name="previousState"/> after a canister burst completes or throws.</summary>
	private static Exception EndCanisterBurst(Exception ex, bool previousState) {
		_suppressActiveCanister = previousState;
		return ex;
	}

	/// <summary>Evaluates whether <paramref name="canister"/>'s burst should be suppressed under the configured claim policy.</summary>
	private static bool ShouldSuppressCanister(Thing canister) {
		ClaimPortableCanisterPolicy policy = AuthorisedPersonnelConfig.ClaimPortableCanisterPolicy;
		if (policy == ClaimPortableCanisterPolicy.AllowAll) {
			return false;
		}
		CanisterProvenance? provenance = ProvenanceByCanisterId.TryGetValue(canister.ReferenceId, out CanisterProvenance stored)
			? stored
			: null;
		Human handler = provenance.HasValue && ThingLifetime.TryFindAlive(provenance.Value.LastHandlerHumanId, out Human h)
			? h
			: null;
		if (AreaClaimRegistry.TryFindProtectingClaimAt(canister.Position, out ClaimMotherboard board)) {
			if (board.Status == AreaClaimStatus.Contested) {
				return false;
			}
			bool lastHandlerIsMember = handler.IsAlive() && board.IsClaimMember(handler);
			return CanisterProvenance.ShouldSuppressInPeacefulClaim(policy, provenance, board.ClaimId, lastHandlerIsMember);
		}
		// Bursting just outside a peaceful claim: suppress cross-border blast/cratering into
		// peaceful claims the handler is not a member of, while leaving outside targets untouched.
		return provenance.HasValue && AreaClaimRegistry.AnyPeacefulClaimBlocksExplosive(canister.Position, radius: 12f, handler);
	}
}
