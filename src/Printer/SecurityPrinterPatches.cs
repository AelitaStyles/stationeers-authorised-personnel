// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Items;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Restraints;
using HarmonyLib;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Printer;

/// <summary>
/// Patches <see cref="SecurityPrinter"/> (via <see cref="SimpleFabricatorBase"/>) to:
/// 1. Stamp newly printed <see cref="AccessCardMkII"/> items with the printer's configured ID and expiry.
/// 2. Re-encode ("nom") an existing held <see cref="AccessCardMkII"/> when used on the printer.
/// 3. Open <see cref="SecurityPrinterConfigModal"/> on Shift+Interact.
/// </summary>
[HarmonyPatch]
internal static class SecurityPrinterPatches {
	/// <summary>Stamps newly printed MkII Access Cards and advances the badge counter if enabled.</summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.SpawnCreatedItems))]
	[HarmonyPostfix]
	private static void SimpleFabricatorBase_SpawnCreatedItems_Postfix(SimpleFabricatorBase __instance) {
		if (!GameManager.RunSimulation || __instance is not SecurityPrinter printer || !printer.IsAlive()) {
			return;
		}

		if (printer.ExportSlot?.Get() is AccessCardMkII card && card.IsAlive() && card is not AccessCardCracker) {
			StampAndAdvance(printer, card);
		}
	}

	/// <summary>Re-encodes a held MkII Access Card when used on a powered, authorised Security Printer.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.AttackWith))]
	[HarmonyPrefix]
	private static bool Thing_AttackWith_Prefix(Thing __instance, Attack attack, bool doAction, ref Thing.DelayedActionInstance __result) {
		if (__instance is not SecurityPrinter printer || !printer.IsAlive()) {
			return true;
		}

#pragma warning disable Harmony003
		DynamicThing sourceItem = attack.SourceItem;
#pragma warning restore Harmony003
		if (sourceItem is not AccessCardMkII card || !card.IsAlive() || card is AccessCardCracker) {
			return true;
		}

		__result = ExecuteCardReencode(printer, card, doAction);
		return false;
	}

	/// <summary>Opens the MkII card configuration modal when the local player Shift+Interacts with any Security Printer interactable.</summary>
	[HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.InteractWith))]
	[HarmonyPrefix]
	private static bool SimpleFabricatorBase_InteractWith_Prefix(
		SimpleFabricatorBase __instance,
		Interactable interactable,
		Interaction interaction,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (__instance is not SecurityPrinter printer || !printer.IsAlive()) {
			return true;
		}

#pragma warning disable Harmony003
		Thing actor = interaction.SourceThing;
#pragma warning restore Harmony003
		if (!IsLocalShiftInteract(actor)) {
			return true;
		}

		__result = ExecutePrinterConfigInteract(printer, actor, doAction);
		return false;
	}

	/// <summary>Validates and executes re-encoding a held MkII card on a Security Printer.</summary>
	private static Thing.DelayedActionInstance ExecuteCardReencode(SecurityPrinter printer, AccessCardMkII card, bool doAction) {
		Thing.DelayedActionInstance action = new() {
			Duration = 0.5f,
			ActionMessage = "Re-encode"
		};

		if (!printer.Powered || !printer.OnOff) {
			return action.Fail("No power");
		}

		if (DeviceLockRegistry.HasMkIILock(printer) && !DeviceLockRegistry.CanOperate(printer, card.RootParent)) {
			return action.Fail("Access Denied");
		}

		if (!doAction) {
			return action;
		}

		if (GameManager.RunSimulation) {
			StampAndAdvance(printer, card);
		}
		return action.Succeed();
	}

	/// <summary>Returns true when the local non-headless unrestrained player is holding Shift during a printer interaction.</summary>
	private static bool IsLocalShiftInteract(Thing actor) =>
		!GameManager.IsBatchMode
		&& KeyLabelFormatter.IsShiftHeld()
		&& Human.LocalHuman.IsAlive()
		&& actor == Human.LocalHuman
		&& !HandcuffManager.IsCuffed(Human.LocalHuman);

	/// <summary>Validates authorisation and opens the MkII card config modal for <paramref name="printer"/>.</summary>
	private static Thing.DelayedActionInstance ExecutePrinterConfigInteract(SecurityPrinter printer, Thing actor, bool doAction) {
		Thing.DelayedActionInstance action = new() {
			Duration = 0f,
			ActionMessage = "Configure"
		};

		if (DeviceLockRegistry.HasMkIILock(printer) && !DeviceLockRegistry.CanOperate(printer, actor)) {
			return action.Fail("Access Denied");
		}

		if (!doAction) {
			return action;
		}

		SecurityPrinterConfigModal.Show(printer);
		return action.Succeed();
	}

	/// <summary>Applies the printer's current code and expiry to <paramref name="card"/> and advances auto-increment if enabled.</summary>
	private static void StampAndAdvance(SecurityPrinter printer, AccessCardMkII card) {
		SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
		card.SetCardData(cfg.Code, cfg.ExpiryDay, broadcast: true);

		if (cfg.AutoIncrementBadge) {
			SecurityPrinterCardConfig advanced = cfg.AdvanceIfEnabled();
			AuthorisedPersonnelNetwork.RequestSetPrinterConfig(printer, advanced);
		}
	}
}
