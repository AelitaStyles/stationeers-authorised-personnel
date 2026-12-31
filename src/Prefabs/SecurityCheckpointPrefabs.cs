// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Structures;
using AuthorisedPersonnel.UI;
using Reagents;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Registers the <c>Circuitboard (Security Scanner Control)</c> console board and the headless
/// <c>Kit (Security Scanner Controller)</c> logic unit (Split + Compact variants via
/// <see cref="LogicUnitPrefabBuilder"/>).
/// </summary>
internal static class SecurityCheckpointPrefabs {
	/// <summary>Prefab name for the Security Checkpoint console circuitboard.</summary>
	public const string CircuitboardSecurityCheckpointName = "CircuitboardSecurityCheckpoint";

	/// <summary>Prefab name for the constructable Security Checkpoint Chip kit.</summary>
	public const string KitSecurityCheckpointChipName = "ItemKitSecurityCheckpointChip";

	/// <summary>Prefab name for the Split Power + Data headless Security Checkpoint chip.</summary>
	public const string CheckpointChipSplitName = "StructureSecurityCheckpointChip";

	/// <summary>Prefab name for the Compact joined Power &amp; Data headless Security Checkpoint chip.</summary>
	public const string CheckpointChipCompactName = "StructureSecurityCheckpointChipCompact";

	/// <summary>Registers both the checkpoint console circuitboard and the headless logic chip kit.</summary>
	public static void Register() {
		RegisterCheckpointCircuitboard();
		RegisterCheckpointLogicChipKit();
	}

	/// <summary>Clones <c>CircuitboardGasDisplay</c> into the Security Scanner Control console circuitboard.</summary>
	private static void RegisterCheckpointCircuitboard() {
		Circuitboard source = Prefab.Find<Circuitboard>("CircuitboardGasDisplay");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find CircuitboardGasDisplay template for Security Checkpoint Circuitboard.");
			return;
		}

		SecurityCheckpointCircuitboard board = PrefabCloneHelper.CloneDormantWithSwap<Circuitboard, SecurityCheckpointCircuitboard>(
			source,
			CircuitboardSecurityCheckpointName,
			clone => PrefabLocalization.RegisterThing(
				clone.PrefabHash,
				"Circuitboard (Security Scanner Control)",
				"Walk-up console board interlocking Entry and Exit doors around a Security Scanner.\n"
					+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink
			)
		);
		if (board == null) {
			return;
		}

		board.gameObject.AddComponent<SecurityCheckpointCircuitboardHost>();
		StandaloneCircuitboardHelper.Register(CircuitboardSecurityCheckpointName, blockConfigMode: false);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(board, MachineTier.TierOne);
	}

	/// <summary>Builds the Split and Compact wall-mounted Security Scanner Controller logic chips and their kit.</summary>
	private static void RegisterCheckpointLogicChipKit() {
		MultiConstructor sourceKit = Prefab.Find<MultiConstructor>("ItemKitLogicProcessor");
		if (sourceKit == null || Prefab.Find<Structure>("StructureLogicReader") == null) {
			return;
		}

		SecurityCheckpointLogicChip split = BuildChipVariant(
			CheckpointChipSplitName,
			"Security Scanner Controller",
			LogicConnectionMode.SplitPowerAndData
		);
		SecurityCheckpointLogicChip compact = BuildChipVariant(
			CheckpointChipCompactName,
			"Security Scanner Controller (Compact)",
			LogicConnectionMode.JoinedPowerAndData
		);
		if (split == null || compact == null) {
			return;
		}

		MultiConstructor kit = PrefabRegistryHelper.CloneKit(sourceKit, KitSecurityCheckpointChipName, "Kit (Security Scanner Controller)");
		if (kit == null) {
			return;
		}

		kit.Constructables ??= new List<Structure>();
		kit.Constructables.Clear();
		kit.Constructables.Add(split);
		kit.Constructables.Add(compact);

		PrefabLocalization.RegisterThing(
			kit.PrefabHash,
			"Kit (Security Scanner Controller)",
			"Builds Split or Compact wall controllers that interlock Entry and Exit doors around a Security Scanner.\n"
				+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink
		);

		Sprite thumb = split.Thumbnail ?? sourceKit.Thumbnail;
		PrefabRegistryHelper.RegisterCraftableDynamicThing(kit, MachineTier.TierOne, thumb);
	}

	/// <summary>Builds one <see cref="SecurityCheckpointLogicChip"/> variant via <see cref="LogicUnitPrefabBuilder"/>.</summary>
	private static SecurityCheckpointLogicChip BuildChipVariant(
		string prefabName,
		string displayName,
		LogicConnectionMode connectionMode
	) {
		LogicUnitSpec spec = new() {
			PrefabName = prefabName,
			DisplayName = displayName,
			Description = "Interlocks Entry and Exit doors around a Security Scanner. Link devices with a Screwdriver.\n"
				+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink,
			FaceplateTitle = "SCANNER",
			ConnectionMode = connectionMode,
			Screws = new[] {
				new LogicScrewSpec(InteractableType.Button1, "EntryDoor", "ENT"),
				new LogicScrewSpec(InteractableType.Button2, "ExitDoor", "EXT"),
				new LogicScrewSpec(InteractableType.Button3, "Scanner", "SCN")
			}
		};
		return LogicUnitPrefabBuilder.Build<SecurityCheckpointLogicChip>(spec);
	}
}
