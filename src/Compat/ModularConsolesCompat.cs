// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using AuthorisedPersonnel.Items;
using HarmonyLib;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Compat;

/// <summary>
/// Optional soft integration with <c>ModularConsoleReloaded</c>'s <c>StructureConsoleCardReader</c>.
/// When a valid, non-expired <see cref="AccessCardMkII"/> is inserted into the card reader slot,
/// <c>Setting</c> reports the card's six-digit ID (<c>0..999999</c>) and <c>Mode</c> reports its
/// expiry day (<c>0</c> if permanent), matching <see cref="AccessCardMkII"/> and <c>SecurityPrinter</c>.
/// Expired cards report <c>0</c> on both. Vanilla colour cards continue to work unchanged.
/// </summary>
internal static class ModularConsolesCompat {
	private const string CardReaderTypeName = "modularconsolemod.StructureConsoleCardReader";

	private static readonly SoftTypeProbe ReaderProbe = new(CardReaderTypeName);
	private static bool _patched;

	/// <summary>Attempts to patch <c>StructureConsoleCardReader</c> if Modular Consoles Reloaded is loaded.</summary>
	public static void TryPatch(Harmony harmony) {
		if (_patched || harmony == null) {
			return;
		}

		if (!ReaderProbe.TryGetType(out Type readerType)) {
			return;
		}

		try {
			MethodInfo getLogicValue = AccessTools.Method(readerType, "GetLogicValue", new[] { typeof(LogicType) });
			if (getLogicValue == null) {
				AuthorisedPersonnelPlugin.Log?.LogWarning("ModularConsoleReloaded StructureConsoleCardReader.GetLogicValue not found; skipping compat patch.");
				return;
			}

			if (!SoftModCompat.TryPatch(
				harmony,
				typeof(ModularConsolesCompat),
				getLogicValue,
				prefix: nameof(GetLogicValue_Prefix),
				logWarning: msg => AuthorisedPersonnelPlugin.Log?.LogWarning(msg)
			)) {
				return;
			}

			MethodInfo canLogicRead = AccessTools.Method(readerType, "CanLogicRead", new[] { typeof(LogicType) });
			if (canLogicRead != null) {
				SoftModCompat.TryPatch(
					harmony,
					typeof(ModularConsolesCompat),
					canLogicRead,
					prefix: nameof(CanLogicRead_Prefix),
					logWarning: msg => AuthorisedPersonnelPlugin.Log?.LogWarning(msg)
				);
			}

			_patched = true;
			AuthorisedPersonnelPlugin.Log?.LogInfo("Integrated AuthorisedPersonnel MkII Access Cards with ModularConsoleReloaded Card Reader.");
		} catch (Exception ex) {
			AuthorisedPersonnelPlugin.Log?.LogWarning($"Failed to patch ModularConsoleReloaded compat: {ex.Message}");
		}
	}

	/// <summary>Resets patch state on plugin shutdown so a subsequent reload can re-attach cleanly.</summary>
	public static void Reset() {
		_patched = false;
		ReaderProbe.Dispose();
	}

	/// <summary>Advertises <c>Mode</c> (expiry day) alongside <c>Setting</c> (6-digit ID) on the Card Reader.</summary>
	private static bool CanLogicRead_Prefix(LogicUnitBase __instance, LogicType logicType, ref bool __result) {
		if (logicType == LogicType.Mode && __instance.IsAlive()) {
			__result = true;
			return false;
		}
		return true;
	}

	/// <summary>Outputs a valid, non-expired MkII card's six-digit ID on <c>Setting</c> and expiry day on <c>Mode</c> (or <c>0</c> when expired).</summary>
	private static bool GetLogicValue_Prefix(LogicUnitBase __instance, LogicType logicType, ref double __result) {
		if ((logicType != LogicType.Setting && logicType != LogicType.Mode)
			|| !__instance.IsAlive()
			|| __instance.Slots == null
			|| __instance.Slots.Count == 0) {
			return true;
		}

		AccessCard occupant = __instance.Slots[0]?.Get<AccessCard>();
		if (occupant is not AccessCardMkII mkII || !mkII.IsAlive()) {
			return true;
		}

		bool valid = !mkII.IsExpired((int)WorldManager.DaysPast) && mkII.CardCode.IsValid;
		if (logicType == LogicType.Setting) {
			int value = valid ? mkII.CardCode.Value : 0;
			__instance.Setting = value;
			__result = value;
			return false;
		}

		__result = valid ? mkII.ExpiryDay : 0;
		return false;
	}
}
