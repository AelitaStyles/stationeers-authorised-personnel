// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Weapons;
using HarmonyLib;
using LaunchPadBooster.Utils;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Tracks execution and ownership of deliberate player explosive weapons and charges
/// (<see cref="ItemExplosive"/>, <see cref="Dynamite"/>, and <see cref="Grenade"/>) so
/// <see cref="AreaClaimExplosionDamagePatches"/> blocks outsider explosive griefing in
/// peaceful claims while allowing claim members to use their own explosives, leaving storms,
/// fires, and unsecured machinery explosions unblocked, and allowing all explosives in Contested claims.
/// </summary>
[HarmonyPatch]
internal static class AreaClaimPlayerExplosiveScopePatches {
	private static readonly Dictionary<long, long> ExplosiveActorHumanIds = new();

	/// <summary>Clears all tracked explosive-to-actor mappings on world teardown.</summary>
	internal static void ClearTracking() => ExplosiveActorHumanIds.Clear();

	/// <summary>Removes tracking state when an explosive <see cref="Thing"/> is deregistered.</summary>
	internal static void ForgetThing(long referenceId) => ExplosiveActorHumanIds.Remove(referenceId);

	/// <summary>Records <paramref name="actor"/> as the most recent handler or trigger of <paramref name="explosive"/>.</summary>
	internal static void RecordExplosiveActor(Thing explosive, Human actor) {
		if (explosive.IsAlive() && actor.IsAlive()) {
			ExplosiveActorHumanIds[explosive.ReferenceId] = actor.ReferenceId;
		}
	}

	/// <summary>Resolves the <see cref="Human"/> associated with the tracked explosive nearest <paramref name="explosionPos"/>.</summary>
	internal static Human ResolveExplosiveActorAt(Vector3 explosionPos) {
		long matchedExplosiveId = 0L;
		long matchedHumanId = 0L;
		float bestDistSq = 1f;
		List<long> stale = null;

		foreach (KeyValuePair<long, long> kvp in ExplosiveActorHumanIds) {
			if (!ThingLifetime.TryFindAlive(kvp.Key, out Thing explosive)) {
				stale ??= new List<long>();
				stale.Add(kvp.Key);
				continue;
			}
			float distSq = (explosive.Position - explosionPos).sqrMagnitude;
			if (distSq <= bestDistSq) {
				bestDistSq = distSq;
				matchedExplosiveId = kvp.Key;
				matchedHumanId = kvp.Value;
			}
		}

		if (stale != null) {
			for (int i = 0; i < stale.Count; i++) {
				ExplosiveActorHumanIds.Remove(stale[i]);
			}
		}
		if (matchedExplosiveId == 0L) {
			return null;
		}
		return ThingLifetime.TryFindAlive(matchedHumanId, out Human actor) ? actor : null;
	}

	/// <summary>Resolves the detonation entry points and state-machine <c>MoveNext</c> methods of player explosives.</summary>
	[HarmonyTargetMethods]
	private static IEnumerable<MethodBase> TargetMethods() {
		MethodInfo destroy = AccessTools.Method(typeof(ItemExplosive), nameof(ItemExplosive.OnDestroy));
		if (destroy != null) {
			yield return destroy;
		}
		MethodInfo countdownMoveNext = ReflectionUtils.AsyncMethod(() => ((ItemExplosive)null).ExplosionCountdown(0f, default));
		if (countdownMoveNext != null) {
			yield return countdownMoveNext;
		}
		MethodInfo dynamiteMoveNext = AccessTools.EnumeratorMoveNext(
			AccessTools.Method(typeof(Dynamite), nameof(Dynamite.DynamiteOperation))
		);
		if (dynamiteMoveNext != null) {
			yield return dynamiteMoveNext;
		}
		MethodInfo grenadeMoveNext = AccessTools.EnumeratorMoveNext(
			AccessTools.Method(typeof(Grenade), nameof(Grenade.GrenadeOperation))
		);
		if (grenadeMoveNext != null) {
			yield return grenadeMoveNext;
		}
	}

	/// <summary>Enters a thread-local player-explosive scope before detonation logic runs.</summary>
	[HarmonyPrefix]
	private static void Prefix() => AreaClaimExplosionDamagePatches.EnterPlayerExplosive();

	/// <summary>Exits the thread-local player-explosive scope even if detonation throws.</summary>
	[HarmonyFinalizer]
	private static Exception Finalizer(Exception __exception) {
		AreaClaimExplosionDamagePatches.ExitPlayerExplosive();
		return __exception;
	}
}

/// <summary>
/// Records which <see cref="Human"/> last held, armed, or remotely triggered an explosive item so
/// claim members retain permission to use explosives inside their own peaceful claims.
/// </summary>
[HarmonyPatch]
internal static class AreaClaimExplosiveOwnershipPatches {
	/// <summary>Tracks ownership when a player picks up or stows an explosive item.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnChildEnterInventory))]
	[HarmonyPrefix]
	private static void Thing_OnChildEnterInventory_Prefix(Thing __instance, DynamicThing newChild) {
		if (!GameManager.RunSimulation || newChild is not (ItemExplosive or Dynamite or Grenade)) {
			return;
		}
		Human holder = __instance as Human ?? __instance?.RootParentHuman;
		AreaClaimPlayerExplosiveScopePatches.RecordExplosiveActor(newChild, holder);
	}

	/// <summary>Tracks ownership when a remote detonator or direct trigger starts an explosive countdown.</summary>
	[HarmonyPatch(typeof(ItemExplosive), nameof(ItemExplosive.TriggerExplosionCountdown))]
	[HarmonyPrefix]
	private static void ItemExplosive_TriggerExplosionCountdown_Prefix(ItemExplosive __instance) {
		if (!GameManager.RunSimulation || !__instance.IsAlive()) {
			return;
		}
		Human actor = __instance.LinkedDevice?.RootParentHuman ?? __instance.RootParentHuman;
		AreaClaimPlayerExplosiveScopePatches.RecordExplosiveActor(__instance, actor);
	}

	/// <summary>Tracks ownership when a player interacts directly with a placed explosive charge.</summary>
	[HarmonyPatch(typeof(ItemExplosive), nameof(ItemExplosive.InteractWith))]
	[HarmonyPrefix]
	private static void ItemExplosive_InteractWith_Prefix(ItemExplosive __instance, Interaction interaction, bool doAction) {
		if (doAction && GameManager.RunSimulation && __instance.IsAlive()) {
			RecordFromInteraction(__instance, in interaction);
		}
	}

	/// <summary>Resolves the interacting <see cref="Human"/> and records them on <paramref name="explosive"/>.</summary>
	private static void RecordFromInteraction(ItemExplosive explosive, in Interaction interaction) {
		Human actor = interaction.SourceThing as Human ?? interaction.SourceThing?.RootParentHuman;
		AreaClaimPlayerExplosiveScopePatches.RecordExplosiveActor(explosive, actor);
	}

	/// <summary>Tracks ownership when a player lights a stick of dynamite.</summary>
	[HarmonyPatch(typeof(Dynamite), nameof(Dynamite.OnUseSecondary))]
	[HarmonyPrefix]
	private static void Dynamite_OnUseSecondary_Prefix(Dynamite __instance, bool doAction) {
		if (doAction && GameManager.RunSimulation && __instance.IsAlive()) {
			AreaClaimPlayerExplosiveScopePatches.RecordExplosiveActor(__instance, __instance.RootParentHuman);
		}
	}

	/// <summary>Tracks ownership when a player pulls the pin on a grenade.</summary>
	[HarmonyPatch(typeof(Grenade), nameof(Grenade.OnUseSecondary))]
	[HarmonyPrefix]
	private static void Grenade_OnUseSecondary_Prefix(Grenade __instance, bool doAction) {
		if (doAction && GameManager.RunSimulation && __instance.IsAlive()) {
			AreaClaimPlayerExplosiveScopePatches.RecordExplosiveActor(__instance, __instance.RootParentHuman);
		}
	}
}

/// <summary>
/// Shields peaceful claims (<see cref="AreaClaimStatus.Active"/> and <see cref="AreaClaimStatus.GracePeriod"/>)
/// from unauthorised player explosive weapons and charges while allowing claim members to use their
/// own explosives, leaving normal gameplay and environmental destruction (storms, fires, atmospheric
/// overpressure, and unsecured machinery/furnace/tank explosions) unblocked, and leaving
/// <see cref="AreaClaimStatus.Contested"/> claims fully vulnerable to explosives.
/// </summary>
[HarmonyPatch]
internal static class AreaClaimExplosionDamagePatches {
	[ThreadStatic]
	private static int _playerExplosiveDepth;

	[ThreadStatic]
	private static Human _activeExplosiveActor;

	/// <summary>Increments the nested player-explosive scope depth on the current thread.</summary>
	internal static void EnterPlayerExplosive() => _playerExplosiveDepth++;

	/// <summary>Decrements the nested player-explosive scope depth on the current thread.</summary>
	internal static void ExitPlayerExplosive() {
		if (_playerExplosiveDepth > 0) {
			_playerExplosiveDepth--;
		}
	}

	/// <summary>Suppresses terrain cratering when an outsider explosive or suppressed canister intersects a peaceful claim.</summary>
	[HarmonyPatch(typeof(Explosion), nameof(Explosion.Explode))]
	[HarmonyPrefix]
	private static void Explosion_Explode_Prefix(Vector3 pos, float radius, ref bool mineTerrain, out Human __state) {
		__state = _activeExplosiveActor;
		if (!GameManager.RunSimulation) {
			return;
		}
		if (AreaClaimPortableCanisterPatches.IsCanisterSuppressed) {
			_activeExplosiveActor = null;
			if (mineTerrain && AreaClaimRegistry.AnyPeacefulClaimBlocksExplosive(pos, radius, actor: null)) {
				mineTerrain = false;
			}
			return;
		}
		if (_playerExplosiveDepth <= 0) {
			return;
		}
		Human actor = AreaClaimPlayerExplosiveScopePatches.ResolveExplosiveActorAt(pos);
		_activeExplosiveActor = actor;
		if (mineTerrain && AreaClaimRegistry.AnyPeacefulClaimBlocksExplosive(pos, radius, actor)) {
			mineTerrain = false;
		}
	}

	/// <summary>Restores the outer explosive actor context after <see cref="Explosion.Explode"/> finishes.</summary>
	[HarmonyPatch(typeof(Explosion), nameof(Explosion.Explode))]
	[HarmonyFinalizer]
	private static Exception Explosion_Explode_Finalizer(Exception __exception, Human __state) {
		_activeExplosiveActor = __state;
		return __exception;
	}

	/// <summary>Blocks explosive damage to individual <see cref="Thing"/> targets inside peaceful claims when unauthorised.</summary>
	[HarmonyPatch(typeof(Explosion), nameof(Explosion.DamageThing))]
	[HarmonyPrefix]
	private static bool Explosion_DamageThing_Prefix(Thing thing) {
		if (!GameManager.RunSimulation || thing == null) {
			return true;
		}
		if (AreaClaimPortableCanisterPatches.IsCanisterSuppressed) {
			return !AreaClaimRegistry.IsPeacefullyProtected(thing.Position);
		}
		if (_playerExplosiveDepth <= 0) {
			return true;
		}
		return AreaClaimRegistry.CanExplosiveDamageAt(thing.Position, _activeExplosiveActor);
	}
}
