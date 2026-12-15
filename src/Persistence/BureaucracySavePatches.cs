// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Globalization;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Bureaucracy.Access;
using Bureaucracy.Printer;
using HarmonyLib;
using Stationeers.ModKit;

namespace Bureaucracy.Persistence;

/// <summary>
/// Persists MkII device locks and Security Printer card configs directly inside vanilla
/// <see cref="ThingSaveData.States"/> via <see cref="ThingStatePersistence"/> (zero sidecars;
/// travels inside <c>world.xml</c> / <c>.save</c> archives and is safely ignored if unloaded).
/// </summary>
[HarmonyPatch]
internal static class BureaucracySavePatches {
	private const string DeviceLockPrefix = "Bureaucracy.DeviceLock:";
	private const string PrinterConfigPrefix = "Bureaucracy.PrinterConfig:";

	[HarmonyPatch(typeof(Thing), nameof(Thing.InitialiseSaveData))]
	[HarmonyPostfix]
	private static void Thing_InitialiseSaveData_Postfix(Thing __instance, ref ThingSaveData savedData) {
		if (__instance == null || savedData == null || __instance.IsCursor || __instance.ReferenceId <= 0) {
			return;
		}

		if (__instance.HasAccessState) {
			DeviceAccessRule rule = DeviceLockRegistry.GetRule(__instance.ReferenceId);
			if (rule.HasLock) {
				string payload = $"{rule.AdminMask.Pattern}|{rule.UserMask.Pattern}";
				ThingStatePersistence.Write(savedData, DeviceLockPrefix, payload);
			} else {
				ThingStatePersistence.Remove(savedData, DeviceLockPrefix);
			}
		}

		if (__instance is SecurityPrinter) {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(__instance.ReferenceId);
			if (!cfg.Equals(SecurityPrinterCardConfig.Default)) {
				string payload = string.Format(
					CultureInfo.InvariantCulture,
					"{0}|{1}|{2}",
					cfg.Code.Value,
					cfg.ExpiryDay,
					cfg.AutoIncrementBadge ? 1 : 0
				);
				ThingStatePersistence.Write(savedData, PrinterConfigPrefix, payload);
			} else {
				ThingStatePersistence.Remove(savedData, PrinterConfigPrefix);
			}
		}
	}

	[HarmonyPatch(typeof(Thing), nameof(Thing.DeserializeSave))]
	[HarmonyPostfix]
	private static void Thing_DeserializeSave_Postfix(Thing __instance, ThingSaveData saveData) {
		if (__instance == null || saveData == null || __instance.ReferenceId <= 0) {
			return;
		}

		if (__instance.HasAccessState && ThingStatePersistence.TryRead(saveData, DeviceLockPrefix, out string lockPayload)) {
			string[] parts = lockPayload.Split('|');
			string adminStr = parts.Length > 0 ? parts[0] : string.Empty;
			string userStr = parts.Length > 1 ? parts[1] : string.Empty;
			AccessMask.TryParse(adminStr, out AccessMask admin);
			AccessMask.TryParse(userStr, out AccessMask user);
			DeviceAccessRule rule = new(admin, user);
			if (rule.HasLock) {
				DeviceLockRegistry.SetRuleInternal(__instance.ReferenceId, rule);
			}
		}

		if (__instance is SecurityPrinter && ThingStatePersistence.TryRead(saveData, PrinterConfigPrefix, out string printerPayload)) {
			string[] parts = printerPayload.Split('|');
			if (parts.Length >= 2
				&& int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int codeVal)
				&& int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int expiryDay)) {
				bool autoInc = parts.Length >= 3 && parts[2] == "1";
				SecurityPrinterConfigStore.SetInternal(__instance.ReferenceId, new SecurityPrinterCardConfig {
					Code = new AccessCode(codeVal),
					ExpiryDay = expiryDay,
					AutoIncrementBadge = autoInc
				});
			}
		}
	}
}
