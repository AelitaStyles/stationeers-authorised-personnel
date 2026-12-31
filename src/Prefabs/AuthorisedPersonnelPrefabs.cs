// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Items;
using Reagents;
using Stationeers.PrefabKit;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Registers AuthorisedPersonnel's custom prefabs and Security Printer recipes on <c>OnPrefabsLoaded</c>,
/// and cleans up procedural caches on <c>OnClearPrefabs</c>.
/// </summary>
internal static class AuthorisedPersonnelPrefabs {
	/// <summary>Prefab name for the programmable MkII Access Card.</summary>
	public const string AccessCardMkIIName = "AccessCardMkII";

	/// <summary>Prefab name for the rewritable Cracking Card.</summary>
	public const string AccessCardCrackerName = "AccessCardCracker";

	/// <summary>Prefab name for the ID Cracker tablet cartridge.</summary>
	public const string CartridgeCrackingName = "CartridgeCracking";

	/// <summary>Prefab name for the standalone Access Controller MkII cartridge.</summary>
	public const string CartridgeAccessControllerMkIIName = "CartridgeAccessControllerMkII";

	private static bool _registered;

	/// <summary>Clones vanilla bases, swaps custom components, and injects Security Printer recipes.</summary>
	public static void Register() {
		if (_registered) {
			return;
		}
		_registered = true;

		try {
			AccessHardwarePrefabs.Register();
			SecurityWeaponPrefabs.Register();
			SecurityScannerPrefabs.Register();
			MarineEquipmentPrefabs.Register();
			SecurityLicencePrefabs.Register();

			SecurityPrinter.RecipeComparable?.GenerateRecipieList();
		} catch (Exception ex) {
			AuthorisedPersonnelPlugin.Log?.LogError($"Failed to register AuthorisedPersonnel prefabs: {ex}");
		}
	}

	/// <summary>Disposes cached runtime textures and thumbnails on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		_registered = false;
		AccessBarcodeGenerator.Reset();
		SecurityWeaponPrefabs.Reset();
		SecurityScannerPrefabs.Reset();
		MarineEquipmentPrefabs.Reset();
		PrefabCloneHelper.Reset();
	}
}

/// <summary>Registers MkII access card, cracking card, ID cracker cartridge, and standalone Access Controller MkII prefabs.</summary>
internal static class AccessHardwarePrefabs {
	/// <summary>Registers all access-card and tablet-cartridge prefabs.</summary>
	public static void Register() {
		RegisterAccessCardMkII();
		RegisterAccessCardCracker();
		RegisterCrackingCartridge();
		RegisterAccessControllerMkII();
	}

	/// <summary>Clones <c>AccessCardBlack</c> into the programmable, paintable <see cref="AccessCardMkII"/>.</summary>
	private static void RegisterAccessCardMkII() {
		AccessCard source = Prefab.Find<AccessCard>("AccessCardBlack");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find AccessCardBlack source prefab.");
			return;
		}

		AccessCardMkII prefab = CloneWithComponentSwap<AccessCard, AccessCardMkII>(
			source,
			AuthorisedPersonnelPrefabs.AccessCardMkIIName,
			"Access Card (MkII)",
			"CHAC programmable access card with a six-digit Issuer-Badge ID and optional expiry day. Paint is cosmetic.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
		);

		if (prefab == null) {
			return;
		}

		PrefabSwatchHelper.ApplySwatch(prefab, ColorType.White, setInteractColor: true);

		PrefabRegistryHelper.RegisterCraftableDynamicThing(
			prefab,
			MachineTier.TierOne,
			CardMeshHelper.ApplyCustomCardMesh(prefab, source, AuthorisedPersonnelPrefabs.AccessCardMkIIName, hasBarcodeSubmesh: true)
		);
	}

	/// <summary>Clones <c>AccessCardBlack</c> into the rewritable, barcode-free <see cref="AccessCardCracker"/>.</summary>
	private static void RegisterAccessCardCracker() {
		AccessCard source = Prefab.Find<AccessCard>("AccessCardBlack");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find AccessCardBlack source prefab.");
			return;
		}

		AccessCardCracker prefab = CloneWithComponentSwap<AccessCard, AccessCardCracker>(
			source,
			AuthorisedPersonnelPrefabs.AccessCardCrackerName,
			"Cracking Card",
			"Unsanctioned rewritable card for brute-forcing MkII locks and cloning badges with an ID Cracker.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
		);

		if (prefab == null) {
			return;
		}

		prefab.PaintableMaterial = null;
		PrefabRegistryHelper.RegisterCraftableDynamicThing(
			prefab,
			MachineTier.TierOne,
			CardMeshHelper.ApplyCustomCardMesh(prefab, source, AuthorisedPersonnelPrefabs.AccessCardCrackerName, hasBarcodeSubmesh: false)
		);
	}

	/// <summary>Clones <c>CartridgeAccessController</c> into the <see cref="CrackingCartridge"/> tablet cartridge.</summary>
	private static void RegisterCrackingCartridge() {
		AccessController source = Prefab.Find<AccessController>("CartridgeAccessController");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find CartridgeAccessController source prefab.");
			return;
		}

		CrackingCartridge prefab = CloneWithComponentSwap<AccessController, CrackingCartridge>(
			source,
			AuthorisedPersonnelPrefabs.CartridgeCrackingName,
			"Cartridge (ID Cracker)",
			"Black-market tablet cartridge for probing MkII locks with an IC10 and Cracking Card, or cloning held MkII cards.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
		);

		if (prefab == null) {
			return;
		}

		PrefabRegistryHelper.RegisterCraftableDynamicThing(prefab, MachineTier.TierOne);
	}

	/// <summary>Clones <c>CartridgeAccessController</c> into the standalone <see cref="AccessControllerMkII"/> cartridge.</summary>
	private static void RegisterAccessControllerMkII() {
		AccessController source = Prefab.Find<AccessController>("CartridgeAccessController");
		if (source == null) {
			return;
		}

		// Always register the prefab so existing saves never break if Delightful Diegetics is toggled,
		// but only expose the Security Printer recipe when Delightful Diegetics is not installed.
		AccessControllerMkII prefab = CloneWithComponentSwap<AccessController, AccessControllerMkII>(
			source,
			AuthorisedPersonnelPrefabs.CartridgeAccessControllerMkIIName,
			"Cartridge (Access Controller MkII)",
			"CHAC tablet cartridge for setting Admin and User wildcard locks on devices and Security Printers.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
		);

		if (prefab == null) {
			return;
		}

		PrefabRegistryHelper.RegisterCraftableDynamicThing(prefab, MachineTier.TierOne);
	}

	/// <summary>Dormantly clones <paramref name="source"/>, swaps to <typeparamref name="TTarget"/>, and registers localisation.</summary>
	private static TTarget CloneWithComponentSwap<TSource, TTarget>(
		TSource source,
		string prefabName,
		string displayName,
		string description
	)
		where TSource : Thing
		where TTarget : Thing {
		return PrefabCloneHelper.CloneDormantWithSwap<TSource, TTarget>(
			source,
			prefabName,
			clone => PrefabLocalization.RegisterThing(clone.PrefabHash, displayName, description)
		);
	}
}
