// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Weapons;
using AuthorisedPersonnel.Items;
using LaunchPadBooster.Utils;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Configures slots and power interactables on a cloned <see cref="Taser"/> prefab.
/// </summary>
internal static class TaserSlotConfigurer {
	/// <summary>Configures the Taser's Battery and visible Cartridge slots plus power interactables.</summary>
	public static void Configure(Taser prefab) {
		PrefabRegistryHelper.StripInheritedAnimators(prefab);

		PrefabRegistryHelper.EnsureStateInteractable(prefab, InteractableType.OnOff, "OnOff", defaultState: 0, canKeyInteract: true);
		PrefabRegistryHelper.EnsureStateInteractable(prefab, InteractableType.Powered, "Powered", defaultState: 0, canKeyInteract: false);
		PrefabRegistryHelper.ReindexInteractables(prefab);
		prefab.CacheStates(cacheInteractables: true);

		PrefabSlotHelper.ResizeSlots(prefab, 2);

		prefab.BatterySlot = PrefabSlotHelper.ConfigureItemSlot(
			prefab,
			prefab.Slots[0],
			"Battery",
			"BatterySlotMount",
			Slot.Class.Battery,
			hidesOccupant: true
		);

		PrefabSlotHelper.ConfigureItemSlot(
			prefab,
			prefab.Slots[1],
			"Cartridge",
			"CartridgeSlotMount",
			Slot.Class.None,
			allowedPrefabHashes: new[] { Animator.StringToHash(SecurityWeaponPrefabs.TaserCartridgeName) },
			hidesOccupant: false,
			localPosition: TaserPrefabHelper.CartridgeMountLocalOffset
		);
	}
}

/// <summary>
/// Configures meshes, yellow paintable materials, preview LCD, bounds, and 3D thumbnails for
/// <see cref="Taser"/> and <see cref="TaserCartridge"/> prefabs.
/// </summary>
internal static class TaserPrefabHelper {
	private static readonly Vector3 DefaultCartridgeMountOffset = new(-0.242093f, 0.139701f, 0f);
	private static Mesh _centeredCartridgeMesh;
	private static Vector3 _cartridgeMountLocalOffset = DefaultCartridgeMountOffset;

	/// <summary>Taser-local mount offset matching the centred <see cref="TaserCartridge"/> mesh.</summary>
	internal static Vector3 CartridgeMountLocalOffset => _cartridgeMountLocalOffset;

	/// <summary>Disposes cached centred cartridge mesh on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		if (_centeredCartridgeMesh != null) {
			Object.Destroy(_centeredCartridgeMesh);
			_centeredCartridgeMesh = null;
		}
		_cartridgeMountLocalOffset = DefaultCartridgeMountOffset;
	}

	/// <summary>Configures slots and power interactables on <paramref name="prefab"/>.</summary>
	public static void ConfigureTaserSlotsAndPower(Taser prefab) => TaserSlotConfigurer.Configure(prefab);

	/// <summary>Binds the embedded <c>Taser</c> GLB mesh, yellow body + preview LCD materials, bounds, and 3D thumbnail.</summary>
	public static Sprite ApplyTaserMesh(Taser prefab, ProjectileLauncher source) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}

		EmbeddedMeshApplicator.StripSecondaryVisuals(prefab.transform);

		Mesh mesh = EquipmentTextureHelper.LoadNamedMesh("Taser", "Taser");
		MeshFilter mf = ComponentLookup.FindInSelfOrChildren<MeshFilter>(prefab);
		MeshRenderer mr = ComponentLookup.FindInSelfOrChildren<MeshRenderer>(prefab);
		if (mesh == null || mf == null || mr == null) {
			return null;
		}

		PrefabSwatchHelper.ApplySwatch(prefab, ColorType.Yellow);
		Material bodyMat = prefab.PaintableMaterial ?? (mr.sharedMaterials.Length > 0 ? mr.sharedMaterials[0] : null);
		Material lcdMat = PrefabUtils.GetColorMaterial(ColorType.Green) ?? bodyMat;

		mf.sharedMesh = mesh;
		mr.sharedMaterials = new[] { bodyMat, lcdMat };

		PrefabRegistryHelper.RebuildThingRenderers(prefab, mr);
		PrefabRegistryHelper.FitBoundsToModel(
			prefab,
			mf.gameObject,
			stripMeshColliders: true,
			addBoxColliderIfMissing: true
		);
		return PrefabThumbnailRenderer.AssignRenderedThumbnail(
			prefab,
			viewDir: new Vector3(-0.60f, 0.30f, -0.74f),
			fallbackSource: source
		);
	}

	/// <summary>Binds the embedded <c>Cartridge</c> GLB mesh centred at its local origin, yellow material, bounds, and 3D thumbnail.</summary>
	public static Sprite ApplyTaserCartridgeMesh(TaserCartridge prefab, Item source) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}

		Mesh rawMesh = EquipmentTextureHelper.LoadNamedMesh("Taser", "Cartridge");
		if (rawMesh == null) {
			return null;
		}

		Mesh centeredMesh = GetOrCreateCenteredCartridgeMesh(rawMesh);
		return EmbeddedMeshApplicator.ApplySingleMeshWithSwatch(prefab, centeredMesh, ColorType.Yellow, new Vector3(-0.65f, 0.35f, -0.67f), source);
	}

	/// <summary>Centres and caches the embedded Taser cartridge mesh while recording its local mount offset.</summary>
	private static Mesh GetOrCreateCenteredCartridgeMesh(Mesh rawMesh) {
		if (_centeredCartridgeMesh != null) {
			return _centeredCartridgeMesh;
		}
		_centeredCartridgeMesh = EmbeddedMeshApplicator.CreateCenteredMesh(
			rawMesh,
			"AuthorisedPersonnel_TaserCartridgeCentered",
			out _cartridgeMountLocalOffset
		);
		return _centeredCartridgeMesh;
	}
}
