// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Util;
using HarmonyLib;
using Objects.Electrical;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using TerrainSystem;
using UnityEngine;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Enforces active area claim protection against unauthorised single-variant and multi-variant
/// construction, client and server terrain mining/placement, while leaving device/door/locker
/// operation open.
/// </summary>
[HarmonyPatch]
internal static class AreaClaimProtectionPatches {
	/// <summary>Blocks unauthorised single-variant construction inside protecting area claims.</summary>
	[HarmonyPatch(typeof(Constructor), nameof(Constructor.Construct), typeof(Grid3), typeof(Quaternion), typeof(bool), typeof(ulong))]
	[HarmonyPrefix]
	private static bool Constructor_Construct_Prefix(
		Constructor __instance,
		Grid3 localPosition,
		Quaternion targetRotation,
		bool authoringMode,
		ulong steamId
	) => CanConstruct(__instance, __instance != null ? __instance.BuildStructure : null, in localPosition, targetRotation, authoringMode, steamId);

	/// <summary>Blocks unauthorised multi-variant construction inside protecting area claims.</summary>
	[HarmonyPatch(
		typeof(MultiConstructor),
		nameof(MultiConstructor.Construct),
		typeof(Grid3),
		typeof(Quaternion),
		typeof(int),
		typeof(Item),
		typeof(bool),
		typeof(ulong),
		typeof(int)
	)]
	[HarmonyPrefix]
	private static bool MultiConstructor_Construct_Prefix(
		MultiConstructor __instance,
		Grid3 localPosition,
		Quaternion targetRotation,
		int optionIndex,
		bool authoringMode,
		ulong steamId
	) {
		Structure prefab = __instance?.Constructables != null && optionIndex >= 0 && optionIndex < __instance.Constructables.Count
			? __instance.Constructables[optionIndex]
			: null;
		return CanConstruct(__instance, prefab, in localPosition, targetRotation, authoringMode, steamId);
	}

	/// <summary>Validates whether the builder holding <paramref name="kit"/> may construct <paramref name="prefab"/> at <paramref name="localPosition"/>.</summary>
	private static bool CanConstruct(
		Thing kit,
		Structure prefab,
		in Grid3 localPosition,
		Quaternion targetRotation,
		bool authoringMode,
		ulong steamId
	) {
		if ((authoringMode && WorldManager.IsCreative()) || !AreaClaimRegistry.HasProtectingClaims || !kit.IsAlive()) {
			return true;
		}
		Vector3 worldPos = GridController.World != null
			? GridController.World.LocalToWorld(localPosition)
			: localPosition.ToVector3();
		Human actor = ResolveBuilder(kit, steamId);
		return AreaClaimRegistry.CanConstructPrefab(prefab, worldPos, targetRotation, actor);
	}

	/// <summary>Resolves the <see cref="Human"/> building with <paramref name="kit"/> from its holder or network ID.</summary>
	private static Human ResolveBuilder(Thing kit, ulong steamId) {
		Human holder = kit.RootParentHuman;
		return holder.IsAlive() ? holder : ResolveHumanById(steamId);
	}

	/// <summary>Resolves a live <see cref="Human"/> from a Steam client ID or brain reference ID.</summary>
	internal static Human ResolveHumanById(ulong steamId) =>
		HeldItemValidation.TryResolveHumanByNetId(steamId, out Human human) ? human : null;

	/// <summary>Blocks unauthorised handheld mining drill terrain excavation inside protecting claims.</summary>
	[HarmonyPatch(typeof(MiningDrill), nameof(MiningDrill.OnUsePrimary))]
	[HarmonyPrefix]
	private static bool MiningDrill_OnUsePrimary_Prefix(MiningDrill __instance, Vector3 targetLocation, bool authoringMode) {
		if ((authoringMode && WorldManager.IsCreative()) || !AreaClaimRegistry.HasProtectingClaims || !__instance.IsAlive()) {
			return true;
		}
		Human actor = __instance.RootParentHuman;
		return AreaClaimRegistry.CanBuildOrMineAt(targetLocation, actor);
	}

	/// <summary>Blocks unauthorised server-side voxel mining inside protecting claims.</summary>
	[HarmonyPatch(typeof(OnServer), nameof(OnServer.MineAsteroid), typeof(long), typeof(Vector3), typeof(float), typeof(long))]
	[HarmonyPrefix]
	private static bool OnServer_MineAsteroid_Prefix(long parentBrainNetId, Vector3 worldVoxelPosition) {
		if (!AreaClaimRegistry.HasProtectingClaims) {
			return true;
		}
		Human actor = Thing.Find<Human>(parentBrainNetId);
		return AreaClaimRegistry.CanBuildOrMineAt(worldVoxelPosition, actor);
	}

	/// <summary>Blocks unauthorised server-side voxel terrain placement inside protecting claims.</summary>
	[HarmonyPatch(typeof(OnServer), nameof(OnServer.PlaceVoxelAtWorldPosition), typeof(long), typeof(Vector3), typeof(VoxelNodeType))]
	[HarmonyPrefix]
	private static bool OnServer_PlaceVoxelAtWorldPosition_Prefix(long toolReferenceId, Vector3 worldPosition) {
		if (!AreaClaimRegistry.HasProtectingClaims) {
			return true;
		}
		Human actor = Thing.Find(toolReferenceId)?.RootParentHuman;
		return AreaClaimRegistry.CanBuildOrMineAt(worldPosition, actor);
	}

	/// <summary>Finds every concrete override of <paramref name="methodName"/> declared on <see cref="Structure"/> or its vanilla subclasses.</summary>
	internal static IEnumerable<MethodBase> FindStructureOverrides(string methodName, Type[] parameterTypes) =>
		HarmonyOverrideFinder.FindConcreteOverrides<Structure>(methodName, parameterTypes);
}

/// <summary>
/// Intercepts <c>AttackWith</c> across <see cref="Structure"/> and every vanilla subclass override
/// (such as <c>Cable</c> welder-burning and <c>Device</c> dismantling) to block unauthorised tool
/// modifications inside protecting claims.
/// </summary>
[HarmonyPatch]
internal static class AreaClaimStructureAttackPatches {
	/// <summary>Targets <see cref="Structure.AttackWith"/> and every concrete subclass override.</summary>
	[HarmonyTargetMethods]
	private static IEnumerable<MethodBase> TargetMethods() =>
		AreaClaimProtectionPatches.FindStructureOverrides(nameof(Structure.AttackWith), new[] { typeof(Attack), typeof(bool) });

	/// <summary>Blocks unauthorised construction or dismantling tool actions on claimed structures.</summary>
	[HarmonyPrefix]
	private static bool Prefix(Structure __instance, Attack attack, ref Thing.DelayedActionInstance __result) =>
		TryGuardStructureAttack(__instance, in attack, ref __result);

	/// <summary>Evaluates whether <paramref name="attack"/> is permitted against <paramref name="structure"/>.</summary>
	private static bool TryGuardStructureAttack(
		Structure structure,
		in Attack attack,
		ref Thing.DelayedActionInstance result
	) {
		if (!AreaClaimRegistry.HasProtectingClaims || !structure.IsAlive() || !IsProtectedTool(attack.SourceItem)) {
			return true;
		}
		Human attacker = attack.ActiveHand?.Parent as Human ?? attack.SourceItem?.RootParentHuman;
		bool allowed = structure is ClaimFlag flag
			? AreaClaimRegistry.CanModifyClaimFlag(flag, attacker)
			: AreaClaimRegistry.CanModifyStructure(structure, attacker);
		if (allowed) {
			return true;
		}
		result = new Thing.DelayedActionInstance().Fail("Claimed area");
		return false;
	}

	/// <summary>Returns <c>true</c> for tools and kits capable of dismantling or altering structures.</summary>
	private static bool IsProtectedTool(DynamicThing sourceItem) {
		if (sourceItem == null || sourceItem is AccessCard or Tablet or Labeller) {
			return false;
		}
		return sourceItem is Tool or Constructor or MultiConstructor or IConstructionKit;
	}
}

/// <summary>
/// Provides immediate red cursor placement feedback across <see cref="Structure"/> and subclass
/// <c>CanConstruct</c> overrides when aiming inside a claim the local player cannot build in.
/// </summary>
[HarmonyPatch]
internal static class AreaClaimCanConstructPatches {
	/// <summary>Targets <see cref="Structure.CanConstruct"/> and every concrete subclass override.</summary>
	[HarmonyTargetMethods]
	private static IEnumerable<MethodBase> TargetMethods() =>
		AreaClaimProtectionPatches.FindStructureOverrides(nameof(Structure.CanConstruct), Type.EmptyTypes);

	/// <summary>Flags the local construction cursor as invalid when aimed inside a claim the player cannot build in.</summary>
	[HarmonyPostfix]
	private static void Postfix(Structure __instance, ref CanConstructInfo __result) {
		if (!__result.CanConstruct || !AreaClaimRegistry.HasProtectingClaims || __instance != InventoryManager.ConstructionCursor) {
			return;
		}
		if (!AreaClaimRegistry.CanModifyStructure(__instance, Human.LocalHuman)) {
			__result = CanConstructInfo.InvalidPlacement("Claimed area");
		}
	}
}

/// <summary>
/// Closes vanilla network bypasses that create, mutate, or delete claimed structures outside
/// <c>Construct</c> and <c>AttackWith</c>, including <see cref="ConstructionCreationMessage"/>,
/// <see cref="DestroyThingRequest"/>, and raw <see cref="ThingRenameMessage"/> packets targeting
/// active <see cref="ClaimFlag"/>s.
/// </summary>
[HarmonyPatch]
internal static class AreaClaimVanillaMessagePatches {
	/// <summary>Blocks unauthorised vanilla construction-creation packets targeting a claimed position.</summary>
	[HarmonyPatch(typeof(ConstructionCreationMessage), nameof(ConstructionCreationMessage.Process))]
	[HarmonyPrefix]
	private static bool ConstructionCreationMessage_Process_Prefix(ConstructionCreationMessage __instance) {
		if (__instance == null || !GameManager.RunSimulation || !AreaClaimRegistry.HasProtectingClaims) {
			return true;
		}
		Human actor = AreaClaimProtectionPatches.ResolveHumanById(__instance.OwnerClientId);
		return AreaClaimRegistry.CanBuildOrMineAt(__instance.WorldPosition, actor);
	}

	/// <summary>Blocks unauthorised vanilla structure destruction requests and non-creative Authoring Tool deletes.</summary>
	[HarmonyPatch(typeof(DestroyThingRequest), nameof(DestroyThingRequest.Process))]
	[HarmonyPrefix]
	private static bool DestroyThingRequest_Process_Prefix(DestroyThingRequest __instance) {
		if (__instance == null || !GameManager.RunSimulation) {
			return true;
		}
		if (!ThingLifetime.TryFindAlive(__instance.ThingId, out Structure structure)) {
			return true;
		}
		Thing source = Thing.Find<Thing>(__instance.SourceItemId);
		if (source is AuthoringTool) {
			return WorldManager.IsCreative();
		}
		if (!AreaClaimRegistry.HasProtectingClaims) {
			return true;
		}
		Human actor = source?.RootParentHuman;
		return structure is ClaimFlag flag
			? AreaClaimRegistry.CanModifyClaimFlag(flag, actor)
			: AreaClaimRegistry.CanModifyStructure(structure, actor);
	}

	/// <summary>Rejects raw vanilla rename packets targeting assigned or claimed <see cref="ClaimFlag"/> structures.</summary>
	[HarmonyPatch(typeof(ThingRenameMessage), nameof(ThingRenameMessage.Process))]
	[HarmonyPrefix]
	private static bool ThingRenameMessage_Process_Prefix(ThingRenameMessage __instance) {
		if (__instance == null || !GameManager.RunSimulation) {
			return true;
		}
		if (!ThingLifetime.TryFindAlive(__instance.ThingId, out ClaimFlag flag)) {
			return true;
		}
		return flag.ClaimId <= 0 && !AreaClaimRegistry.TryFindProtectingClaimAt(flag.Position, out _);
	}
}

/// <summary>
/// Blocks automated mining equipment (<see cref="HorizontalQuarry"/> and <see cref="RobotMining"/>)
/// from tunnelling into or stripping ore veins inside protecting claims they do not belong to.
/// </summary>
[HarmonyPatch]
internal static class AreaClaimAutomatedMiningPatches {
	/// <summary>Prevents a <see cref="HorizontalQuarry"/> outside a claim from mining terrain inside it.</summary>
	[HarmonyPatch(typeof(HorizontalQuarry), nameof(HorizontalQuarry.MineVoxelTerrain), typeof(Vector3), typeof(float))]
	[HarmonyPrefix]
	private static bool HorizontalQuarry_MineVoxelTerrain_Prefix(HorizontalQuarry __instance, Vector3 worldVoxelPosition) {
		if (!GameManager.RunSimulation || !AreaClaimRegistry.HasProtectingClaims || !__instance.IsAlive()) {
			return true;
		}
		if (!AreaClaimRegistry.TryFindProtectingClaimAt(worldVoxelPosition, out ClaimMotherboard targetClaim)) {
			return true;
		}
		return AreaClaimRegistry.TryFindProtectingClaimAt(__instance.Position, out ClaimMotherboard quarryClaim)
			&& quarryClaim == targetClaim;
	}

	/// <summary>Prevents an outsider's <see cref="RobotMining"/> unit from stripping ore veins inside a protecting claim.</summary>
	[HarmonyPatch(
		typeof(Vein),
		nameof(Vein.TryMineServer),
		new[] { typeof(Vector3Int), typeof(Ore), typeof(Vector3) },
		new[] { ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal }
	)]
	[HarmonyPrefix]
	private static bool Vein_TryMineServer_Prefix(Vein __instance, Vector3Int minedPosition, out Ore createdOre, ref bool __result) {
		createdOre = null;
		if (!GameManager.RunSimulation || !AreaClaimRegistry.HasProtectingClaims || __instance == null) {
			return true;
		}
		if (CanRobotMineVein(__instance, in minedPosition)) {
			return true;
		}
		__result = false;
		return false;
	}

	/// <summary>Returns <c>true</c> if the ore node is unclaimed or targeted by a mining robot owned by an authorised member.</summary>
	private static bool CanRobotMineVein(Vein vein, in Vector3Int minedPosition) {
		Vector3 worldPos = new(minedPosition.x, minedPosition.y, minedPosition.z);
		if (!AreaClaimRegistry.TryFindProtectingClaimAt(worldPos, out _)) {
			return true;
		}
		if (!TryFindMiningRobot(vein, in minedPosition, out RobotMining robot)) {
			return true;
		}
		Human owner = AreaClaimProtectionPatches.ResolveHumanById(robot.OwnerClientId);
		return AreaClaimRegistry.CanBuildOrMineAt(worldPos, owner);
	}

	/// <summary>Finds the active <see cref="RobotMining"/> currently targeting <paramref name="vein"/> at <paramref name="minedPosition"/>.</summary>
	private static bool TryFindMiningRobot(Vein vein, in Vector3Int minedPosition, out RobotMining match) {
		List<RobotMining> robots = RobotMining.AllRobots;
		for (int i = 0; i < robots.Count; i++) {
			RobotMining robot = robots[i];
			if (!robot.IsAlive() || !robot.TargetMinable.HasValue) {
				continue;
			}
			TargetMinableData target = robot.TargetMinable.Value;
			if (target.Vein == vein && target.Vein.GetMinableWorldPosition(target.MinableIndex).FloorToInt() == minedPosition) {
				match = robot;
				return true;
			}
		}
		match = null;
		return false;
	}
}
