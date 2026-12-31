// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Items;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Binds embedded GLB meshes and vanilla + Pharmacode materials onto cloned MkII and Cracking cards.
/// </summary>
internal static class CardMeshHelper {
	// Tilted portrait framing matching vanilla Access Card icons (metal strip bottom-left, crisp 3D bevel edge).
	private static readonly Vector3 CardThumbnailViewDir = new(0.32f, 0.92f, 0.18f);
	private const float CardThumbnailRollDeg = -102f;

	private static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");
	private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
	private static readonly int ColorId = Shader.PropertyToID("_Color");

	/// <summary>Swaps the embedded GLB mesh onto <paramref name="prefab"/>, rebuilds its renderers, and renders its thumbnail.</summary>
	public static Sprite ApplyCustomCardMesh(AccessCardMkII prefab, AccessCard source, string meshStem, bool hasBarcodeSubmesh) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}

		Mesh customMesh = EquipmentTextureHelper.LoadMesh(meshStem);
		MeshFilter mf = ComponentLookup.FindInSelfOrChildren<MeshFilter>(prefab);
		MeshRenderer mr = ComponentLookup.FindInSelfOrChildren<MeshRenderer>(prefab);
		if (customMesh == null || mf == null || mr == null) {
			return null;
		}

		ResolveSourceMaterials(prefab, source, out Material spaceshipsMat, out Material paintableMat);
		mf.sharedMesh = customMesh;

		Material barcodeMat = hasBarcodeSubmesh ? CreatePreviewBarcodeMaterial(prefab) : null;
		mr.sharedMaterials = hasBarcodeSubmesh
			? new[] { spaceshipsMat, paintableMat, barcodeMat }
			: new[] { spaceshipsMat, spaceshipsMat };

		PrefabRegistryHelper.RebuildThingRenderers(prefab, mr);
		PrefabRegistryHelper.FitBoundsToModel(
			prefab,
			mf.gameObject,
			stripMeshColliders: true,
			addBoxColliderIfMissing: true
		);
		return RenderCrispCardThumbnail(prefab, source, spaceshipsMat, paintableMat, barcodeMat);
	}

	/// <summary>Renders a crisp 512 px 3D card thumbnail with tuned matte material overrides and disposes temporary clones.</summary>
	private static Sprite RenderCrispCardThumbnail(
		AccessCardMkII prefab,
		AccessCard source,
		Material spaceshipsMat,
		Material paintableMat,
		Material barcodeMat
	) {
		List<Material> tempMats = new();
		try {
			return PrefabThumbnailRenderer.AssignRenderedThumbnail(
				prefab,
				viewDir: CardThumbnailViewDir,
				cameraRollDeg: CardThumbnailRollDeg,
				padRatio: 0.06f,
				renderSize: 512,
				softShadows: true,
				ambientLight: new Color(0.16f, 0.16f, 0.18f),
				fallbackSource: source,
				materialOverride: mat => CreateThumbMaterial(mat, spaceshipsMat, paintableMat, barcodeMat, tempMats),
				keyLightIntensity: 1.15f
			);
		} finally {
			for (int i = 0; i < tempMats.Count; i++) {
				if (tempMats[i] != null) {
					Object.DestroyImmediate(tempMats[i]);
				}
			}
		}
	}

	/// <summary>Creates a temporary material clone with reduced specular glare for clean inventory card thumbnails.</summary>
	private static Material CreateThumbMaterial(
		Material original,
		Material spaceshipsMat,
		Material paintableMat,
		Material barcodeMat,
		List<Material> tempMats
	) {
		if (original == null) {
			return null;
		}
		Material clone = new(original);
		tempMats.Add(clone);

		if (original == paintableMat) {
			SetMatProps(clone, glossiness: 0.08f, metallic: 0f, tint: Color.white);
		} else if (original == spaceshipsMat) {
			SetMatProps(clone, glossiness: 0.14f, metallic: 0.05f, tint: new Color(0.60f, 0.61f, 0.64f, 1f));
		} else if (original == barcodeMat) {
			SetMatProps(clone, glossiness: 0.04f, metallic: 0f, tint: Color.white);
		}
		return clone;
	}

	/// <summary>Applies glossiness, metallic, and albedo tint values to a temporary thumbnail material.</summary>
	private static void SetMatProps(Material mat, float glossiness, float metallic, Color tint) {
		if (mat.HasProperty(GlossinessId)) {
			mat.SetFloat(GlossinessId, glossiness);
		}
		if (mat.HasProperty(MetallicId)) {
			mat.SetFloat(MetallicId, metallic);
		}
		if (mat.HasProperty(ColorId)) {
			mat.SetColor(ColorId, tint);
		}
	}

	/// <summary>Resolves the metallic and paintable base materials from the vanilla card prefab.</summary>
	private static void ResolveSourceMaterials(AccessCardMkII prefab, AccessCard source, out Material spaceshipsMat, out Material paintableMat) {
		MeshRenderer sourceMr = ComponentLookup.FindInSelfOrChildren<MeshRenderer>(source);
		Material[] sourceMats = sourceMr != null ? sourceMr.sharedMaterials : null;
		spaceshipsMat = sourceMats != null && sourceMats.Length > 0 ? sourceMats[0] : null;

		if (prefab.PaintableMaterial != null) {
			paintableMat = prefab.PaintableMaterial;
		} else if (sourceMats != null && sourceMats.Length > 1) {
			paintableMat = sourceMats[1];
		} else {
			paintableMat = spaceshipsMat;
		}
	}

	/// <summary>Creates a sample Pharmacode material for prefab thumbnail rendering.</summary>
	private static Material CreatePreviewBarcodeMaterial(AccessCardMkII prefab) {
		Material mat = PrefabMaterialHelper.CreateMatteMaterial(prefab, "AuthorisedPersonnelBarcodePreviewMat", glossiness: 0.05f, metallic: 0f);
		if (mat == null) {
			return null;
		}

		mat.mainTexture = AccessBarcodeGenerator.GetOrCreate(new AccessCode(41337), prefab.CustomColor);
		PrefabClothingHelper.TrackAsset(mat);
		return mat;
	}
}
