// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Printer;
using HarmonyLib;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Persistence;

/// <summary>
/// Persists MkII device locks and Security Printer card configs inside vanilla
/// <see cref="ThingSaveData.States"/> via <see cref="ThingStateStore{T}"/>.
/// </summary>
[HarmonyPatch]
internal static class AuthorisedPersonnelSavePatches {
	/// <summary>Serialises active MkII device locks and Security Printer configs into <see cref="ThingSaveData.States"/>.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.InitialiseSaveData))]
	[HarmonyPostfix]
	private static void Thing_InitialiseSaveData_Postfix(Thing __instance, ref ThingSaveData savedData) {
		if (!__instance.IsAlive() || savedData == null || __instance.IsCursor || __instance.ReferenceId <= 0) {
			return;
		}

		if (DeviceLockRegistry.SupportsMkIIRule(__instance)) {
			DeviceLockRegistry.Store.WriteToSaveData(__instance.ReferenceId, savedData);
		}

		if (__instance is SecurityPrinter) {
			SecurityPrinterConfigStore.Store.WriteToSaveData(__instance.ReferenceId, savedData);
		}
	}

	/// <summary>Restores MkII device locks and Security Printer configs from <see cref="ThingSaveData.States"/> on world load.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.DeserializeSave))]
	[HarmonyPostfix]
	private static void Thing_DeserializeSave_Postfix(Thing __instance, ThingSaveData saveData) {
		if (!__instance.IsAlive() || saveData == null || __instance.ReferenceId <= 0) {
			return;
		}

		if (DeviceLockRegistry.SupportsMkIIRule(__instance)) {
			DeviceLockRegistry.Store.ReadFromSaveData(__instance.ReferenceId, saveData);
		}

		if (__instance is SecurityPrinter) {
			SecurityPrinterConfigStore.Store.ReadFromSaveData(__instance.ReferenceId, saveData);
		}
	}
}
