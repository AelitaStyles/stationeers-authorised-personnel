// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Compat;
using AuthorisedPersonnel.Restraints;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Save data for <see cref="ClaimFlag"/> persisting its Claim ID and optional simple text.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;ClaimFlagSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(ClaimFlagSaveData))]
public class ClaimFlagSaveData : StructureSaveData {
	/// <summary>Claim ID (<c>1..9999</c>) this flag belongs to, or <c>0</c> if unassigned.</summary>
	[XmlElement]
	public int ClaimId { get; set; }

	/// <summary>Optional simple custom text displayed when Signage is not installed.</summary>
	[XmlElement]
	public string FlagText { get; set; } = string.Empty;
}

/// <summary>
/// Boundary marker flag cloned from vanilla <c>ItemKitFlagODA</c> / <c>Flag_ODA_*</c>.
/// Three or more flags sharing a <see cref="ClaimId"/> define an arbitrary XZ polygon for
/// a <see cref="ClaimMotherboard"/>.
/// </summary>
public class ClaimFlag : Flag {
	private int _claimId;
	private string _flagText = string.Empty;

	/// <summary>Claim ID (<c>1..9999</c>) this flag belongs to, or <c>0</c> if unassigned.</summary>
	public int ClaimId => _claimId;

	/// <summary>Optional simple custom text displayed on the flag tooltip/name.</summary>
	public string FlagText => _flagText;

	/// <inheritdoc />
	public override void Awake() {
		base.Awake();
		if (GameManager.GameState != GameState.None) {
			AreaClaimRegistry.RegisterFlag(this);
		}
	}

	/// <inheritdoc />
	public override void OnDestroy() {
		AreaClaimRegistry.UnregisterFlag(this);
		base.OnDestroy();
	}

	/// <summary>Applies a validated Claim ID and optional text, marking polygons dirty and syncing shared claim banner designs.</summary>
	public void ApplyClaimData(int claimId, string flagText) {
		int clamped = claimId > 0 && claimId <= 9999 ? claimId : 0;
		string cleanText = XmlSanitiser.SanitiseLabel(flagText, 32);

		int previousClaimId = _claimId;
		bool claimIdChanged = clamped != _claimId;
		bool changed = claimIdChanged || !string.Equals(cleanText, _flagText, System.StringComparison.Ordinal);
		_claimId = clamped;
		_flagText = cleanText;

		if (!string.IsNullOrEmpty(_flagText)) {
			CustomName = _flagText;
		} else if (_claimId > 0) {
			ClaimMotherboard board = AreaClaimRegistry.FindBoardByClaimId(_claimId);
			CustomName = board != null && !string.IsNullOrEmpty(board.ClaimName)
				? $"{board.ClaimName} (#{_claimId})"
				: $"Claim #{_claimId}";
		} else {
			CustomName = string.Empty;
		}

		if (changed) {
			AreaClaimRegistry.MarkFlagsDirty();
		}
		if (claimIdChanged && GameManager.GameState == GameState.Running) {
			SignageClaimFlagCompat.SyncAssignedFlagDesign(this, previousClaimId);
		}
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText() ?? new StringBuilder();
		sb.AppendLine(_claimId > 0 ? $"Claim: #{_claimId}" : "Claim: Unassigned");
		if (!string.IsNullOrEmpty(_flagText)) {
			sb.AppendLine(_flagText);
		}
		if (SignageClaimFlagCompat.IsAvailable) {
			sb.AppendLine("Shift + Labeller: Edit Banner");
		}
		return sb;
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData data = new ClaimFlagSaveData();
		InitialiseSaveData(ref data);
		return data;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is ClaimFlagSaveData flagData) {
			flagData.ClaimId = _claimId;
			flagData.FlagText = _flagText ?? string.Empty;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData savedData) {
		base.DeserializeSave(savedData);
		if (savedData is ClaimFlagSaveData flagData) {
			ApplyClaimData(flagData.ClaimId, flagData.FlagText);
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteInt32(_claimId);
		writer.WriteString(_flagText ?? string.Empty);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		int claimId = reader.ReadInt32();
		string flagText = reader.ReadString() ?? string.Empty;
		ApplyClaimData(claimId, flagText);
	}
}

/// <summary>
/// Intercepts <see cref="Labeller.Rename"/> on <see cref="ClaimFlag"/> to open Delightful Diegetics'
/// diegetic Labeller picker when installed, or <see cref="ClaimFlagModal"/> standalone.
/// </summary>
[HarmonyPatch]
internal static class ClaimFlagLabellerPatch {
	/// <summary>Intercepts vanilla Labeller renaming on a <see cref="ClaimFlag"/> to open the claim selector instead.</summary>
	[HarmonyPatch(typeof(Labeller), nameof(Labeller.Rename))]
	[HarmonyPrefix]
	[HarmonyPriority(Priority.First)]
	private static bool Labeller_Rename_Prefix(Labeller __instance, Thing thing) {
		if (thing is not ClaimFlag flag || !flag.IsAlive()) {
			return true;
		}
		if (GameManager.IsBatchMode) {
			return false;
		}

		Human holder = __instance != null ? __instance.RootParentHuman : Human.LocalHuman;
		if (HandcuffManager.IsCuffed(holder) || !AreaClaimRegistry.CanModifyClaimFlag(flag, holder)) {
			return false;
		}

		bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
		if (shiftHeld && SignageClaimFlagCompat.TryOpenBannerEditor(flag)) {
			return false;
		}

		List<ClaimMotherboard> boards = new();
		AreaClaimRegistry.CollectActiveBoards(boards);
		if (TryOpenDiegeticPicker(__instance, flag, holder, boards)) {
			return false;
		}

		ClaimFlagModal.Show(flag);
		return false;
	}

	/// <summary>Populates eligible claims and opens Delightful Diegetics' diegetic Labeller option picker if installed.</summary>
	private static bool TryOpenDiegeticPicker(Labeller labeller, ClaimFlag flag, Human holder, List<ClaimMotherboard> boards) {
		List<(long Id, string Label, bool IsSelected)> options = new(boards.Count + 1) {
			(0L, "Unassigned", flag.ClaimId == 0)
		};
		for (int i = 0; i < boards.Count; i++) {
			ClaimMotherboard b = boards[i];
			if (b.ClaimId != flag.ClaimId && !b.IsClaimMember(holder)) {
				continue;
			}
			string label = string.IsNullOrEmpty(b.ClaimName) ? $"#{b.ClaimId}" : $"#{b.ClaimId} {b.ClaimName}";
			options.Add((b.ClaimId, label, flag.ClaimId == b.ClaimId));
		}

		return DelightfulDiegeticsLabellerCompat.TryOpenOptionPicker(
			labeller,
			"CLAIM",
			options,
			selectedId => AreaClaimNetwork.RequestSetFlag(flag, (int)selectedId, flag.FlagText)
		);
	}
}
