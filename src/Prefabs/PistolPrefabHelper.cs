// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Weapons;
using AuthorisedPersonnel.Items;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Configures slots, meshes, materials, bounds, and 3D thumbnails for
/// <see cref="SecurityPistol"/> and <see cref="PistolMagazine"/> prefabs.
/// </summary>
internal static class PistolPrefabHelper {
	/// <summary>Exact grip rake angle (degrees) of the magazine mesh in <c>Pistol.blend</c>.</summary>
	internal const float MagazineRakeDegrees = 21.737f;

	/// <summary>Child GameObject name for the reciprocating breech slide on <see cref="SecurityPistol"/>.</summary>
	internal const string SlideChildName = "Slide";

	/// <summary>Disposes cached pistol Void/brass materials and centred casing mesh on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		PistolVisualHelper.Reset();
		MagazineVisualHelper.Reset();
	}

	/// <summary>Configures the single visible grip magazine slot on <paramref name="prefab"/>.</summary>
	public static void ConfigurePistolSlot(SecurityPistol prefab) {
		PrefabRegistryHelper.StripInheritedAnimators(prefab);
		PrefabSlotHelper.ResizeSlots(prefab, 1);
		PrefabSlotHelper.ConfigureItemSlot(
			prefab,
			prefab.Slots[0],
			"Magazine",
			"MagazineSlotMount",
			Slot.Class.None,
			allowedPrefabHashes: new[] { Animator.StringToHash(SecurityWeaponPrefabs.PistolMagazineName) },
			hidesOccupant: false,
			// Restore the grip rake angle that MagazineVisualHelper counters so the seated mag aligns with the grip.
			localRotation: Quaternion.Euler(0f, 0f, MagazineRakeDegrees)
		);
	}

	/// <summary>
	/// Binds the embedded <c>Pistol</c> GLB mesh (paintable body + unlit black <c>Void</c> interior),
	/// attaches the movable <c>Slide</c> child mesh, fits bounds, and renders the 3D thumbnail.
	/// </summary>
	public static Sprite ApplyPistolMesh(SecurityPistol prefab, ProjectileLauncher source) =>
		PistolVisualHelper.Apply(prefab, source);

	/// <summary>Binds the embedded <c>Magazine</c> hierarchy (housing + 18 individual brass rounds), bounds, and 3D thumbnail.</summary>
	public static Sprite ApplyMagazineMesh(PistolMagazine prefab, Item source) =>
		MagazineVisualHelper.Apply(prefab, source);

	/// <summary>
	/// Returns the cached centred <c>FlyoffRound</c> mesh, brass material, and pistol-local spawn offset
	/// for ejected spent casings. Headless-safe.
	/// </summary>
	internal static bool TryGetFlyoffRoundVisual(out Mesh mesh, out Material brassMat, out Vector3 localOrigin) =>
		PistolVisualHelper.TryGetFlyoffRoundVisual(out mesh, out brassMat, out localOrigin);
}

/// <summary>
/// Binds the <see cref="SecurityPistol"/> body mesh, unlit black <c>Void</c> interior submesh,
/// movable <c>Slide</c> child mesh, and cached centred <c>FlyoffRound</c> casing mesh.
/// </summary>
internal static class PistolVisualHelper {
	private static Material _voidMat;
	private static Material _slideMat;
	private static Mesh _centeredFlyoffMesh;
	private static Vector3 _flyoffRoundLocalOrigin;
	private static bool _flyoffLoaded;

	/// <summary>Disposes cached unlit Void/slide materials and centred casing mesh on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		if (_voidMat != null) {
			Object.Destroy(_voidMat);
			_voidMat = null;
		}
		if (_slideMat != null) {
			Object.Destroy(_slideMat);
			_slideMat = null;
		}
		if (_centeredFlyoffMesh != null) {
			Object.Destroy(_centeredFlyoffMesh);
			_centeredFlyoffMesh = null;
		}
		_flyoffRoundLocalOrigin = Vector3.zero;
		_flyoffLoaded = false;
	}

	/// <summary>Applies the Pistol body, Void submesh material, movable Slide child, bounds, and 3D thumbnail.</summary>
	public static Sprite Apply(SecurityPistol prefab, ProjectileLauncher source) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}

		EmbeddedMeshApplicator.StripSecondaryVisuals(prefab.transform);

		Mesh pistolMesh = EquipmentTextureHelper.LoadNamedMesh("Pistol", "Pistol");
		MeshFilter mf = ComponentLookup.FindInSelfOrChildren<MeshFilter>(prefab);
		MeshRenderer mr = ComponentLookup.FindInSelfOrChildren<MeshRenderer>(prefab);
		if (pistolMesh == null || mf == null || mr == null) {
			return null;
		}

		PrefabSwatchHelper.ApplySwatch(prefab, ColorType.Black);
		Material bodyMat = prefab.PaintableMaterial ?? (mr.sharedMaterials.Length > 0 ? mr.sharedMaterials[0] : null);
		Material voidMat = GetOrCreateVoidMaterial() ?? bodyMat;

		mf.sharedMesh = pistolMesh;
		mr.sharedMaterials = BuildPistolMaterials(pistolMesh.subMeshCount, bodyMat, voidMat);

		Mesh slideMesh = EquipmentTextureHelper.LoadNamedMesh("Pistol", PistolPrefabHelper.SlideChildName);
		Material slideMat = GetOrCreateSlideMaterial() ?? bodyMat;
		MeshRenderer slideMr = AttachSlideChild(mf.transform, slideMesh, slideMat);

		MeshRenderer[] renderers = slideMr != null ? new[] { mr, slideMr } : new[] { mr };
		PrefabRegistryHelper.RebuildThingRenderers(prefab, renderers);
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

	/// <summary>Resolves the cached centred <c>FlyoffRound</c> mesh, brass material, and pistol-local spawn offset.</summary>
	public static bool TryGetFlyoffRoundVisual(out Mesh mesh, out Material brassMat, out Vector3 localOrigin) {
		mesh = null;
		brassMat = null;
		localOrigin = Vector3.zero;
		if (PrefabRegistryHelper.IsHeadless) {
			return false;
		}

		EnsureCenteredFlyoffMesh();
		brassMat = MagazineVisualHelper.GetOrCreateBrassMaterial();
		if (_centeredFlyoffMesh == null || brassMat == null) {
			return false;
		}

		mesh = _centeredFlyoffMesh;
		localOrigin = _flyoffRoundLocalOrigin;
		return true;
	}

	/// <summary>Builds the material array pairing the paintable pistol frame with unlit black interior submeshes.</summary>
	private static Material[] BuildPistolMaterials(int subMeshCount, Material bodyMat, Material voidMat) {
		if (subMeshCount <= 1) {
			return bodyMat != null ? new[] { bodyMat } : Array.Empty<Material>();
		}
		Material[] mats = new Material[subMeshCount];
		mats[0] = bodyMat;
		for (int i = 1; i < subMeshCount; i++) {
			mats[i] = voidMat;
		}
		return mats;
	}

	/// <summary>Creates or updates the movable <c>Slide</c> child mesh under <paramref name="parent"/>.</summary>
	private static MeshRenderer AttachSlideChild(Transform parent, Mesh slideMesh, Material bodyMat) {
		if (parent == null || slideMesh == null) {
			return null;
		}

		Transform existing = parent.Find(PistolPrefabHelper.SlideChildName);
		GameObject slideGo = existing != null ? existing.gameObject : new GameObject(PistolPrefabHelper.SlideChildName);
		slideGo.transform.SetParent(parent, false);
		slideGo.transform.localPosition = Vector3.zero;
		slideGo.transform.localRotation = Quaternion.identity;
		slideGo.transform.localScale = Vector3.one;
		slideGo.layer = parent.gameObject.layer;

		MeshFilter mf = slideGo.GetComponent<MeshFilter>() ?? slideGo.AddComponent<MeshFilter>();
		MeshRenderer mr = slideGo.GetComponent<MeshRenderer>() ?? slideGo.AddComponent<MeshRenderer>();
		mf.sharedMesh = slideMesh;
		if (bodyMat != null) {
			mr.sharedMaterials = new[] { bodyMat };
		}
		return mr;
	}

	/// <summary>Creates and caches the unlit black interior material used for the pistol bore and ejection cavity.</summary>
	private static Material GetOrCreateVoidMaterial() {
		if (_voidMat != null || PrefabRegistryHelper.IsHeadless) {
			return _voidMat;
		}
		Shader shader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
		if (shader == null) {
			return null;
		}
		Material mat = new(shader) {
			name = "AuthorisedPersonnel_PistolVoid",
			color = Color.black,
			hideFlags = HideFlags.HideAndDontSave
		};
		if (mat.HasProperty("_Metallic")) {
			mat.SetFloat("_Metallic", 0f);
		}
		if (mat.HasProperty("_Glossiness")) {
			mat.SetFloat("_Glossiness", 0f);
		}
		_voidMat = mat;
		return _voidMat;
	}

	/// <summary>Creates and caches the brushed-steel metallic material for the reciprocating pistol slide.</summary>
	private static Material GetOrCreateSlideMaterial() {
		if (_slideMat != null || PrefabRegistryHelper.IsHeadless) {
			return _slideMat;
		}
		_slideMat = PrefabMaterialHelper.CreateGlossyMaterial(
			"AuthorisedPersonnel_PistolSlideSteel",
			new Color(0.46f, 0.48f, 0.51f, 1f),
			metallic: 0.78f,
			glossiness: 0.58f,
			hideFlags: HideFlags.HideAndDontSave
		);
		return _slideMat;
	}

	/// <summary>Lazily centres and caches the embedded <c>FlyoffRound</c> brass casing mesh around its origin.</summary>
	private static void EnsureCenteredFlyoffMesh() {
		if (_flyoffLoaded) {
			return;
		}
		_flyoffLoaded = true;

		Mesh source = EquipmentTextureHelper.LoadNamedMesh("Pistol", "FlyoffRound");
		if (source == null) {
			return;
		}

		_centeredFlyoffMesh = EmbeddedMeshApplicator.CreateCenteredMesh(
			source,
			"AuthorisedPersonnel_FlyoffRoundCentered",
			out _flyoffRoundLocalOrigin
		);
	}
}

/// <summary>
/// Instantiates the <c>Magazine</c> hierarchy from <c>Pistol.glb.gz</c> with its 18 individual
/// brass round meshes, strips inherited card visuals, fits bounds, and renders the 3D thumbnail.
/// </summary>
internal static class MagazineVisualHelper {
	private static Material _brassMat;

	/// <summary>Disposes cached cartridge brass material on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		if (_brassMat != null) {
			Object.Destroy(_brassMat);
			_brassMat = null;
		}
	}

	/// <summary>Applies the magazine housing and 18 individual round meshes onto <paramref name="prefab"/>.</summary>
	public static Sprite Apply(PistolMagazine prefab, Item source) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}

		GameObject model = EquipmentTextureHelper.LoadModel("Pistol");
		Transform magTemplate = model != null ? PrefabRegistryHelper.FindChildByNames(model.transform, "Magazine") : null;
		if (magTemplate == null) {
			Mesh fallbackMesh = EquipmentTextureHelper.LoadNamedMesh("Pistol", "Magazine");
			return EmbeddedMeshApplicator.ApplySingleMeshWithSwatch(prefab, fallbackMesh, ColorType.Black, new Vector3(-0.62f, 0.32f, -0.71f), source);
		}

		PrefabRegistryHelper.StripMeshComponents(prefab.gameObject);
		PrefabSwatchHelper.ApplySwatch(prefab, ColorType.Black);

		GameObject magRoot = Object.Instantiate(magTemplate.gameObject, prefab.transform, false);
		magRoot.name = "MagazineModel";
		magRoot.transform.localPosition = Vector3.zero;
		// Stand the magazine upright in its own prefab space for a tight axis-aligned bounding box.
		magRoot.transform.localRotation = Quaternion.Euler(0f, 0f, -PistolPrefabHelper.MagazineRakeDegrees);
		magRoot.transform.localScale = Vector3.one;
		magRoot.SetActive(true);

		MeshRenderer[] renderers = ApplyMaterials(magRoot, prefab.PaintableMaterial);
		PrefabRegistryHelper.RebuildThingRenderers(prefab, renderers);
		PrefabRegistryHelper.FitBoundsToModel(prefab, magRoot, stripMeshColliders: true, addBoxColliderIfMissing: true);
		return PrefabThumbnailRenderer.AssignRenderedThumbnail(
			prefab,
			viewDir: new Vector3(-0.62f, 0.32f, -0.71f),
			fallbackSource: source
		);
	}

	/// <summary>Returns the shared metallic cartridge brass material used by magazine rounds and ejected casings.</summary>
	internal static Material GetOrCreateBrassMaterial() {
		if (_brassMat != null || PrefabRegistryHelper.IsHeadless) {
			return _brassMat;
		}
		_brassMat = PrefabMaterialHelper.CreateGlossyMaterial(
			"AuthorisedPersonnel_CartridgeBrass",
			new Color(0.84f, 0.67f, 0.28f, 1f),
			metallic: 0.85f,
			glossiness: 0.68f,
			hideFlags: HideFlags.HideAndDontSave
		);
		return _brassMat;
	}

	/// <summary>Assigns brass materials to individual <c>Round</c> child meshes and the housing material to the body.</summary>
	private static MeshRenderer[] ApplyMaterials(GameObject magRoot, Material housingMat) {
		Material brassMat = GetOrCreateBrassMaterial() ?? housingMat;
		MeshRenderer[] renderers = magRoot.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		for (int i = 0; i < renderers.Length; i++) {
			MeshRenderer mr = renderers[i];
			if (mr == null) continue;
			bool isRound = mr.gameObject.name.StartsWith("Round", StringComparison.OrdinalIgnoreCase);
			Material mat = isRound ? brassMat : housingMat;
			if (mat != null) {
				mr.sharedMaterials = new[] { mat };
			}
		}
		return renderers;
	}
}
