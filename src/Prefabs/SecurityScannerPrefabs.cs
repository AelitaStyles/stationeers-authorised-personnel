// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Structures;
using AuthorisedPersonnel.UI;
using LaunchPadBooster.Utils;
using Reagents;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Registers the single-track <see cref="SecurityScanner"/> structure, its <c>Kit (Security Scanner)</c>,
/// the <c>Circuitboard (Security Monitor)</c> remote view board, and delegates checkpoint controller registration
/// to <see cref="SecurityCheckpointPrefabs"/>.
/// </summary>
internal static class SecurityScannerPrefabs {
	/// <summary>Prefab name for the constructable Security Scanner kit.</summary>
	public const string KitSecurityScannerName = "ItemKitSecurityScanner";

	/// <summary>Prefab name for the Security Scanner track structure.</summary>
	public const string ScannerName = "StructureSecurityScanner";

	/// <summary>Prefab name for the Remote Security Monitor console circuitboard.</summary>
	public const string CircuitboardSecurityScannerName = "CircuitboardSecurityScanner";

	private static readonly CircuitboardPrefabRegistrar<SecurityScannerCircuitboardHost> MonitorBoardRegistrar = new CircuitboardPrefabRegistrar<SecurityScannerCircuitboardHost>(
		prefabName: CircuitboardSecurityScannerName,
		displayName: "Circuitboard (Security Scanner Monitor)",
		description: "Remote console for linked Security Scanners: scans, logs, category filters, and MkII security exemptions.\n"
			+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink,
		tier: MachineTier.TierOne,
		recipeFactory: () => new Recipe { Time = 5f, Energy = 500f, Gold = 2f, Copper = 2f, Silicon = 2f },
		blockConfigMode: false,
		logError: msg => AuthorisedPersonnelPlugin.Log?.LogWarning(msg)
	).WithRecipeTarget(() => SecurityPrinter.RecipeComparable);

	/// <summary>Registers the scanner track, its kit, the remote monitor board, and checkpoint controllers.</summary>
	public static void Register() {
		RegisterScannerStructureAndKit();
		MonitorBoardRegistrar.Register();
		SecurityCheckpointPrefabs.Register();
	}

	/// <summary>Disposes cached static scanner audio and logic unit meshes on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		MonitorBoardRegistrar.Reset();
		SecurityScannerVisuals.ResetStatic();
		SecurityScannerMaterials.Reset();
		LogicUnitPrefabBuilder.Reset();
	}

	/// <summary>Clones <c>StructureCompositeDoor</c> and <c>ItemKitDoor</c> into the wall-mounted Security Scanner and its kit.</summary>
	private static void RegisterScannerStructureAndKit() {
		Device sourceStructure = Prefab.Find<Device>("StructureCompositeDoor");
		MultiConstructor sourceKit = Prefab.Find<MultiConstructor>("ItemKitDoor");
		if (sourceStructure == null || sourceKit == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find StructureCompositeDoor / ItemKitDoor source prefabs for Security Scanner.");
			return;
		}

		SecurityScanner prefab = PrefabCloneHelper.CloneDormantWithSwap<Device, SecurityScanner>(
			sourceStructure,
			ScannerName,
			clone => PrefabLocalization.RegisterThing(
				clone.PrefabHash,
				"Security Scanner",
				"Wall-mounted CHAC X-ray scanner. Sweeps the cell ahead for contraband (25 W idle, 1000 W scanning).\n"
					+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink
			)
		);
		if (prefab == null) {
			return;
		}

		SecurityScannerModelBuilder.ApplyModelAndColliders(prefab, sourceStructure);
		PrefabRegistryHelper.RegisterStructurePrefab(prefab);

		MultiConstructor kit = PrefabRegistryHelper.CloneKit(sourceKit, KitSecurityScannerName, "Kit (Security Scanner)");
		if (kit == null) {
			return;
		}

		PrefabLocalization.RegisterThing(
			kit.PrefabHash,
			"Kit (Security Scanner)",
			"Builds a wall-mounted CHAC Security Scanner. Pair with a checkpoint controller and Entry/Exit doors.\n"
				+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink
		);
		PrefabRegistryHelper.AttachConstructable(kit, prefab);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(kit, MachineTier.TierOne, prefab.Thumbnail);
	}
}

/// <summary>Resolves and applies vanilla Stationeers materials onto a cloned <see cref="SecurityScanner"/> model.</summary>
internal static class SecurityScannerMaterials {
	private static readonly Color GreenTint = new(0.14f, 0.95f, 0.25f, 1f);
	private static readonly Color RedTint = new(0.95f, 0.14f, 0.10f, 1f);

	private static Material _radiationMat;
	private static Material _greenGlassMat;
	private static Material _redGlassMat;

	/// <summary>Disposes cached decal and glass materials on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		ThingLifetime.DestroyAsset(ref _radiationMat);
		ThingLifetime.DestroyAsset(ref _greenGlassMat);
		ThingLifetime.DestroyAsset(ref _redGlassMat);
	}

	/// <summary>Creates a glossy translucent emissive glass material tinted with <paramref name="tint"/>.</summary>
	public static Material CreateBeaconGlassMaterial(string materialName, Color tint, HideFlags hideFlags = HideFlags.None) =>
		PrefabMaterialHelper.CreateEmissiveGlassMaterial(materialName, tint, hideFlags: hideFlags);

	/// <summary>Remaps embedded GLB materials on <paramref name="modelRoot"/> to vanilla Stationeers materials.</summary>
	public static void Bind(SecurityScanner prefab, Device source, GameObject modelRoot) {
		ResolveVanillaMaterials(source, out Material spaceshipsMat, out Material whiteMat, out Material grayMat);
		EnsureStaticMaterials();
		if (whiteMat != null) {
			PrefabSwatchHelper.ApplySwatch(prefab, ColorType.White, whiteMat);
		}

		MeshRenderer[] renderers = modelRoot.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		for (int i = 0; i < renderers.Length; i++) {
			RemapRenderer(renderers[i], spaceshipsMat, whiteMat, grayMat);
		}
	}

	/// <summary>Lazily creates the radiation decal and green/red beacon glass materials.</summary>
	private static void EnsureStaticMaterials() {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}
		_radiationMat ??= CreateRadiationMaterial();
		_greenGlassMat ??= CreateBeaconGlassMaterial("AuthorisedPersonnel_BeaconGlassGreen", GreenTint, HideFlags.HideAndDontSave);
		_redGlassMat ??= CreateBeaconGlassMaterial("AuthorisedPersonnel_BeaconGlassRed", RedTint, HideFlags.HideAndDontSave);
	}

	/// <summary>Replaces placeholder GLB materials on <paramref name="mr"/> with resolved vanilla and custom materials.</summary>
	private static void RemapRenderer(MeshRenderer mr, Material spaceships, Material white, Material gray) {
		Material[] mats = mr.sharedMaterials;
		if (mats == null) {
			return;
		}
		Material[] remapped = new Material[mats.Length];
		for (int m = 0; m < mats.Length; m++) {
			remapped[m] = MapMaterial(mats[m], spaceships, white, gray);
		}
		mr.sharedMaterials = remapped;
	}

	/// <summary>Maps a single GLB material slot name onto its matching vanilla or custom material.</summary>
	private static Material MapMaterial(Material orig, Material spaceships, Material white, Material gray) {
		string name = orig != null ? orig.name : string.Empty;
		Material mapped = ResolveNamedMaterial(name, white, gray) ?? spaceships;
		return mapped != null ? mapped : orig;
	}

	/// <summary>Resolves named scanner submesh tokens (radiation sign, beacon lenses, white/grey trims) to materials.</summary>
	private static Material ResolveNamedMaterial(string name, Material white, Material gray) {
		if (Contains(name, "ScannerRadiation")) return _radiationMat;
		if (Contains(name, "BeaconGlassGreen")) return _greenGlassMat;
		if (Contains(name, "BeaconGlassRed")) return _redGlassMat;
		if (Contains(name, "ColorWhite")) return white;
		if (Contains(name, "ColorGray")) return gray;
		return null;
	}

	/// <summary>Performs a case-insensitive substring check for GLB material name tokens.</summary>
	private static bool Contains(string name, string token) =>
		name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;

	/// <summary>Creates the alpha-cutout material for the ISO radiation warning triangle decal.</summary>
	private static Material CreateRadiationMaterial() {
		Texture2D tex = EquipmentTextureHelper.LoadTexture("ScannerRadiationW003");
		if (tex == null) {
			return null;
		}
		Material mat = PrefabMaterialHelper.CreateCutoutDecalMaterial(
			cutoff: 0.5f,
			glossiness: 0.25f,
			metallic: 0.05f,
			hideFlags: HideFlags.HideAndDontSave
		);
		if (mat == null) {
			return null;
		}
		mat.name = "AuthorisedPersonnel_ScannerRadiationW003";
		mat.mainTexture = tex;
		return mat;
	}

	/// <summary>Extracts the shared vanilla spaceships hull material plus white and grey paint swatches from <paramref name="source"/>.</summary>
	private static void ResolveVanillaMaterials(Device source, out Material spaceships, out Material white, out Material gray) {
		spaceships = null;
		white = PrefabUtils.GetColorMaterial(ColorType.White);
		gray = PrefabUtils.GetColorMaterial(ColorType.Gray);

		MeshRenderer[] srcRenderers = source.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		for (int i = 0; i < srcRenderers.Length; i++) {
			Material[] mats = srcRenderers[i].sharedMaterials;
			if (mats == null) continue;
			for (int m = 0; m < mats.Length; m++) {
				if (mats[m] != null && mats[m].name.IndexOf("spaceships", StringComparison.OrdinalIgnoreCase) >= 0) {
					spaceships = mats[m];
					return;
				}
			}
		}
	}
}

/// <summary>
/// Replaces vanilla cloned door visuals, labels, colliders, and triggers with the embedded
/// <c>SecurityScanner</c> vertical track, a compact track collider, and inward-facing power/data ports.
/// </summary>
internal static class SecurityScannerModelBuilder {
	/// <summary>Replaces vanilla door meshes, labels, and colliders with the embedded scanner track and thumbnail.</summary>
	public static void ApplyModelAndColliders(SecurityScanner prefab, Device source) {
		PrefabRegistryHelper.StripVanillaVisualsAndTriggers(prefab);

		GameObject modelRoot = AttachEmbeddedModel(prefab);
		if (modelRoot != null) {
			SecurityScannerMaterials.Bind(prefab, source, modelRoot);
			MeshRenderer[] renderers = modelRoot.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
			MeshRenderer primary = renderers.Length > 0 ? renderers[0] : null;
			PrefabRegistryHelper.ClearVanillaBuildStateVisuals(prefab, primary, preserveLinkedObjects: false, visualizerOnAllStates: true, clearBlueprint: true);
			PrefabRegistryHelper.RebuildThingRenderers(prefab, renderers);
		}

		PrefabRegistryHelper.CollapseToSingleBuildState(prefab);
		AddTrackCollider(prefab.gameObject);
		// BlockCustom lets Walls share the same grid face with the scanner track.
		prefab.StructureCollisionType = CollisionType.BlockCustom;
		SecurityScannerConnections.ConfigurePowerStates(prefab);
		SecurityScannerConnections.Wire(prefab, modelRoot != null ? modelRoot.transform : prefab.transform);
		prefab.Bounds = new Bounds(new Vector3(0f, 0f, -0.02f), new Vector3(0.70f, 2.0f, 0.70f));

		if (!PrefabRegistryHelper.IsHeadless) {
			PrefabThumbnailRenderer.AssignRenderedThumbnail(
				prefab,
				viewDir: new Vector3(0.65f, 0.25f, -0.72f),
				fallbackSource: source
			);
		}
	}

	/// <summary>Instantiates the embedded <c>SecurityScanner</c> GLB model hierarchy under <paramref name="prefab"/>.</summary>
	private static GameObject AttachEmbeddedModel(SecurityScanner prefab) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}
		GameObject template = EquipmentTextureHelper.LoadModel("SecurityScanner");
		if (template == null) {
			return null;
		}
		GameObject clone = Object.Instantiate(template, prefab.transform, false);
		clone.name = "SecurityScannerModel";
		clone.hideFlags = HideFlags.None;
		clone.SetActive(true);
		return clone;
	}

	/// <summary>Adds a compact box collider covering only the wall-mounted scanner pillar so players can walk past it.</summary>
	private static void AddTrackCollider(GameObject root) {
		GameObject colGo = new("ScannerTrackCollider") { layer = root.layer };
		colGo.transform.SetParent(root.transform, false);
		BoxCollider col = colGo.AddComponent<BoxCollider>();
		col.center = new Vector3(0f, 0f, -0.02f);
		col.size = new Vector3(0.52f, 1.98f, 0.56f);
	}
}

/// <summary>Wires inward-facing power and data <see cref="Connection"/> ports onto a <see cref="SecurityScanner"/> prefab.</summary>
internal static class SecurityScannerConnections {
	private static readonly Vector3 PowerPortLocalPos = new(0f, -0.5f, 0.3274f);
	private static readonly Vector3 DataPortLocalPos = new(0f, 0.5f, 0.3274f);

	/// <summary>Strips the inherited door Animator and guarantees direct <c>OnOff</c> (default on) and <c>Powered</c> interactables.</summary>
	public static void ConfigurePowerStates(SecurityScanner prefab) {
		PrefabRegistryHelper.StripInheritedAnimators(prefab);
		PrefabRegistryHelper.EnsureStateInteractable(prefab, InteractableType.OnOff, "OnOff", defaultState: 1);
		PrefabRegistryHelper.EnsureStateInteractable(prefab, InteractableType.Powered, "Powered", defaultState: 0);
		prefab.CacheStates(cacheInteractables: true);
	}

	/// <summary>Clears inherited vanilla open ends and attaches power and data ports facing back into the scanner cell.</summary>
	public static void Wire(SecurityScanner prefab, Transform searchRoot) {
		if (prefab is not SmallGrid sg || searchRoot == null) {
			return;
		}

		sg.OpenEnds ??= new List<Connection>();
		sg.OpenEnds.Clear();

		WirePort(sg, searchRoot, "SphereColliderPowerConnectionTrigger", NetworkType.Power, PowerPortLocalPos);
		WirePort(sg, searchRoot, "SphereColliderDataConnectionTrigger", NetworkType.Data, DataPortLocalPos);
	}

	/// <summary>Locates or synthesises a connection marker transform and registers it as an inward-facing <see cref="Connection"/>.</summary>
	private static void WirePort(SmallGrid sg, Transform searchRoot, string triggerName, NetworkType type, Vector3 headlessLocalPos) {
		Transform tf = PrefabRegistryHelper.FindChildByNames(searchRoot, triggerName);
		if (tf == null) {
			// On headless servers the GLB visual hierarchy is skipped, so create the port marker directly.
			GameObject portGo = new(triggerName);
			tf = portGo.transform;
			tf.SetParent(sg.transform, false);
			tf.localPosition = headlessLocalPos;
		}
		// Back pillar sits at +Z; point +Z forward inward (-Z) so FacingGrid targets the scanner cell.
		tf.localRotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
		PrefabRegistryHelper.AddOpenEnd(sg, triggerName, type);
	}
}
