// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using LaunchPadBooster.Utils;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Weapons;
using AuthorisedPersonnel.Items;
using Reagents;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Registers AuthorisedPersonnel's security tools and weapons (Baton, Taser, Taser Cartridge,
/// Security Pistol, and Pistol Magazine).
/// </summary>
internal static class SecurityWeaponPrefabs {
	/// <summary>Prefab name for the non-lethal Security Baton.</summary>
	public const string SecurityBatonName = "ItemSecurityBaton";

	/// <summary>Prefab name for the battery-powered non-lethal Taser.</summary>
	public const string TaserName = "ItemTaser";

	/// <summary>Prefab name for the 5-shot replaceable Taser Cartridge.</summary>
	public const string TaserCartridgeName = "ItemTaserCartridge";

	/// <summary>Prefab name for the semi-automatic Security Pistol.</summary>
	public const string SecurityPistolName = "ItemSecurityPistol";

	/// <summary>Prefab name for the 18-round Pistol Magazine.</summary>
	public const string PistolMagazineName = "ItemPistolMagazine";

	/// <summary>Registers all security tool and weapon prefabs.</summary>
	public static void Register() {
		RegisterSecurityBaton();
		SecurityRangedWeaponPrefabs.Register();
		HandcuffsPrefabs.Register();
	}

	/// <summary>Resets cached weapon audio and VFX resources on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		SecurityBatonAudio.Reset();
		SecurityRangedWeaponPrefabs.Reset();
		HandcuffsPrefabs.Reset();
	}

	/// <summary>Clones <c>ItemCrowbar</c> into <see cref="SecurityBaton"/> with the embedded <c>Baton</c> GLB mesh.</summary>
	private static void RegisterSecurityBaton() {
		Crowbar source = Prefab.Find<Crowbar>(PrefabNames.Crowbar);
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find ItemCrowbar source prefab for Security Baton.");
			return;
		}

		SecurityBaton prefab = PrefabCloneHelper.CloneDormantWithSwap<Crowbar, SecurityBaton>(
			source,
			SecurityBatonName,
			clone => PrefabLocalization.RegisterThing(
				clone.PrefabHash,
				"Security Baton",
				"Unpowered CHAC baton. Incapacitates in three hits; fits in toolbelt slots.\n"
					+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
			)
		);

		if (prefab == null) {
			return;
		}

		prefab.AllowSelfUse = true;
		prefab.AllowForwardCursor = true;
		prefab.GripType = HandPosition.PistolGrip;
		PrefabRegistryHelper.RegisterCraftableDynamicThing(
			prefab,
			MachineTier.TierOne,
			BatonVisualHelper.ApplyMesh(prefab, source)
		);
	}
}

/// <summary>Registers the Taser, Taser Cartridge, Security Pistol, and Pistol Magazine prefabs.</summary>
internal static class SecurityRangedWeaponPrefabs {
	/// <summary>Registers ranged security weapon and ammunition prefabs.</summary>
	public static void Register() {
		RegisterTaserCartridge();
		RegisterTaser();
		RegisterPistolMagazine();
		RegisterSecurityPistol();
	}

	/// <summary>Resets cached ranged weapon VFX and mesh resources on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		TaserEffects.Reset();
		TaserPrefabHelper.Reset();
		PistolEffects.Reset();
		PistolPrefabHelper.Reset();
	}

	/// <summary>Clones <c>FlareGun</c> into <see cref="Taser"/> with battery + cartridge slots and a live back LCD.</summary>
	private static void RegisterTaser() {
		ProjectileLauncher source = Prefab.Find<ProjectileLauncher>("FlareGun");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find FlareGun source prefab for Taser.");
			return;
		}

		Taser prefab = PrefabCloneHelper.CloneDormantWithSwap<ProjectileLauncher, Taser>(
			source,
			SecurityWeaponPrefabs.TaserName,
			clone => PrefabLocalization.RegisterThing(
				clone.PrefabHash,
				"Taser",
				"Battery-powered CHAC stun weapon taking a 5-shot Taser Cartridge. Sparks ignite flammable gas, short in water, and drain Droid batteries.\n"
					+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
			)
		);

		if (prefab == null) {
			return;
		}

		prefab.GripType = HandPosition.PistolGrip;
		prefab.LocalOffSetInHand = Vector3.zero;
		TaserPrefabHelper.ConfigureTaserSlotsAndPower(prefab);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(
			prefab,
			MachineTier.TierOne,
			TaserPrefabHelper.ApplyTaserMesh(prefab, source)
		);
	}

	/// <summary>Clones <c>AccessCardBlack</c> into <see cref="TaserCartridge"/> with the embedded <c>Cartridge</c> mesh.</summary>
	private static void RegisterTaserCartridge() {
		Item source = Prefab.Find<Item>("AccessCardBlack");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find source item prefab for Taser Cartridge.");
			return;
		}

		TaserCartridge prefab = PrefabCloneHelper.CloneDormantWithSwap<Item, TaserCartridge>(
			source,
			SecurityWeaponPrefabs.TaserCartridgeName,
			clone => PrefabLocalization.RegisterThing(
				clone.PrefabHash,
				"Taser Cartridge",
				"5-shot probe cartridge for the Taser.\n"
					+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
			)
		);

		if (prefab == null) {
			return;
		}

		prefab.SlotType = Slot.Class.None;
		PrefabRegistryHelper.RegisterCraftableDynamicThing(
			prefab,
			MachineTier.TierOne,
			TaserPrefabHelper.ApplyTaserCartridgeMesh(prefab, source)
		);
	}

	/// <summary>Clones <c>FlareGun</c> into <see cref="SecurityPistol"/> with a visible 18-round magazine slot.</summary>
	private static void RegisterSecurityPistol() {
		ProjectileLauncher source = Prefab.Find<ProjectileLauncher>("FlareGun");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find FlareGun source prefab for Security Pistol.");
			return;
		}

		SecurityPistol prefab = PrefabCloneHelper.CloneDormantWithSwap<ProjectileLauncher, SecurityPistol>(
			source,
			SecurityWeaponPrefabs.SecurityPistolName,
			clone => PrefabLocalization.RegisterThing(
				clone.PrefabHash,
				"Security Pistol",
				"Printable CHAC semi-auto pistol taking 18-round magazines. Ricochets off metal at shallow angles, damages glass, pipes, tanks, and suits, ignites flammable gas, and kicks in low gravity.\n"
					+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
			)
		);

		if (prefab == null) {
			return;
		}

		prefab.GripType = HandPosition.PistolGrip;
		prefab.LocalOffSetInHand = Vector3.zero;
		PistolPrefabHelper.ConfigurePistolSlot(prefab);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(
			prefab,
			MachineTier.TierOne,
			PistolPrefabHelper.ApplyPistolMesh(prefab, source)
		);
	}

	/// <summary>Clones <c>AccessCardBlack</c> into <see cref="PistolMagazine"/> with the embedded <c>Magazine</c> mesh.</summary>
	private static void RegisterPistolMagazine() {
		Item source = Prefab.Find<Item>("AccessCardBlack");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find source item prefab for Pistol Magazine.");
			return;
		}

		PistolMagazine prefab = PrefabCloneHelper.CloneDormantWithSwap<Item, PistolMagazine>(
			source,
			SecurityWeaponPrefabs.PistolMagazineName,
			clone => PrefabLocalization.RegisterThing(
				clone.PrefabHash,
				"Pistol Magazine (18rd)",
				"18-round magazine for the Security Pistol.\n"
					+ AuthorisedPersonnelStationpedia.AccessAndEquipmentGuideLink
			)
		);

		if (prefab == null) {
			return;
		}

		prefab.SlotType = Slot.Class.None;
		PrefabRegistryHelper.RegisterCraftableDynamicThing(
			prefab,
			MachineTier.TierOne,
			PistolPrefabHelper.ApplyMagazineMesh(prefab, source)
		);
	}
}

/// <summary>Binds the embedded <c>Baton</c> mesh and black swatch onto <see cref="SecurityBaton"/>.</summary>
internal static class BatonVisualHelper {
	/// <summary>Applies the baton mesh, black swatch, bounds, and 3D thumbnail onto <paramref name="prefab"/>.</summary>
	public static Sprite ApplyMesh(SecurityBaton prefab, Crowbar source) =>
		EmbeddedMeshApplicator.ApplySingleMeshWithSwatch(
			prefab,
			EquipmentTextureHelper.LoadMesh("Baton"),
			ColorType.Black,
			new Vector3(-0.62f, 0.30f, 0.72f),
			source,
			cameraRollDeg: 35f
		);
}
