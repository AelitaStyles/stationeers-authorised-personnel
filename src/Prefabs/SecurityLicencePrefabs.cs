// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Items;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Registers the non-craftable <c>ItemSecurityLicense</c> prefab cloned from <c>AccessCardBlack</c>
/// with the embedded <c>SecurityLicense</c> GLB mesh.
/// </summary>
internal static class SecurityLicencePrefabs {
	/// <summary>Prefab name for the CHAC Security Licence item.</summary>
	public const string SecurityLicenceName = "ItemSecurityLicense";

	private static readonly Vector3 LicenseThumbnailViewDir = new(0.32f, 0.92f, 0.18f);
	private const float LicenseThumbnailRollDeg = -102f;

	/// <summary>Registers <see cref="SecurityLicense"/> into Stationeers' dynamic prefab table.</summary>
	public static void Register() {
		AccessCard source = Prefab.Find<AccessCard>("AccessCardBlack");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find AccessCardBlack template for Security Licence.");
			return;
		}

		SecurityLicence prefab = PrefabCloneHelper.CloneDormantWithSwap<AccessCard, SecurityLicence>(
			source,
			SecurityLicenceName,
			clone => PrefabLocalization.RegisterThing(
				clone.PrefabHash,
				"Security Licence",
				"ODA-backed licence required to buy restricted hardware and firmware from CHAC Security. Nominally bars contraband on the holder's outpost.\n"
					+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink
			)
		);
		if (prefab == null) {
			return;
		}

		ApplyLicenseMesh(prefab, source);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(prefab, MachineTier.TierOne, prefab.Thumbnail);
	}

	/// <summary>Swaps the embedded <c>SecurityLicense</c> mesh onto <paramref name="prefab"/> and renders its thumbnail.</summary>
	private static void ApplyLicenseMesh(SecurityLicence prefab, AccessCard source) {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}

		Mesh licenseMesh = EquipmentTextureHelper.LoadMesh("SecurityLicense");
		MeshRenderer sourceMr = ComponentLookup.FindInSelfOrChildren<MeshRenderer>(source);
		Material spaceshipsMat = sourceMr != null && sourceMr.sharedMaterials.Length > 0
			? sourceMr.sharedMaterials[0]
			: null;

		EmbeddedMeshApplicator.ApplyMeshWithMaterials(
			prefab,
			licenseMesh,
			spaceshipsMat != null ? new[] { spaceshipsMat } : null,
			LicenseThumbnailViewDir,
			fallbackSource: source,
			cameraRollDeg: LicenseThumbnailRollDeg,
			clearPaintable: false,
			padRatio: 0.06f,
			ambientLight: new Color(0.16f, 0.16f, 0.18f),
			keyLightIntensity: 1.15f
		);
	}
}
