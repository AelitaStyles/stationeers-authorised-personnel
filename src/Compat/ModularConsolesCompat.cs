// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Bureaucracy.Items;
using HarmonyLib;
using Stationeers.ModKit;

namespace Bureaucracy.Compat;

/// <summary>
/// Optional soft integration with <c>ModularConsoleReloaded</c>'s <c>StructureConsoleCardReader</c>.
/// When a valid, non-expired <see cref="AccessCardMkII"/> is inserted into the card reader slot,
/// its <c>Setting</c> logic output reports the card's six-digit ID (<c>0..999999</c>), or <c>0</c> if expired.
/// Vanilla colour cards continue to work unchanged.
/// </summary>
internal static class ModularConsolesCompat {
	private const string CardReaderTypeName = "modularconsolemod.StructureConsoleCardReader";

	private static bool _patched;

	/// <summary>Attempts to patch <c>StructureConsoleCardReader.GetLogicValue</c> if Modular Consoles Reloaded is loaded.</summary>
	public static void TryPatch(Harmony harmony) {
		if (_patched || harmony == null) {
			return;
		}

		if (!SoftModCompat.TryFindType(CardReaderTypeName, out Type readerType)) {
			return;
		}

		try {
			MethodInfo getLogicValue = AccessTools.Method(readerType, "GetLogicValue", new[] { typeof(LogicType) });
			if (getLogicValue == null) {
				BureaucracyPlugin.Log?.LogWarning("ModularConsoleReloaded StructureConsoleCardReader.GetLogicValue not found; skipping compat patch.");
				return;
			}

			if (!SoftModCompat.TryPatch(
				harmony,
				typeof(ModularConsolesCompat),
				getLogicValue,
				prefix: nameof(GetLogicValue_Prefix),
				logWarning: msg => BureaucracyPlugin.Log?.LogWarning(msg)
			)) {
				return;
			}

			_patched = true;
			BureaucracyPlugin.Log?.LogInfo("Integrated Bureaucracy MkII Access Cards with ModularConsoleReloaded Card Reader.");
		} catch (Exception ex) {
			BureaucracyPlugin.Log?.LogWarning($"Failed to patch ModularConsoleReloaded compat: {ex.Message}");
		}
	}

	private static bool GetLogicValue_Prefix(LogicUnitBase __instance, LogicType logicType, ref double __result) {
		if (logicType != LogicType.Setting || __instance == null || __instance.Slots == null || __instance.Slots.Count == 0) {
			return true;
		}

		AccessCard occupant = __instance.Slots[0]?.Get<AccessCard>();
		if (occupant is not AccessCardMkII mkII) {
			return true;
		}

		int value = 0;
		if (!mkII.IsExpired((int)WorldManager.DaysPast) && mkII.CardCode.IsValid) {
			value = mkII.CardCode.Value;
		}

		__instance.Setting = value;
		__result = value;
		return false;
	}
}
