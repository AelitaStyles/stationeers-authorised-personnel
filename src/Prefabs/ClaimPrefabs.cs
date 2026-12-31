// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using AuthorisedPersonnel.Claims;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Registers <c>Kit (Claim Flag)</c> and its four <see cref="ClaimFlag"/> height variants
/// (<c>4m</c>, <c>6m</c>, <c>8m</c>, <c>10m</c>, cloned from vanilla <c>ItemKitFlagODA</c> /
/// <c>Flag_ODA_*</c>) and <c>Motherboard (Claim)</c> (cloned from <c>MotherboardLogic</c>).
/// </summary>
internal static class ClaimPrefabs {
	/// <summary>Prefab name for the default 4m Claim Flag structure.</summary>
	public const string ClaimFlagName = "StructureClaimFlag";

	/// <summary>Prefab name for the 6m Claim Flag structure.</summary>
	public const string ClaimFlag6mName = "StructureClaimFlag6m";

	/// <summary>Prefab name for the 8m Claim Flag structure.</summary>
	public const string ClaimFlag8mName = "StructureClaimFlag8m";

	/// <summary>Prefab name for the 10m Claim Flag structure.</summary>
	public const string ClaimFlag10mName = "StructureClaimFlag10m";

	/// <summary>Prefab name for the Claim Flag constructor kit.</summary>
	public const string KitClaimFlagName = "ItemKitClaimFlag";

	/// <summary>Prefab name for the Claim Computer Motherboard.</summary>
	public const string MotherboardClaimName = "MotherboardClaim";

	private static readonly (string SourceName, string PrefabName, string DisplayName)[] FlagVariants = {
		("Flag_ODA_4m", ClaimFlagName, "Claim Flag (4m)"),
		("Flag_ODA_6m", ClaimFlag6mName, "Claim Flag (6m)"),
		("Flag_ODA_8m", ClaimFlag8mName, "Claim Flag (8m)"),
		("Flag_ODA_10m", ClaimFlag10mName, "Claim Flag (10m)")
	};

	/// <summary>Registers Claim Flag and Claim Motherboard prefabs on <c>OnPrefabsLoaded</c>.</summary>
	public static void Register() {
		RegisterClaimFlag();
		RegisterClaimMotherboard();
	}

	/// <summary>Resets cached Claim Motherboard registrar state on <c>Prefab.Clear</c>.</summary>
	public static void Reset() => ClaimMotherboardRegistrar.Reset();

	/// <summary>Clones the vanilla ODA banner flags and kit into <see cref="ClaimFlag"/> variants and <c>Kit (Claim Flag)</c>.</summary>
	private static void RegisterClaimFlag() {
		if (Prefab.Find<ClaimFlag>(ClaimFlagName) != null) {
			return;
		}
		MultiConstructor sourceKit = Prefab.Find<MultiConstructor>("ItemKitFlagODA")
			?? Prefab.Find<MultiConstructor>("ItemFlagSmall");
		if (sourceKit == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find vanilla Flag kit source prefab for Claim Flag.");
			return;
		}

		MultiConstructor kit = PrefabRegistryHelper.CloneKit(sourceKit, KitClaimFlagName, "Kit (Claim Flag)");
		if (kit == null) {
			return;
		}

		int attachedCount = RegisterClaimFlagVariants(kit);
		if (attachedCount == 0) {
			Structure fallback = Prefab.Find<Structure>("StructureFlagSmall");
			if (RegisterClaimFlagVariant(fallback, ClaimFlagName, "Claim Flag", kit)) {
				attachedCount++;
			}
		}
		if (attachedCount == 0) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find any vanilla ODA Flag source prefabs for Claim Flag.");
			return;
		}

		PrefabLocalization.RegisterThing(
			kit.PrefabHash,
			"Kit (Claim Flag)",
			"ODA outpost registry flags (4 m to 10 m). Place 3+ with a shared Claim ID to mark a perimeter.\n"
				+ AuthorisedPersonnelStationpedia.AreaClaimsGuideLink
		);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(kit, MachineTier.TierOne, sourceKit.Thumbnail);
	}

	/// <summary>Clones each vanilla ODA banner height variant and attaches it onto <paramref name="kit"/>.</summary>
	private static int RegisterClaimFlagVariants(MultiConstructor kit) {
		int count = 0;
		for (int i = 0; i < FlagVariants.Length; i++) {
			(string sourceName, string prefabName, string displayName) = FlagVariants[i];
			Structure sourceFlag = Prefab.Find<Structure>(sourceName);
			if (RegisterClaimFlagVariant(sourceFlag, prefabName, displayName, kit)) {
				count++;
			}
		}
		return count;
	}

	/// <summary>Clones a single vanilla flag <paramref name="sourceFlag"/> into a <see cref="ClaimFlag"/> and attaches it to <paramref name="kit"/>.</summary>
	private static bool RegisterClaimFlagVariant(
		Structure sourceFlag,
		string prefabName,
		string displayName,
		MultiConstructor kit
	) {
		if (sourceFlag == null) {
			return false;
		}

		ClaimFlag flagPrefab = PrefabCloneHelper.CloneDormantWithSwap<Structure, ClaimFlag>(
			sourceFlag,
			prefabName,
			clone => {
				// MultiConstructor placement (UpdatePlacement(Structure)) pitches AllowedRotations.Floor
				// structures -90 deg around X when ThingTransform.forward is horizontal. Keeping horizontal
				// forward faces allowed with Y-only rotation keeps the flagpole strictly upright.
				clone.PlacementType = PlacementSnap.Grid;
				clone.RotationAxis = RotationAxis.Y;
				clone.AllowedRotations = AllowedRotations.Wall;
				PrefabLocalization.RegisterThing(
					clone.PrefabHash,
					displayName,
					"ODA outpost registry marker. Set a Claim ID with a Labeller.\n"
						+ AuthorisedPersonnelStationpedia.AreaClaimsGuideLink
				);
			}
		);
		if (flagPrefab == null) {
			return false;
		}

		PrefabRegistryHelper.RegisterStructurePrefab(flagPrefab);
		PrefabRegistryHelper.AttachConstructable(kit, flagPrefab);
		return true;
	}

	private static readonly SwapPrefabRegistrar<LogicMotherboard, ClaimMotherboard> ClaimMotherboardRegistrar = new(
		sourceName: "MotherboardLogic",
		prefabName: MotherboardClaimName,
		displayName: "Motherboard (Claim)",
		description: "ODA outpost registry board for area claims, crew rosters, room subclaims, and contests. Requires a Satellite Dish locked to the ODA Relay.\n"
			+ AuthorisedPersonnelStationpedia.AreaClaimsGuideLink,
		accentHue: 0.0f,
		thumbnailName: "MotherboardClaim_Thumb"
	);

	/// <summary>Clones <c>MotherboardLogic</c> into <see cref="ClaimMotherboard"/>.</summary>
	private static void RegisterClaimMotherboard() => ClaimMotherboardRegistrar.Register();
}
