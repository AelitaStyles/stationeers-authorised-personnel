// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Localization2;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Api;
using AuthorisedPersonnel.Restraints;
using AuthorisedPersonnel.UI;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Structures;

/// <summary>Evaluates scan-zone placement, occupancy, and contraband detection with network Security exemptions.</summary>
internal static class SecurityScannerEvaluator {
	/// <summary>Allows placing a scanner track on the same grid face as a <see cref="Wall"/> while blocking other structures.</summary>
	public static CanConstructInfo CanConstructCell(Cell cell, Vector3 position) {
		if (cell == null) {
			return CanConstructInfo.ValidPlacement;
		}
		foreach (Structure existing in cell.AllStructures) {
			CanConstructInfo check = ValidateCellStructure(existing, position);
			if (!check.CanConstruct) {
				return check;
			}
		}
		return CanConstructInfo.ValidPlacement;
	}

	/// <summary>Checks whether a single existing structure in the target cell conflicts with scanner placement.</summary>
	private static CanConstructInfo ValidateCellStructure(Structure existing, Vector3 position) {
		if (existing == null || existing is Wall) {
			return CanConstructInfo.ValidPlacement;
		}
		if (existing.StructureCollisionType == CollisionType.BlockGrid) {
			return CanConstructInfo.InvalidPlacement(GameStrings.GridBlockedByStructure.AsString(existing.DisplayName));
		}
		if ((existing.StructureCollisionType == CollisionType.BlockFace || existing is SecurityScanner)
			&& Vector3.SqrMagnitude(existing.GetGridPosition() - position) < 0.01f) {
			return CanConstructInfo.InvalidPlacement(GameStrings.FaceBlockedByStructure.AsString(existing.DisplayName));
		}
		return CanConstructInfo.ValidPlacement;
	}

	/// <summary>Scans all humans in front of <paramref name="scanner"/>, exempting those cleared by a linked Remote Security Monitor.</summary>
	public static string Evaluate(SecurityScanner scanner, out string[] detectedItems) {
		List<Human> humans = Human.AllHumans;
		if (humans == null) {
			detectedItems = Array.Empty<string>();
			return string.Empty;
		}

		List<string> detected = new();
		string subject = string.Empty;
		CableNetwork dataNet = scanner.DataCable?.CableNetwork;
		for (int i = 0; i < humans.Count; i++) {
			Human human = humans[i];
			if (!human.IsAlive() || !scanner.IsPointInScanZone(human.Position)) {
				continue;
			}
			EvaluateHuman(scanner, dataNet, human, ref subject, detected);
		}
		detectedItems = detected.ToArray();
		return subject;
	}

	/// <summary>
	/// Evaluates a single <paramref name="human"/> inside <paramref name="scanner"/>'s scan zone for contraband
	/// and clears manual-frisk concealment. External mods (such as Mayday Medical) soft-patch this method by name
	/// using parameters <c>scanner</c> and <c>human</c>.
	/// </summary>
	private static void EvaluateHuman(
		SecurityScanner scanner,
		CableNetwork dataNet,
		Human human,
		ref string subject,
		List<string> detected
	) {
		if (string.IsNullOrEmpty(subject)) {
			subject = !string.IsNullOrEmpty(human.DisplayName) ? human.DisplayName : "Subject";
		}
		if (!SecurityScannerCircuitboardHost.IsSecurityExemptOnNetwork(dataNet, human)) {
			ContrabandApi.FindContraband(human, detected, scanner.EnabledCategories);
		}
		HandcuffManager.NotifyScannerCheckedServer(human);
	}

	/// <summary>Returns whether any alive <see cref="Human"/> is currently inside <paramref name="scanner"/>'s scan zone.</summary>
	public static bool IsAnyHumanInScanZone(SecurityScanner scanner) {
		List<Human> humans = Human.AllHumans;
		if (humans == null) {
			return false;
		}
		for (int i = 0; i < humans.Count; i++) {
			if (humans[i].IsAlive() && scanner.IsPointInScanZone(humans[i].Position)) {
				return true;
			}
		}
		return false;
	}
}
