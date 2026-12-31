// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Shared <see cref="EmbeddedAssetPack"/> accessor for AuthorisedPersonnel's embedded meshes and textures.
/// </summary>
internal static class EquipmentTextureHelper {
	private static EmbeddedAssetPack _assets;

	/// <summary>Loads an embedded texture by stem from <c>Assets/Build/Textures/</c>.</summary>
	public static Texture2D LoadTexture(string stem) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}
		_assets ??= new EmbeddedAssetPack(typeof(AuthorisedPersonnelPlugin).Assembly);
		return _assets.LoadTexture($"Textures/{stem}", stem);
	}

	/// <summary>Loads an embedded GLB template <see cref="GameObject"/> by stem.</summary>
	public static GameObject LoadModel(string stem) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}
		_assets ??= new EmbeddedAssetPack(typeof(AuthorisedPersonnelPlugin).Assembly);
		return _assets.LoadModel(stem);
	}

	/// <summary>Loads an embedded GLB mesh with root-relative transforms baked in.</summary>
	public static Mesh LoadMesh(string stem) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}
		_assets ??= new EmbeddedAssetPack(typeof(AuthorisedPersonnelPlugin).Assembly);
		return _assets.LoadMesh(stem);
	}

	/// <summary>Loads a specific named child mesh from a multi-object embedded GLB with root-relative transforms baked in.</summary>
	public static Mesh LoadNamedMesh(string modelStem, string nodeName) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}
		_assets ??= new EmbeddedAssetPack(typeof(AuthorisedPersonnelPlugin).Assembly);
		return _assets.LoadNamedMesh(modelStem, nodeName);
	}

	/// <summary>Loads an embedded audio clip by stem from <c>Assets/Build/Audio/</c>.</summary>
	public static AudioClip LoadAudioClip(string stem) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}
		_assets ??= new EmbeddedAssetPack(typeof(AuthorisedPersonnelPlugin).Assembly);
		return _assets.LoadAudioClip($"Audio/{stem}", stem);
	}

	/// <summary>Unloads cached embedded textures and meshes on prefab teardown.</summary>
	public static void Reset() {
		_assets?.Unload();
	}
}
