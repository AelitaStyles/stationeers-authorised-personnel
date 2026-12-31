// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Util;
using AuthorisedPersonnel.Compat;
using Reagents;
using Stationeers.PrefabKit;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Manages AuthorisedPersonnel's fabricator recipes right before
/// <see cref="DynamicThingRecipeComparable.GenerateRecipieList"/> runs so recipes survive
/// Stationeers' XML recipe loads and <c>RecoverRecipe</c> resets.
/// Moves all Marine and Security clothing from the Tool Manufactory to the Security Printer.
/// </summary>
internal static class AuthorisedPersonnelRecipePatches {
	private static readonly string[] MovedClothingPrefabs = {
		"UniformMarine",
		"ItemMarineHelmet",
		"ItemMarineBodyArmor"
	};

	private static readonly string[] RestrictedExplosivePrefabs = {
		"ItemRemoteDetonator",
		"ItemExplosive",
		"ItemMiningCharge"
	};

	/// <summary>Injects Security Printer recipes and strips moved clothing and restricted explosives from Tool Manufactory.</summary>
	internal static void HandleGenerateRecipeList(DynamicThingRecipeComparable target) {
		if (target == null) {
			return;
		}

		if (target == SecurityPrinter.RecipeComparable) {
			InjectSecurityPrinterRecipes(target);
			InjectSecurityClothingRecipes(target);
			if (AuthorisedPersonnelConfig.RestrictExplosivesToSecurity) {
				InjectSecurityExplosiveRecipes(target);
			}
		} else if (target == ToolManufactory.RecipeComparable) {
			RemovePrefabs(target, MovedClothingPrefabs);
			if (AuthorisedPersonnelConfig.RestrictExplosivesToSecurity) {
				RemovePrefabs(target, RestrictedExplosivePrefabs);
			}
		}
	}

	/// <summary>Injects all AuthorisedPersonnel card and cartridge recipes into the Security Printer.</summary>
	internal static void InjectSecurityPrinterRecipes(DynamicThingRecipeComparable target) {
		if (target == null) {
			return;
		}

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			AuthorisedPersonnelPrefabs.AccessCardMkIIName,
			new Recipe { Time = 2f, Energy = 200f, Iron = 1f, Gold = 1f, Copper = 1f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			AuthorisedPersonnelPrefabs.AccessCardCrackerName,
			new Recipe { Time = 4f, Energy = 400f, Gold = 2f, Copper = 2f, Silicon = 1f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			AuthorisedPersonnelPrefabs.CartridgeCrackingName,
			new Recipe { Time = 6f, Energy = 500f, Iron = 2f, Gold = 5f, Copper = 5f, Silicon = 2f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			SecurityWeaponPrefabs.SecurityBatonName,
			new Recipe { Time = 5f, Energy = 500f, Steel = 4f, Silicon = 4f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			HandcuffsPrefabs.HandcuffsName,
			new Recipe { Time = 4f, Energy = 300f, Steel = 2f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			SecurityWeaponPrefabs.TaserName,
			new Recipe { Time = 12f, Energy = 1000f, Steel = 6f, Copper = 6f, Gold = 2f, Silicon = 4f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			SecurityWeaponPrefabs.TaserCartridgeName,
			new Recipe { Time = 4f, Energy = 300f, Steel = 1f, Copper = 2f, Silicon = 2f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			SecurityWeaponPrefabs.SecurityPistolName,
			new Recipe { Time = 14f, Energy = 1200f, Steel = 8f, Iron = 4f, Silicon = 2f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			SecurityWeaponPrefabs.PistolMagazineName,
			new Recipe { Time = 5f, Energy = 400f, Steel = 2f, Copper = 4f, Iron = 2f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			ClaimPrefabs.KitClaimFlagName,
			new Recipe { Time = 5f, Energy = 200f, Iron = 8f, Copper = 2f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			ClaimPrefabs.MotherboardClaimName,
			new Recipe { Time = 10f, Energy = 1000f, Iron = 4f, Copper = 4f, Gold = 4f, Silicon = 4f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			SecurityScannerPrefabs.KitSecurityScannerName,
			new Recipe { Time = 14f, Energy = 1000f, Steel = 8f, Copper = 4f, Gold = 3f, Silicon = 3f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			SecurityScannerPrefabs.CircuitboardSecurityScannerName,
			new Recipe { Time = 5f, Energy = 500f, Gold = 2f, Copper = 2f, Silicon = 2f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			SecurityCheckpointPrefabs.CircuitboardSecurityCheckpointName,
			new Recipe { Time = 5f, Energy = 500f, Gold = 2f, Copper = 2f, Silicon = 2f },
			MachineTier.TierOne
		);

		PrefabRecipeHelper.TryInjectRecipe(
			target,
			SecurityCheckpointPrefabs.KitSecurityCheckpointChipName,
			new Recipe { Time = 6f, Energy = 500f, Iron = 2f, Gold = 2f, Copper = 2f, Silicon = 2f },
			MachineTier.TierOne
		);

		if (!DelightfulDiegeticsCompat.IsInstalled) {
			PrefabRecipeHelper.TryInjectRecipe(
				target,
				AuthorisedPersonnelPrefabs.CartridgeAccessControllerMkIIName,
				new Recipe { Time = 5f, Energy = 200f, Iron = 1f, Gold = 5f, Copper = 5f },
				MachineTier.TierOne
			);
		}
	}

	/// <summary>Injects all Marine and Security uniform, helmet, and armour recipes into the Security Printer.</summary>
	internal static void InjectSecurityClothingRecipes(DynamicThingRecipeComparable target) {
		if (target == null) {
			return;
		}

		PrefabRecipeHelper.TryInjectRecipe(target, "UniformMarine", CreateUniformRecipe(), MachineTier.TierOne);
		PrefabRecipeHelper.TryInjectRecipe(target, "ItemMarineHelmet", CreateHelmetRecipe(), MachineTier.TierOne);
		PrefabRecipeHelper.TryInjectRecipe(target, MarineEquipmentPrefabs.MarineHelmetBlackName, CreateHelmetRecipe(), MachineTier.TierOne);
		PrefabRecipeHelper.TryInjectRecipe(target, MarineEquipmentPrefabs.SecurityHelmetName, CreateHelmetRecipe(), MachineTier.TierOne);
		PrefabRecipeHelper.TryInjectRecipe(target, "ItemMarineBodyArmor", CreateArmorRecipe(), MachineTier.TierOne);
		PrefabRecipeHelper.TryInjectRecipe(target, MarineEquipmentPrefabs.MarineArmorBlackName, CreateArmorRecipe(), MachineTier.TierOne);
		PrefabRecipeHelper.TryInjectRecipe(target, MarineEquipmentPrefabs.SecurityArmorName, CreateArmorRecipe(), MachineTier.TierOne);
	}

	/// <summary>Ensures Remote Detonator is printable on the Security Printer alongside Mining and Demolition Charges.</summary>
	private static void InjectSecurityExplosiveRecipes(DynamicThingRecipeComparable target) {
		PrefabRecipeHelper.TryInjectRecipe(
			target,
			"ItemRemoteDetonator",
			new Recipe { Time = 30f, Energy = 1500f, Steel = 5f, Solder = 5f, Copper = 5f },
			MachineTier.TierTwo
		);
	}

	/// <summary>Removes <paramref name="prefabNames"/> from <paramref name="target"/>'s current and initial recipe dictionaries.</summary>
	private static void RemovePrefabs(DynamicThingRecipeComparable target, string[] prefabNames) {
		if (target == null) {
			return;
		}

		for (int i = 0; i < prefabNames.Length; i++) {
			PrefabKitRetirer.StripRecipeFromComparable(target, prefabNames[i], refreshList: false);
		}
	}

	/// <summary>Builds the Security Printer recipe for the Marine Uniform.</summary>
	private static Recipe CreateUniformRecipe() => new() {
		Time = 5f,
		Energy = 500f,
		Silicon = 10f
	};

	/// <summary>Builds the Security Printer recipe shared by Marine and Security helmet variants.</summary>
	private static Recipe CreateHelmetRecipe() => new() {
		Time = 45f,
		Energy = 1750f,
		Steel = 8f,
		Silicon = 4f,
		Gold = 4f
	};

	/// <summary>Builds the Security Printer recipe shared by Marine and Security body armour variants.</summary>
	private static Recipe CreateArmorRecipe() => new() {
		Time = 60f,
		Energy = 3000f,
		Steel = 20f,
		Silicon = 10f
	};
}
