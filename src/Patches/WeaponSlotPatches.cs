// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using AuthorisedPersonnel.Items;
using HarmonyLib;

namespace AuthorisedPersonnel.Patches;

/// <summary>
/// Restricts <see cref="Taser.CartridgeSlot"/> to <see cref="TaserCartridge"/> and
/// <see cref="SecurityPistol.MagazineSlot"/> to <see cref="PistolMagazine"/>.
/// </summary>
[HarmonyPatch(typeof(Slot), nameof(Slot.IsAllowedType))]
internal static class WeaponSlotPatches {
	/// <summary>Enforces dedicated ammo-slot item types on security weapons.</summary>
	[HarmonyPrefix]
	private static bool Slot_IsAllowedType_Prefix(Slot __instance, DynamicThing dynamicThing, ref bool __result) {
		if (__instance?.Parent is Taser taser && __instance == taser.CartridgeSlot) {
			__result = dynamicThing is TaserCartridge;
			return false;
		}
		if (__instance?.Parent is SecurityPistol pistol && __instance == pistol.MagazineSlot) {
			__result = dynamicThing is PistolMagazine;
			return false;
		}
		return true;
	}
}

/// <summary>
/// Preserves localised slot labels in <see cref="InventoryWindow"/> for dedicated
/// <see cref="Slot.Class.None"/> slots that declare <see cref="Slot.SpecificTypePrefabHashes"/>
/// (such as the Taser Cartridge and Pistol Magazine slots).
/// </summary>
[HarmonyPatch(typeof(InventoryWindow), "SetSlots")]
internal static class WeaponSlotLabelPatches {
	/// <summary>Restores the slot's localised display name on dedicated <see cref="Slot.Class.None"/> ammo slots.</summary>
	[HarmonyPostfix]
	private static void InventoryWindow_SetSlots_Postfix(InventoryWindow __instance) {
		if (__instance == null || __instance.DisplayedSlots == null) {
			return;
		}

		for (int i = 0; i < __instance.DisplayedSlots.Count; i++) {
			SlotDisplayButton button = __instance.DisplayedSlots[i];
			Slot slot = button != null ? button.Slot : null;
			if (slot == null || slot.Type != Slot.Class.None || slot.StringHash == 0) {
				continue;
			}
			if (slot.SpecificTypePrefabHashes == null || slot.SpecificTypePrefabHashes.Length == 0) {
				continue;
			}
			if (button.Text != null && string.IsNullOrEmpty(button.Text.text)) {
				button.Text.text = slot.DisplayName;
			}
		}
	}
}
