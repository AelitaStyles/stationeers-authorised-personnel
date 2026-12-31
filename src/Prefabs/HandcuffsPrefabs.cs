// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using AuthorisedPersonnel.Items;
using LaunchPadBooster.Utils;
using Reagents;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Registers the <c>ItemHandcuffs</c> prefab cloned from <c>ItemCrowbar</c> with the embedded
/// <c>Handcuffs</c> GLB mesh, brushed-steel metallic material, and toolbelt slot support.
/// </summary>
internal static class HandcuffsPrefabs {
	/// <summary>Prefab name for the Handcuffs item.</summary>
	public const string HandcuffsName = "ItemHandcuffs";

	private static readonly Vector3 ThumbnailViewDir = new(-0.55f, 0.55f, -0.63f);

	/// <summary>Returns the shared brushed-steel metallic material used by both held and worn handcuffs.</summary>
	public static Material GetOrCreateSteelMaterial() => HandcuffsMaterialCache.GetOrCreate();

	/// <summary>Disposes the cached metallic material on <c>Prefab.Clear</c>.</summary>
	public static void Reset() => HandcuffsMaterialCache.Reset();

	/// <summary>Registers <see cref="Handcuffs"/> into Stationeers' dynamic prefab table.</summary>
	public static void Register() {
		Crowbar source = Prefab.Find<Crowbar>(PrefabNames.Crowbar);
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find ItemCrowbar template for Handcuffs.");
			return;
		}

		Handcuffs prefab = PrefabCloneHelper.CloneDormantWithSwap<Crowbar, Handcuffs>(
			source,
			HandcuffsName,
			clone => PrefabLocalization.RegisterThing(
				clone.PrefabHash,
				"Handcuffs",
				"CHAC wrist restraints. Drops held items and locks inventory and jetpacks; fits in toolbelt slots.\n"
					+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
			)
		);
		if (prefab == null) {
			return;
		}

		prefab.AllowSelfUse = true;
		prefab.GripType = HandPosition.PistolGrip;
		Sprite thumb = ApplySteelMesh(prefab, source);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(prefab, MachineTier.TierOne, thumb);
	}

	/// <summary>Applies the embedded handcuffs mesh and brushed-steel material and renders a 3D thumbnail.</summary>
	private static Sprite ApplySteelMesh(Handcuffs prefab, Crowbar source) {
		Mesh mesh = EquipmentTextureHelper.LoadMesh("Handcuffs");
		Material steel = GetOrCreateSteelMaterial();
		return EmbeddedMeshApplicator.ApplyMeshWithMaterials(
			prefab,
			mesh,
			steel != null ? new[] { steel } : null,
			ThumbnailViewDir,
			fallbackSource: source
		);
	}
}

/// <summary>Caches the shared brushed-steel <see cref="Material"/> for held and worn handcuffs.</summary>
internal static class HandcuffsMaterialCache {
	private static Material _steelMaterial;

	/// <summary>Returns the cached brushed-steel metallic material.</summary>
	public static Material GetOrCreate() {
		if (_steelMaterial != null || PrefabRegistryHelper.IsHeadless) {
			return _steelMaterial;
		}
		Texture2D palette = PrefabUtils.GetColorMaterial(ColorType.White)?.mainTexture as Texture2D;
		_steelMaterial = PrefabMaterialHelper.CreateGlossyMaterial(
			"AuthorisedPersonnel_HandcuffsSteel",
			new Color(0.68f, 0.71f, 0.75f, 1f),
			metallic: 0.88f,
			glossiness: 0.68f,
			albedo: palette,
			hideFlags: HideFlags.HideAndDontSave
		);
		return _steelMaterial;
	}

	/// <summary>Destroys the cached material on <c>Prefab.Clear</c>.</summary>
	public static void Reset() => ThingLifetime.DestroyAsset(ref _steelMaterial);
}
