// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Bureaucracy.Access;
using Bureaucracy.Printer;
using HarmonyLib;
using Stationeers.ModKit;

namespace Bureaucracy.Patches;

/// <summary>
/// Integrates Bureaucracy's dual-code MkII locks into vanilla <see cref="Thing.IsAuthorized"/>
/// and protects MkII-locked devices from unauthorised vanilla <see cref="AccessController"/> edits.
/// </summary>
[HarmonyPatch]
internal static class AccessAuthorizationPatches {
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

	[HarmonyPatch(typeof(AccessController), nameof(AccessController.OnTabletScanned))]
	[HarmonyPrefix]
	private static bool AccessController_OnTabletScanned_Prefix(AccessController __instance, Thing thing) {
		if (!thing.IsAlive() || !DeviceLockRegistry.HasMkIILock(thing)) {
			return true;
		}

		Human holder = __instance?.Tablet?.RootParentHuman;
		return DeviceLockRegistry.CanAdminister(thing, holder);
	}

	[HarmonyPatch(typeof(AccessChangeFromClient), nameof(AccessChangeFromClient.Process))]
	[HarmonyPrefix]
	private static bool AccessChangeFromClient_Process_Prefix(AccessChangeFromClient __instance, long hostId) {
		if (__instance == null) {
			return true;
		}

		Thing target = Thing.Find<Thing>(__instance.ThingId);
		if (!target.IsAlive() || !DeviceLockRegistry.HasMkIILock(target)) {
			return true;
		}

		Human sender = Client.Find(hostId)?.RegisteredHuman;
		return DeviceLockRegistry.CanAdminister(target, sender);
	}

	[HarmonyPatch(typeof(Thing), nameof(Thing.OnDeregistered))]
	[HarmonyPostfix]
	private static void Thing_OnDeregistered_Postfix(Thing __instance) {
		if (__instance == null || __instance.ReferenceId <= 0) {
			return;
		}
		DeviceLockRegistry.Remove(__instance.ReferenceId);
		SecurityPrinterConfigStore.Remove(__instance.ReferenceId);
	}
}
