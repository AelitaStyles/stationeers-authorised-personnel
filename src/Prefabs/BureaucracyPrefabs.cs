// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Bureaucracy.Access;
using Bureaucracy.Compat;
using Bureaucracy.Items;
using Reagents;
using Stationeers.PrefabKit;

namespace Bureaucracy.Prefabs;

/// <summary>
/// Registers Bureaucracy's custom prefabs and Security Printer recipes on <c>OnPrefabsLoaded</c>,
/// and cleans up procedural caches on <c>OnClearPrefabs</c>.
/// </summary>
internal static class BureaucracyPrefabs {
	public const string AccessCardMkIIName = "AccessCardMkII";
	public const string AccessCardCrackerName = "AccessCardCracker";
	public const string CartridgeCrackingName = "CartridgeCracking";
	public const string CartridgeAccessControllerMkIIName = "CartridgeAccessControllerMkII";

	private static bool _registered;

	/// <summary>Clones vanilla bases, swaps custom components, and injects Security Printer recipes.</summary>
	public static void Register() {
		if (_registered) {
			return;
		}
		_registered = true;

		try {
			RegisterAccessCardMkII();
			RegisterAccessCardCracker();
			RegisterCrackingCartridge();
			RegisterAccessControllerMkII();

			SecurityPrinter.RecipeComparable?.GenerateRecipieList();
		} catch (Exception ex) {
			BureaucracyPlugin.Log?.LogError($"Failed to register Bureaucracy prefabs: {ex}");
		}
	}

	/// <summary>Disposes cached runtime textures and thumbnails on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		_registered = false;
		AccessBarcodeGenerator.Reset();
		PrefabCloneHelper.Reset();
	}

	private static void RegisterAccessCardMkII() {
		AccessCard source = Prefab.Find<AccessCard>("AccessCardWhite");
		if (source == null) {
			BureaucracyPlugin.Log?.LogWarning("Could not find AccessCardWhite source prefab.");
			return;
		}

		AccessCardMkII prefab = CloneWithComponentSwap<AccessCard, AccessCardMkII>(
			source,
			AccessCardMkIIName,
			"Access Card (MkII)",
			"Programmable MkII security badge with a 6-digit Issuer-Badge ID, barcode, and optional expiry date."
		);

		if (prefab == null) {
			return;
		}

		PrefabRegistryHelper.RegisterCraftableDynamicThing(prefab, MachineTier.TierOne);
		PrefabRecipeHelper.TryInjectRecipe(
			SecurityPrinter.RecipeComparable,
			AccessCardMkIIName,
			new Recipe { Time = 2f, Energy = 200f, Iron = 1f, Gold = 1f, Copper = 1f },
			MachineTier.TierOne
		);
	}

	private static void RegisterAccessCardCracker() {
		AccessCard source = Prefab.Find<AccessCard>("AccessCardBlack");
		if (source == null) {
			BureaucracyPlugin.Log?.LogWarning("Could not find AccessCardBlack source prefab.");
			return;
		}

		AccessCardCracker prefab = CloneWithComponentSwap<AccessCard, AccessCardCracker>(
			source,
			AccessCardCrackerName,
			"Cracking Card",
			"Rewritable spoof card driven by an Advanced Tablet IC10 chip or Cracking Cartridge."
		);

		if (prefab == null) {
			return;
		}

		PrefabRegistryHelper.RegisterCraftableDynamicThing(prefab, MachineTier.TierOne);
		PrefabRecipeHelper.TryInjectRecipe(
			SecurityPrinter.RecipeComparable,
			AccessCardCrackerName,
			new Recipe { Time = 4f, Energy = 400f, Gold = 2f, Copper = 2f, Silicon = 1f },
			MachineTier.TierOne
		);
	}

	private static void RegisterCrackingCartridge() {
		AccessController source = Prefab.Find<AccessController>("CartridgeAccessController");
		if (source == null) {
			BureaucracyPlugin.Log?.LogWarning("Could not find CartridgeAccessController source prefab.");
			return;
		}

		CrackingCartridge prefab = CloneWithComponentSwap<AccessController, CrackingCartridge>(
			source,
			CartridgeCrackingName,
			"Cartridge (ID Cracker)",
			"Advanced Tablet cartridge for brute-forcing MkII locks with a Cracking Card and cloning held badges."
		);

		if (prefab == null) {
			return;
		}

		PrefabRegistryHelper.RegisterCraftableDynamicThing(prefab, MachineTier.TierOne);
		PrefabRecipeHelper.TryInjectRecipe(
			SecurityPrinter.RecipeComparable,
			CartridgeCrackingName,
			new Recipe { Time = 6f, Energy = 500f, Iron = 2f, Gold = 5f, Copper = 5f, Silicon = 2f },
			MachineTier.TierOne
		);
	}

	private static void RegisterAccessControllerMkII() {
		AccessController source = Prefab.Find<AccessController>("CartridgeAccessController");
		if (source == null) {
			return;
		}

		// Always register the prefab so existing saves never break if Delightful Diegetics is toggled,
		// but only expose the Security Printer recipe when Delightful Diegetics is not installed.
		AccessControllerMkII prefab = CloneWithComponentSwap<AccessController, AccessControllerMkII>(
			source,
			CartridgeAccessControllerMkIIName,
			"Cartridge (Access Controller MkII)",
			"Configures dual Admin and User wildcard ID masks on access-capable devices and Security Printers."
		);

		if (prefab == null) {
			return;
		}

		PrefabRegistryHelper.RegisterCraftableDynamicThing(prefab, MachineTier.TierOne);

		if (!DelightfulDiegeticsCompat.IsInstalled) {
			PrefabRecipeHelper.TryInjectRecipe(
				SecurityPrinter.RecipeComparable,
				CartridgeAccessControllerMkIIName,
				new Recipe { Time = 5f, Energy = 200f, Iron = 1f, Gold = 5f, Copper = 5f },
				MachineTier.TierOne
			);
		}
	}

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
