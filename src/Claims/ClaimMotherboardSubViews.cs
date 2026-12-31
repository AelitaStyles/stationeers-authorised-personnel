// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using Stationeers.ScreenKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Claims;

/// <summary>Built widget references for <see cref="ClaimSetupSection"/>.</summary>
internal readonly struct ClaimSetupWidgets {
	public readonly Transform Host;
	public readonly ScreenInlineInput IdInput;
	public readonly ScreenInlineInput NameInput;
	public readonly ScreenInlineInput AdminInput;
	public readonly ScreenInlineInput UserInput;
	public readonly TextMeshProUGUI StatusLabel;
	public readonly Button DissolveBtn;

	public ClaimSetupWidgets(
		Transform host,
		ScreenInlineInput idInput,
		ScreenInlineInput nameInput,
		ScreenInlineInput adminInput,
		ScreenInlineInput userInput,
		TextMeshProUGUI statusLabel,
		Button dissolveBtn
	) {
		Host = host;
		IdInput = idInput;
		NameInput = nameInput;
		AdminInput = adminInput;
		UserInput = userInput;
		StatusLabel = statusLabel;
		DissolveBtn = dissolveBtn;
	}
}

/// <summary>Builds the compact two-row identity and access-mask form embedded inside the Status tab.</summary>
internal static class ClaimSetupSectionLayout {
	public static ClaimSetupWidgets Build(Transform host, Action onDissolve, Action onSave) {
		GameObject idRow = ScreenBuilder.CreateRow(host, "IdentityRow", height: 42f, spacing: 6f);
		GameObject idCol = ScreenBuilder.CreateColumn(idRow.transform, "ClaimIdCol", width: 76f, spacing: 2f);
		ScreenInlineInput idInput = ClaimUiChrome.CreateCompactField(idCol.transform, "CLAIM ID", "1", 4, onSave);
		GameObject nameCol = ScreenBuilder.CreateColumn(idRow.transform, "ClaimNameCol", width: -1f, spacing: 2f);
		ScreenInlineInput nameInput = ClaimUiChrome.CreateCompactField(nameCol.transform, "NAME", "Outpost", 32, onSave);

		GameObject maskRow = ScreenBuilder.CreateRow(host, "MasksRow", height: 42f, spacing: 6f);
		GameObject adminCol = ScreenBuilder.CreateColumn(maskRow.transform, "AdminMaskCol", width: -1f, spacing: 2f);
		ScreenInlineInput adminInput = ClaimUiChrome.CreateCompactField(adminCol.transform, "ADMIN MASK", "01-00**", 8, onSave);
		GameObject userCol = ScreenBuilder.CreateColumn(maskRow.transform, "UserMaskCol", width: -1f, spacing: 2f);
		ScreenInlineInput userInput = ClaimUiChrome.CreateCompactField(userCol.transform, "USER MASK", "01-****", 8, onSave);

		TextMeshProUGUI status = ScreenFormHelpers.CreateStatusBanner(host);
		ScreenFormHelpers.CreateSpacer(host);

		GameObject footer = ScreenBuilder.CreateRow(host, "SetupActions", height: 28f, spacing: 6f);
		Button dissolveBtn = ScreenButtonBuilder.CreateCompactButton(footer.transform, "DISSOLVE", onDissolve, width: 96f, height: 28f, fontSize: 11f, variant: ScreenVariant.Danger);
		ScreenFormHelpers.CreateSpacer(footer.transform);
		ScreenButtonBuilder.CreateCompactButton(footer.transform, "SAVE", onSave, width: 96f, height: 28f, fontSize: 11.5f, variant: ScreenVariant.Light);

		return new ClaimSetupWidgets(host, idInput, nameInput, adminInput, userInput, status, dissolveBtn);
	}
}

/// <summary>Validation and field-sync helpers backing <see cref="ClaimSetupSection"/>.</summary>
internal static class ClaimSetupFormHelper {
	public static void RefreshFields(ClaimMotherboard board, ClaimSetupWidgets w) {
		w.IdInput.SetValue(board.ClaimId.ToString(CultureInfo.InvariantCulture));
		w.NameInput.SetValue(board.ClaimName ?? string.Empty);

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(board.AccessTarget);
		w.AdminInput.SetValue(rule.AdminMask.IsSet ? rule.AdminMask.ToString() : string.Empty);
		w.UserInput.SetValue(rule.UserMask.IsSet ? rule.UserMask.ToString() : string.Empty);
		UpdateDissolveButton(board, w);
	}

	public static void UpdateDissolveButton(ClaimMotherboard board, ClaimSetupWidgets w) {
		ulong localId = ClaimMotherboard.ResolveActorClientId(InventoryManager.ParentHuman);
		bool isMember = localId != 0UL && board.ContainsMember(localId);
		bool show = ClaimUiFormatting.CanDissolveClaim(board.Status, board.IsServerClaim, board.IsContestLive, board.Members.Count, isMember);
		if (w.DissolveBtn.gameObject.activeSelf != show) {
			w.DissolveBtn.gameObject.SetActive(show);
		}
	}

	public static bool TryValidateSave(
		ClaimMotherboard board,
		ClaimSetupWidgets w,
		Human actor,
		out int claimId,
		out AccessMask adminMask,
		out AccessMask userMask,
		out string error
	) {
		claimId = 0;
		adminMask = AccessMask.None;
		userMask = AccessMask.None;
		error = string.Empty;

		if (!DeviceLockRegistry.CanAdminister(board.AccessTarget, actor)) {
			error = "ADMIN REQUIRED";
			return false;
		}
		if (!TryValidateClaimId(board, w.IdInput.Value, out claimId, out error)) {
			return false;
		}
		if (!AccessMask.TryParse(w.AdminInput.Value ?? string.Empty, out adminMask)) {
			error = "INVALID ADMIN MASK";
			return false;
		}
		if (!AccessMask.TryParse(w.UserInput.Value ?? string.Empty, out userMask)) {
			error = "INVALID USER MASK";
			return false;
		}
		return true;
	}

	private static bool TryValidateClaimId(ClaimMotherboard board, string rawId, out int claimId, out string error) {
		error = string.Empty;
		if (!int.TryParse((rawId ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out claimId)
			|| claimId <= 0 || claimId > 9999) {
			error = "INVALID CLAIM ID";
			return false;
		}
		if (claimId == board.ClaimId) {
			return true;
		}
		if (board.ContestedWithClaimId > 0 || board.PendingContestFromClaimId > 0) {
			error = "CONTEST ACTIVE";
			return false;
		}
		if (AreaClaimRegistry.IsClaimIdTakenByOther(claimId, board)) {
			error = "CLAIM ID IN USE";
			return false;
		}
		return true;
	}
}

/// <summary>
/// Embedded Claim ID, display name, MkII Admin/User mask, and Dissolve form rendered beneath
/// live telemetry in the left pane of <see cref="ClaimStatusTabView"/>.
/// </summary>
internal sealed class ClaimSetupSection {
	private readonly ClaimMotherboard _board;
	private readonly ScreenDialogOverlay _dialog;
	private readonly Action _onChanged;
	private readonly ClaimSetupWidgets _w;
	private readonly ClaimTimedStatus _status;

	public ClaimSetupSection(Transform host, ClaimMotherboard board, ScreenDialogOverlay dialog, Action onChanged) {
		_board = board;
		_dialog = dialog;
		_onChanged = onChanged;
		_w = ClaimSetupSectionLayout.Build(host, ConfirmDissolve, OnSave);
		_status = new ClaimTimedStatus(_w.StatusLabel);
	}

	/// <summary>Loads the board's current Claim ID, name, and MkII lock masks into the inline inputs.</summary>
	public void Open() {
		_status.Clear();
		ClaimSetupFormHelper.RefreshFields(_board, _w);
	}

	/// <summary>Ticks the transient status banner and keeps Dissolve visibility synced.</summary>
	public void Tick() {
		_status.Tick();
		ClaimSetupFormHelper.UpdateDissolveButton(_board, _w);
	}

	/// <summary>Releases keyboard focus from all inline inputs.</summary>
	public void BlurInputs() {
		_w.IdInput.Blur();
		_w.NameInput.Blur();
		_w.AdminInput.Blur();
		_w.UserInput.Blur();
	}

	private void ConfirmDissolve() {
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		BlurInputs();
		_dialog.ShowConfirm(
			$"DISSOLVE CLAIM #{_board.ClaimId}",
			"Clears roster, leases, and locks.",
			"DISSOLVE",
			() => AreaClaimNetwork.RequestContestAction(_board, ClaimContestAction.Dissolve, 0, outcome => {
				if (_w.Host == null) {
					return;
				}
				if (outcome.Accepted) {
					ClaimSetupFormHelper.RefreshFields(_board, _w);
					_onChanged?.Invoke();
				}
				_status.ShowOutcome(outcome);
			}),
			ScreenVariant.Danger
		);
	}

	private void OnSave() {
		Human actor = InventoryManager.ParentHuman;
		if (!ClaimSetupFormHelper.TryValidateSave(_board, _w, actor, out int claimId, out AccessMask adminMask, out AccessMask userMask, out string error)) {
			_status.Show(error, ScreenTheme.VariantDanger);
			return;
		}

		BlurInputs();
		AreaClaimNetwork.RequestSetClaimConfig(_board, claimId, _w.NameInput.Value ?? string.Empty, outcome => {
			if (_w.Host == null) {
				return;
			}
			if (outcome.Accepted) {
				AuthorisedPersonnelNetwork.RequestSetDeviceRule(_board.AccessTarget, actor, new DeviceAccessRule(adminMask, userMask));
				_onChanged?.Invoke();
			}
			_status.ShowOutcome(outcome);
		});
	}
}
