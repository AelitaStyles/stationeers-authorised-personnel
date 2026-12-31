// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Electrical;
using Reagents;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Applies AuthorisedPersonnel's female Marine Uniform texture replacement, renames the vanilla Marine Helmet
/// and Marine Armour to their Green variants, and registers craftable Black and Security variants
/// for the <see cref="SecurityPrinter"/>.
/// </summary>
internal static class MarineEquipmentPrefabs {
	/// <summary>Prefab name for the black Marine Helmet variant.</summary>
	public const string MarineHelmetBlackName = "ItemMarineHelmetBlack";
	/// <summary>Prefab name for the Security Helmet variant.</summary>
	public const string SecurityHelmetName = "ItemSecurityHelmet";
	/// <summary>Prefab name for the black Marine Armour variant.</summary>
	public const string MarineArmorBlackName = "ItemMarineBodyArmorBlack";
	/// <summary>Prefab name for the Security Armour variant.</summary>
	public const string SecurityArmorName = "ItemSecurityBodyArmor";

	/// <summary>Registers all Marine and Security equipment customisations and recipes.</summary>
	public static void Register() {
		ApplyFemaleMarineUniformTexture();
		RegisterMarineHelmets();
		RegisterMarineArmors();
		ToolManufactory.RecipeComparable?.GenerateRecipieList();
	}

	/// <summary>Unloads AuthorisedPersonnel's embedded asset pack on prefab teardown.</summary>
	public static void Reset() {
		EquipmentTextureHelper.Reset();
	}

	/// <summary>Replaces the female vanilla Marine Uniform diffuse texture in place with the embedded texture.</summary>
	private static void ApplyFemaleMarineUniformTexture() {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}

		Uniform uniform = Prefab.Find<Uniform>("UniformMarine");
		if (uniform == null || uniform._clothingFemale == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find UniformMarine or its female ClothingItem.");
			return;
		}

		Texture2D tex = EquipmentTextureHelper.LoadTexture("MarineUniformFemale_dif");
		if (tex == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not load embedded texture MarineUniformFemale_dif.");
			return;
		}

		PrefabClothingHelper.ReplaceClothingItemTextureInPlace(uniform._clothingFemale, tex);
	}

	/// <summary>Renames the vanilla Marine Helmet to Green and registers Black and Security helmet variants.</summary>
	private static void RegisterMarineHelmets() {
		DynamicThing source = Prefab.Find<DynamicThing>("ItemMarineHelmet");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find ItemMarineHelmet source prefab.");
			return;
		}

		PrefabLocalization.RegisterThing(
			source.PrefabHash,
			"Marine Helmet (Green)",
			"Olive-drab marine helmet, printed on the Security Printer.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
		);

		RegisterHelmetVariant(
			source,
			MarineHelmetBlackName,
			"Marine Helmet (Black)",
			"Matte-black marine helmet, printed on the Security Printer.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink,
			"MarineHelmetBlack"
		);
		RegisterHelmetVariant(
			source,
			SecurityHelmetName,
			"Security Helmet",
			"CHAC security helmet for licensed outpost sheriffs' offices.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink,
			"MarineHelmetSecurity"
		);
	}

	/// <summary>Clones the vanilla Marine Helmet with a custom diffuse texture and rendered thumbnail.</summary>
	private static void RegisterHelmetVariant(
		DynamicThing source,
		string prefabName,
		string displayName,
		string description,
		string textureKey
	) {
		DynamicThing clone = PrefabCloneHelper.CloneDormant(source, prefabName);
		if (clone == null) {
			return;
		}

		Texture2D tex = EquipmentTextureHelper.LoadTexture(textureKey);
		if (tex != null) {
			PrefabClothingHelper.ApplyTextureToHierarchy(clone.gameObject, tex, "MarineHelmet", fallbackIndexZero: true);
		}

		PrefabLocalization.RegisterThing(clone.PrefabHash, displayName, description);
		Sprite thumb = PrefabThumbnailRenderer.AssignRenderedThumbnail(clone, fallbackSource: source);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(clone, MachineTier.TierOne, thumb);
	}

	/// <summary>Renames the vanilla Marine Armour to Green and registers Black and Security armour variants.</summary>
	private static void RegisterMarineArmors() {
		BodyArmor source = Prefab.Find<BodyArmor>("ItemMarineBodyArmor");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find ItemMarineBodyArmor source prefab.");
			return;
		}

		PrefabLocalization.RegisterThing(
			source.PrefabHash,
			"Marine Armor (Green)",
			"Olive-drab marine body armour, printed on the Security Printer.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
		);

		RegisterArmorVariant(
			source,
			MarineArmorBlackName,
			"Marine Armor (Black)",
			"Matte-black marine body armour, printed on the Security Printer.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink,
			"MarineBodyArmorBlack"
		);
		RegisterArmorVariant(
			source,
			SecurityArmorName,
			"Security Armor",
			"CHAC security body armour for licensed outpost sheriffs' offices.\n"
				+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink,
			"MarineBodyArmorSecurity"
		);
	}

	/// <summary>Clones the vanilla Marine Body Armour with male/female clothing textures and a rendered thumbnail.</summary>
	private static void RegisterArmorVariant(
		BodyArmor source,
		string prefabName,
		string displayName,
		string description,
		string textureKey
	) {
		BodyArmor clone = PrefabCloneHelper.CloneDormant(source, prefabName);
		if (clone == null) {
			return;
		}

		Texture2D tex = EquipmentTextureHelper.LoadTexture(textureKey);
		if (tex != null) {
			PrefabClothingHelper.ApplyTextureToHierarchy(clone.gameObject, tex, "MarineArmor", fallbackIndexZero: false);
			clone._clothingMale = PrefabClothingHelper.CloneClothingItemWithTexture(
				source._clothingMale, $"{prefabName}_Male", tex, "MarineArmor", "MarineBodyArmor");
			clone._clothingFemale = PrefabClothingHelper.CloneClothingItemWithTexture(
				source._clothingFemale, $"{prefabName}_Female", tex, "MarineArmor", "MarineBodyArmor");
		}

		PrefabLocalization.RegisterThing(clone.PrefabHash, displayName, description);
		Sprite thumb = PrefabThumbnailRenderer.AssignRenderedThumbnail(clone, fallbackSource: source);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(clone, MachineTier.TierOne, thumb);
	}
}
