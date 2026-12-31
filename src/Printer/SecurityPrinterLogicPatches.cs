// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Printer;

/// <summary>
/// Harmony patches exposing <see cref="SecurityPrinter"/> MkII card code (<c>Setting</c>)
/// and expiry day (<c>Mode</c>) to IC10 logic, with throttled main-thread multiplayer sync.
/// </summary>
[HarmonyPatch]
internal static class SecurityPrinterLogicPatches {
	private const float MinLogicSyncIntervalSeconds = 0.5f;

	private static readonly MainThreadFlushQueue<long> PendingSyncPrinters = new(MinLogicSyncIntervalSeconds);

	/// <summary>
	/// Flushes queued IC10 printer config updates to multiplayer clients on the Unity main thread.
	/// </summary>
	public static void FlushPendingSyncs() {
		if (!NetworkManager.IsServer) {
			return;
		}
		PendingSyncPrinters.Flush(Time.unscaledTime, static printerId => {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printerId);
			AuthorisedPersonnelNetwork.BroadcastPrinterConfig(printerId, cfg);
		});
	}

	/// <summary>Clears any queued IC10 printer syncs on world teardown.</summary>
	public static void Reset() {
		PendingSyncPrinters.Clear();
	}

	/// <summary>Exposes <c>Setting</c> (code) and <c>Mode</c> (expiry day) as readable logic values on Security Printers.</summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.CanLogicRead))]
	[HarmonyPostfix]
	private static void SimpleFabricatorBase_CanLogicRead_Postfix(SimpleFabricatorBase __instance, LogicType logicType, ref bool __result) {
		if (__instance is SecurityPrinter && (logicType == LogicType.Setting || logicType == LogicType.Mode)) {
			__result = true;
		}
	}

	/// <summary>Exposes <c>Setting</c> (code) and <c>Mode</c> (expiry day) as writable logic values on Security Printers.</summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.CanLogicWrite))]
	[HarmonyPostfix]
	private static void SimpleFabricatorBase_CanLogicWrite_Postfix(SimpleFabricatorBase __instance, LogicType logicType, ref bool __result) {
		if (__instance is SecurityPrinter && (logicType == LogicType.Setting || logicType == LogicType.Mode)) {
			__result = true;
		}
	}

	/// <summary>Returns the configured six-digit code (<c>Setting</c>) or expiry day (<c>Mode</c>) for IC10 reads.</summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.GetLogicValue))]
	[HarmonyPrefix]
	private static bool SimpleFabricatorBase_GetLogicValue_Prefix(SimpleFabricatorBase __instance, LogicType logicType, ref double __result) {
		if (__instance is not SecurityPrinter printer || !printer.IsAlive()) {
			return true;
		}

		if (logicType == LogicType.Setting) {
			__result = SecurityPrinterConfigStore.Get(printer.ReferenceId).Code.Value;
			return false;
		}
		if (logicType == LogicType.Mode) {
			__result = SecurityPrinterConfigStore.Get(printer.ReferenceId).ExpiryDay;
			return false;
		}
		return true;
	}

	/// <summary>Updates the printer's code (<c>Setting</c>) or expiry day (<c>Mode</c>) from IC10 and queues main-thread MP sync.</summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.SetLogicValue))]
	[HarmonyPrefix]
	private static bool SimpleFabricatorBase_SetLogicValue_Prefix(SimpleFabricatorBase __instance, LogicType logicType, double value) {
		if (__instance is not SecurityPrinter printer || !printer.IsAlive()) {
			return true;
		}

		if (logicType == LogicType.Setting) {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
			int clamped = LogicValueHelper.ClampToInt(value, AccessCode.MinValue, AccessCode.MaxValue);
			cfg.Code = new AccessCode(clamped);
			SecurityPrinterConfigStore.SetInternal(printer.ReferenceId, cfg);
			PendingSyncPrinters.Enqueue(printer.ReferenceId);
			return false;
		}

		if (logicType == LogicType.Mode) {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
			cfg.ExpiryDay = LogicValueHelper.ClampToInt(value, 0, int.MaxValue);
			SecurityPrinterConfigStore.SetInternal(printer.ReferenceId, cfg);
			PendingSyncPrinters.Enqueue(printer.ReferenceId);
			return false;
		}

		return true;
	}
}
