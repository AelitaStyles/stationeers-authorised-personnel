// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Helpers for replacing cloned tool/item prefab meshes, stripping inherited secondary VFX renderers,
/// rebuilding <see cref="ThingRenderer"/> bindings, fitting bounds, and rendering thumbnails.
/// </summary>
public static class EmbeddedMeshApplicator {
	/// <summary>
	/// Destroys inherited secondary <see cref="MeshRenderer"/>s and child <see cref="ParticleSystem"/>s
	/// beneath <paramref name="root"/> (such as cloned muzzle flashes) while preserving the primary renderer.
	/// </summary>
	public static void StripSecondaryVisuals(Transform root) {
		if (root == null) {
			return;
		}
		MeshRenderer primary = ComponentLookup.FindInSelfOrChildren<MeshRenderer>(root);
		MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		for (int i = 0; i < renderers.Length; i++) {
			MeshRenderer mr = renderers[i];
			if (mr == null || mr == primary) {
				continue;
			}
			if (mr.transform != root) {
				Object.DestroyImmediate(mr.gameObject);
			} else {
				Object.DestroyImmediate(mr);
			}
		}

		ParticleSystem[] particles = root.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
		for (int i = 0; i < particles.Length; i++) {
			if (particles[i] != null && particles[i].transform != root) {
				Object.DestroyImmediate(particles[i].gameObject);
			}
		}
	}

	/// <summary>
	/// Clones <paramref name="source"/> with its vertices translated so its bounding-box centre sits at
	/// local origin, outputting the original <paramref name="boundsCenter"/> offset.
	/// </summary>
	public static Mesh CreateCenteredMesh(Mesh source, string meshName, out Vector3 boundsCenter) {
		boundsCenter = source.bounds.center;
		Vector3[] srcVerts = source.vertices;
		Vector3[] centeredVerts = new Vector3[srcVerts.Length];
		for (int i = 0; i < srcVerts.Length; i++) {
			centeredVerts[i] = srcVerts[i] - boundsCenter;
		}

		Mesh clone = Object.Instantiate(source);
		clone.name = meshName;
		clone.hideFlags = HideFlags.HideAndDontSave;
		clone.vertices = centeredVerts;
		clone.RecalculateBounds();
		return clone;
	}

	/// <summary>
	/// Binds <paramref name="mesh"/> and <paramref name="materials"/> onto <paramref name="prefab"/>'s
	/// primary renderer, rebuilds <see cref="ThingRenderer"/>s, fits bounds/colliders, and renders a 3D thumbnail.
	/// </summary>
	public static Sprite ApplyMeshWithMaterials(
		Thing prefab,
		Mesh mesh,
		Material[] materials,
		Vector3 thumbnailViewDir,
		Thing fallbackSource = null,
		float cameraRollDeg = 0f,
		bool clearPaintable = true,
		float padRatio = 0.04f,
		Color? ambientLight = null,
		float keyLightIntensity = 1.18f
	) {
		if (PrefabRegistryHelper.IsHeadless || prefab == null || mesh == null) {
			return null;
		}
		MeshFilter mf = ComponentLookup.FindInSelfOrChildren<MeshFilter>(prefab);
		MeshRenderer mr = ComponentLookup.FindInSelfOrChildren<MeshRenderer>(prefab);
		if (mf == null || mr == null) {
			return null;
		}

		if (clearPaintable) {
			prefab.PaintableMaterial = null;
			prefab.CustomColor = new ColorSwatch();
		}

		mf.sharedMesh = mesh;
		if (materials != null && materials.Length > 0) {
			mr.sharedMaterials = materials;
		}

		PrefabRegistryHelper.RebuildThingRenderers(prefab, mr);
		PrefabRegistryHelper.FitBoundsToModel(prefab, mf.gameObject, stripMeshColliders: true, addBoxColliderIfMissing: true);
		return PrefabThumbnailRenderer.AssignRenderedThumbnail(
			prefab,
			viewDir: thumbnailViewDir,
			cameraRollDeg: cameraRollDeg,
			padRatio: padRatio,
			ambientLight: ambientLight,
			fallbackSource: fallbackSource,
			keyLightIntensity: keyLightIntensity
		);
	}

	/// <summary>
	/// Binds a single-material <paramref name="mesh"/> onto <paramref name="prefab"/>, applies
	/// <paramref name="colorType"/>, rebuilds <see cref="Thing.Renderers"/>, fits bounds, and renders a 3D thumbnail.
	/// </summary>
	public static Sprite ApplySingleMeshWithSwatch(
		Thing prefab,
		Mesh mesh,
		ColorType colorType,
		Vector3 viewDir,
		Thing fallbackSource = null,
		float cameraRollDeg = 0f
	) {
		if (PrefabRegistryHelper.IsHeadless || prefab == null || mesh == null) {
			return null;
		}
		MeshFilter mf = ComponentLookup.FindInSelfOrChildren<MeshFilter>(prefab);
		MeshRenderer mr = ComponentLookup.FindInSelfOrChildren<MeshRenderer>(prefab);
		if (mf == null || mr == null) {
			return null;
		}

		PrefabSwatchHelper.ApplySwatch(prefab, colorType);
		Material mat = ResolvePrimaryMaterial(prefab, mr);
		mf.sharedMesh = mesh;
		if (mat != null) {
			mr.sharedMaterials = new[] { mat };
		}

		PrefabRegistryHelper.RebuildThingRenderers(prefab, mr);
		PrefabRegistryHelper.FitBoundsToModel(
			prefab,
			mf.gameObject,
			stripMeshColliders: true,
			addBoxColliderIfMissing: true
		);
		return PrefabThumbnailRenderer.AssignRenderedThumbnail(
			prefab,
			viewDir: viewDir,
			cameraRollDeg: cameraRollDeg,
			fallbackSource: fallbackSource
		);
	}

	private static Material ResolvePrimaryMaterial(Thing prefab, MeshRenderer mr) {
		if (prefab.PaintableMaterial != null) {
			return prefab.PaintableMaterial;
		}
		Material[] shared = mr.sharedMaterials;
		return shared != null && shared.Length > 0 ? shared[0] : null;
	}
}
