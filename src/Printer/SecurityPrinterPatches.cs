// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Bureaucracy.Access;
using Bureaucracy.Items;
using Bureaucracy.Networking;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace Bureaucracy.Printer;

/// <summary>
/// Patches <see cref="SecurityPrinter"/> (via <see cref="SimpleFabricatorBase"/>) to:
/// 1. Stamp newly printed <see cref="AccessCardMkII"/> items with the printer's configured ID and expiry.
/// 2. Re-encode ("nom") an existing held <see cref="AccessCardMkII"/> when used on the printer.
/// 3. Open <see cref="SecurityPrinterConfigModal"/> on Shift+Interact.
/// 4. Expose the printer's target ID (<c>Setting</c>) and expiry day (<c>Mode</c>) to IC10 logic.
/// </summary>
[HarmonyPatch]
internal static class SecurityPrinterPatches {
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.SpawnCreatedItems))]
	[HarmonyPostfix]
	private static void SimpleFabricatorBase_SpawnCreatedItems_Postfix(SimpleFabricatorBase __instance) {
		if (!GameManager.RunSimulation || __instance is not SecurityPrinter printer || !printer.IsAlive()) {
			return;
		}

		if (printer.ExportSlot?.Get() is AccessCardMkII card && card is not AccessCardCracker) {
			StampAndAdvance(printer, card);
		}
	}

	[HarmonyPatch(typeof(Thing), nameof(Thing.AttackWith))]
	[HarmonyPrefix]
	private static bool Thing_AttackWith_Prefix(Thing __instance, Attack attack, bool doAction, ref Thing.DelayedActionInstance __result) {
		if (__instance is not SecurityPrinter printer || !printer.IsAlive()) {
			return true;
		}

#pragma warning disable Harmony003
		if (attack.SourceItem is AccessCardMkII card && card is not AccessCardCracker) {
#pragma warning restore Harmony003
			Thing.DelayedActionInstance action = new() {
				Duration = 0.5f,
				ActionMessage = "Re-encode MkII Card"
			};

			if (!printer.Powered || !printer.OnOff) {
				__result = action.Fail("Security Printer must be powered on.");
				return false;
			}

			if (DeviceLockRegistry.HasMkIILock(printer) && !DeviceLockRegistry.CanOperate(printer, card.RootParent)) {
				__result = action.Fail("Access Denied");
				return false;
			}

			if (!doAction) {
				__result = action;
				return false;
			}

			if (GameManager.RunSimulation) {
				StampAndAdvance(printer, card);
			}
			__result = action.Succeed();
			return false;
		}

		return true;
	}

	[HarmonyPatch(typeof(Thing), nameof(Thing.InteractWith))]
	[HarmonyPrefix]
	private static bool Thing_InteractWith_Prefix(Thing __instance, Interactable interactable, Interaction interaction, bool doAction, ref Thing.DelayedActionInstance __result) {
		if (__instance is not SecurityPrinter printer || !printer.IsAlive()) {
			return true;
		}

		if (GameManager.IsBatchMode) {
			return true;
		}

		bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
		if (!shiftHeld) {
			return true;
		}

		Thing.DelayedActionInstance action = new() {
			Duration = 0f,
			ActionMessage = "Configure MkII Card Settings"
		};

#pragma warning disable Harmony003
		Thing actor = interaction.SourceThing;
#pragma warning restore Harmony003
		if (DeviceLockRegistry.HasMkIILock(printer) && !DeviceLockRegistry.CanOperate(printer, actor)) {
			__result = action.Fail("Access Denied");
			return false;
		}

		if (!doAction) {
			__result = action;
			return false;
		}

		SecurityPrinterConfigModal.Show(printer);
		__result = action.Succeed();
		return false;
	}

	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.CanLogicRead))]
	[HarmonyPostfix]
	private static void SimpleFabricatorBase_CanLogicRead_Postfix(SimpleFabricatorBase __instance, LogicType logicType, ref bool __result) {
		if (__instance is SecurityPrinter && (logicType == LogicType.Setting || logicType == LogicType.Mode)) {
			__result = true;
		}
	}

	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.CanLogicWrite))]
	[HarmonyPostfix]
	private static void SimpleFabricatorBase_CanLogicWrite_Postfix(SimpleFabricatorBase __instance, LogicType logicType, ref bool __result) {
		if (__instance is SecurityPrinter && (logicType == LogicType.Setting || logicType == LogicType.Mode)) {
			__result = true;
		}
	}

	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.GetLogicValue))]
	[HarmonyPrefix]
	private static bool SimpleFabricatorBase_GetLogicValue_Prefix(SimpleFabricatorBase __instance, LogicType logicType, ref double __result) {
		if (__instance is not SecurityPrinter printer) {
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

	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.SetLogicValue))]
	[HarmonyPrefix]
	private static bool SimpleFabricatorBase_SetLogicValue_Prefix(SimpleFabricatorBase __instance, LogicType logicType, double value) {
		if (__instance is not SecurityPrinter printer) {
			return true;
		}

		if (logicType == LogicType.Setting) {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
			int clamped = Stationeers.ModKit.LogicValueHelper.ClampToInt(value, AccessCode.MinValue, AccessCode.MaxValue);
			cfg.Code = new AccessCode(clamped);
			SecurityPrinterConfigStore.SetInternal(printer.ReferenceId, cfg);
			return false;
		}

		if (logicType == LogicType.Mode) {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
			cfg.ExpiryDay = Stationeers.ModKit.LogicValueHelper.ClampToInt(value, 0, int.MaxValue);
			SecurityPrinterConfigStore.SetInternal(printer.ReferenceId, cfg);
			return false;
		}

		return true;
	}

	private static void StampAndAdvance(SecurityPrinter printer, AccessCardMkII card) {
		SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
		card.SetCardData(cfg.Code, cfg.ExpiryDay, broadcast: true);

		if (cfg.AutoIncrementBadge) {
			SecurityPrinterCardConfig advanced = cfg.AdvanceIfEnabled();
			BureaucracyNetwork.RequestSetPrinterConfig(printer, advanced);
		}
	}
}
