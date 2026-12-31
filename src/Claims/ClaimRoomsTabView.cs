// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using AuthorisedPersonnel.Access;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Claims;

/// <summary>Built widget references for <see cref="ClaimRoomsTabView"/>.</summary>
internal readonly struct ClaimRoomsTabWidgets {
	public readonly GameObject Root;
	public readonly RectTransform ListContent;
	public readonly ScreenEmptyState EmptyState;
	public readonly TextMeshProUGUI EditorHeader;
	public readonly TextMeshProUGUI StatusLabel;
	public readonly ScreenInlineInput LabelInput;
	public readonly ScreenInlineInput MaskInput;
	public readonly TextMeshProUGUI ExpiryValueLabel;
	public readonly TextMeshProUGUI ExpiryCaption;
	public readonly Button MergeBtn;
	public readonly Button ClearBtn;
	public readonly Button SaveBtn;

	public ClaimRoomsTabWidgets(
		GameObject root,
		RectTransform listContent,
		ScreenEmptyState emptyState,
		TextMeshProUGUI editorHeader,
		TextMeshProUGUI statusLabel,
		ScreenInlineInput labelInput,
		ScreenInlineInput maskInput,
		TextMeshProUGUI expiryValueLabel,
		TextMeshProUGUI expiryCaption,
		Button mergeBtn,
		Button clearBtn,
		Button saveBtn
	) {
		Root = root;
		ListContent = listContent;
		EmptyState = emptyState;
		EditorHeader = editorHeader;
		StatusLabel = statusLabel;
		LabelInput = labelInput;
		MaskInput = maskInput;
		ExpiryValueLabel = expiryValueLabel;
		ExpiryCaption = expiryCaption;
		MergeBtn = mergeBtn;
		ClearBtn = clearBtn;
		SaveBtn = saveBtn;
	}
}

/// <summary>Builds the split-pane room list and lease editor layout for <see cref="ClaimRoomsTabView"/>.</summary>
internal static class ClaimRoomsTabLayout {
	public static ClaimRoomsTabWidgets Build(
		Transform parent,
		Action<int> onStepExpiry,
		Action onToggleMerge,
		Action onClear,
		Action onSave
	) {
		GameObject root = ScreenBuilder.CreateColumn(parent, "RoomsTab", width: -1f, spacing: 6f);

		(RectTransform leftPane, RectTransform rightPane) = ScreenLayoutBuilder.CreateSplitPane(
			root.transform,
			name: "RoomsSplit",
			leftWeight: 0.38f,
			leftMinWidth: 195f,
			leftPreferredWidth: 230f,
			rightMinWidth: 290f,
			rightPreferredWidth: 380f,
			panePadding: 8,
			paneSpacing: 5f,
			gap: 6f
		);

		(_, RectTransform listContent, _, _) = ScreenListBuilder.Create(leftPane, height: -1f, showFrame: false, showStepButtons: false, itemSpacing: 3f);
		ScreenEmptyState empty = ScreenListBuilder.CreateEmptyStateHandle(listContent, "No rooms");

		TextMeshProUGUI editorHeader = ClaimUiChrome.CreateSectionLabel(rightPane, "ROOM", height: 18f);
		editorHeader.color = ScreenTheme.TextPrimary;
		editorHeader.fontSize = 12.5f;

		TextMeshProUGUI status = ScreenFormHelpers.CreateStatusBanner(rightPane);
		ScreenInlineInput labelInput = ClaimUiChrome.CreateCompactField(rightPane, "LABEL", "Bay 1", 24, onSave);
		ScreenInlineInput maskInput = ClaimUiChrome.CreateCompactField(rightPane, "TENANT MASK", "04-12**", 8, onSave);
		TextMeshProUGUI expiryValue = ScreenButtonBuilder.CreateStepperRow(rightPane, "EXPIRY", "Permanent", onStepExpiry, height: 26f, buttonWidth: 28f, spacing: 4f);
		TextMeshProUGUI expiryCaption = ScreenLayoutBuilder.CreateFooterLabel(rightPane, "Permanent", fontSize: 10.5f, height: 14f, color: ScreenTheme.TextMuted);

		GameObject mergeRow = ScreenBuilder.CreateRow(rightPane, "RoomMergeRow", height: 24f, spacing: 6f);
		TextMeshProUGUI mergeLbl = UiPrimitives.CreateLabel(mergeRow.transform, "ALLOW MERGE", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		mergeLbl.enableWordWrapping = false;
		mergeLbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(mergeLbl.gameObject.AddComponent<LayoutElement>(), 24f, flexibleWidth: 1f);
		Button mergeBtn = ScreenButtonBuilder.CreateCompactButton(mergeRow.transform, "OFF", onToggleMerge, width: 64f, height: 24f, fontSize: 10.5f, variant: ScreenVariant.Neutral);

		ScreenFormHelpers.CreateSpacer(rightPane);
		GameObject actions = ScreenBuilder.CreateRow(rightPane, "RoomActions", height: 28f, spacing: 6f);
		Button clearBtn = ScreenButtonBuilder.CreateCompactButton(actions.transform, "CLEAR", onClear, width: -1f, height: 28f, fontSize: 11f, variant: ScreenVariant.Neutral, flexWidth: true);
		Button saveBtn = ScreenButtonBuilder.CreateCompactButton(actions.transform, "SAVE", onSave, width: -1f, height: 28f, fontSize: 11f, variant: ScreenVariant.Light, flexWidth: true);

		return new ClaimRoomsTabWidgets(root, listContent, empty, editorHeader, status, labelInput, maskInput, expiryValue, expiryCaption, mergeBtn, clearBtn, saveBtn);
	}

	public static void AddRoomRow(RectTransform listContent, string title, string tag, Color tagColor, bool selected, Action onClick) {
		Button row = ScreenListBuilder.CreateItem(listContent, title, onClick, selected: selected, height: 26f, fontSize: 12f);
		if (!string.IsNullOrEmpty(tag)) {
			ScreenListBuilder.AttachRightTag(row, tag, selected, tagWidth: 68f, color: tagColor);
		}
	}
}

/// <summary>List population, change-signature, and formatting helpers for <see cref="ClaimRoomsTabView"/>.</summary>
internal static class ClaimRoomsListHelper {
	public static long RefreshAndSelect(ClaimMotherboard board, List<long> roomIds, long currentSelected, int currentDay) {
		board.ReconcileSubclaimsAuthoritative();
		AreaClaimRegistry.CollectRoomsInClaim(board.ClaimId, roomIds);
		for (int i = roomIds.Count - 1; i >= 0; i--) {
			long id = roomIds[i];
			if (!board.TryGetSubclaim(id, out _) && ClaimSubclaimLifecycle.IsLiveRoomCoveredBySubclaims(id, board.Subclaims)) {
				roomIds.RemoveAt(i);
			}
		}
		for (int i = 0; i < board.Subclaims.Count; i++) {
			long id = board.Subclaims[i].RoomId;
			if (!roomIds.Contains(id)) {
				roomIds.Add(id);
			}
		}
		ClaimUiFormatting.SortRoomIds(roomIds, board.Subclaims, currentDay);
		if (roomIds.Count == 0) {
			return 0L;
		}
		return roomIds.Contains(currentSelected) ? currentSelected : roomIds[0];
	}

	public static string FormatEditorHeader(ClaimMotherboard board, long roomId) {
		int cellCount = board.TryGetSubclaim(roomId, out RoomSubclaim sub) && sub.HasSnapshottedCells
			? sub.Cells.Count
			: AreaClaimRegistry.GetRoomGridCount(roomId);
		string volume = ClaimUiFormatting.FormatRoomVolume(cellCount);
		return string.IsNullOrEmpty(volume) ? $"ROOM #{roomId}" : $"ROOM #{roomId}  |  {volume}";
	}

	public static void RenderMergeButton(Button btn, bool allowMerge) {
		ScreenButtonBuilder.SetLabel(btn, allowMerge ? "ON" : "OFF");
		ScreenButtonBuilder.SetVariant(btn, allowMerge ? ScreenVariant.Success : ScreenVariant.Neutral);
	}

	public static string BuildSignature(StringBuilder sb, ClaimMotherboard board, List<long> roomIds, long selectedRoomId, int currentDay) {
		sb.Clear();
		sb.Append(selectedRoomId).Append('|').Append(board.FlagCount < 3 ? '0' : '1').Append('|').Append(currentDay).Append('|');
		for (int i = 0; i < roomIds.Count; i++) {
			long id = roomIds[i];
			sb.Append(id).Append(':');
			if (board.TryGetSubclaim(id, out RoomSubclaim sub)) {
				sb.Append(sub.Label).Append(':').Append(sub.ExpiryDay);
			} else {
				sb.Append(AreaClaimRegistry.GetRoomGridCount(id));
			}
			sb.Append(';');
		}
		return sb.ToString();
	}

	public static void PopulateRows(
		ClaimMotherboard board,
		ClaimRoomsTabWidgets w,
		List<long> roomIds,
		long selectedRoomId,
		int currentDay,
		Action<long> onSelect
	) {
		ScreenListBuilder.ClearRows(w.ListContent, w.EmptyState);
		if (roomIds.Count == 0) {
			w.EmptyState.Show(board.FlagCount < 3 ? "Need 3+ flags" : "No rooms");
			return;
		}
		w.EmptyState.Hide();

		for (int i = 0; i < roomIds.Count; i++) {
			long roomId = roomIds[i];
			bool selected = roomId == selectedRoomId;
			bool hasLease = board.TryGetSubclaim(roomId, out RoomSubclaim sub);
			string title = hasLease && !string.IsNullOrEmpty(sub.Label)
				? UiTextFormatter.EscapeRichText(sub.Label)
				: $"Room #{roomId}";
			(string tag, Color tagColor) = ResolveRowTag(roomId, hasLease, sub, currentDay, selected);
			ClaimRoomsTabLayout.AddRoomRow(w.ListContent, title, tag, tagColor, selected, () => onSelect(roomId));
		}
	}

	private static (string Tag, Color Color) ResolveRowTag(long roomId, bool hasLease, RoomSubclaim sub, int currentDay, bool selected) {
		if (hasLease) {
			bool active = sub.IsActiveOnDay(currentDay);
			Color color = ScreenTheme.TextDark;
			if (!selected) {
				color = active ? UiTheme.TextSuccess : UiTheme.TextWarning;
			}
			return (active ? "LEASED" : "EXPIRED", color);
		}
		string volume = ClaimUiFormatting.FormatRoomVolume(AreaClaimRegistry.GetRoomGridCount(roomId));
		if (string.IsNullOrEmpty(volume)) {
			return (string.Empty, ScreenTheme.TextMuted);
		}
		return (volume, selected ? ScreenTheme.TextDark : ScreenTheme.TextMuted);
	}
}

/// <summary>
/// Split-pane vanilla Room subclaims tab inside <see cref="ClaimMotherboardScreenHost"/>:
/// scrollable room list on the left (leased rooms pinned first) and preset-driven lease editor on the right.
/// </summary>
internal sealed class ClaimRoomsTabView {
	private readonly ClaimMotherboard _board;
	private readonly List<long> _roomIds = new();
	private readonly StringBuilder _sigBuilder = new();
	private readonly ClaimRoomsTabWidgets _w;
	private readonly ClaimTimedStatus _status;

	private long _selectedRoomId;
	private int _draftExpiryDay;
	private bool _draftAllowMerge;
	private RoomLeasePreset _draftPreset = RoomLeasePreset.Permanent;
	private string _lastListSignature = string.Empty;

	/// <summary>Root column GameObject for the Rooms tab.</summary>
	public GameObject Root => _w.Root;

	/// <summary>Builds the master-detail room list and lease editor beneath <paramref name="parent"/>.</summary>
	public ClaimRoomsTabView(Transform parent, ClaimMotherboard board) {
		_board = board;
		_w = ClaimRoomsTabLayout.Build(parent, StepExpiry, OnToggleMerge, OnClear, OnSave);
		_status = new ClaimTimedStatus(_w.StatusLabel);
	}

	/// <summary>Refreshes room discovery and loads the selected room into the editor when opening the tab.</summary>
	public void Open() {
		_status.Clear();
		_lastListSignature = string.Empty;
		RefreshRoomList();
		LoadSelectedRoom();
		RebuildListIfChanged();
	}

	/// <summary>Refreshes the left room list without disturbing active text inputs.</summary>
	public void Render() {
		_status.Tick();
		bool hadRooms = _roomIds.Count > 0;
		RefreshRoomList();
		if (!hadRooms && _roomIds.Count > 0) {
			LoadSelectedRoom();
		}
		RebuildListIfChanged();
		if (_selectedRoomId != 0L) {
			RefreshExpiryDisplay();
		}
	}

	/// <summary>Releases keyboard focus from room editor inline inputs.</summary>
	public void BlurInputs() {
		_w.LabelInput.Blur();
		_w.MaskInput.Blur();
	}

	private void RefreshRoomList() =>
		_selectedRoomId = ClaimRoomsListHelper.RefreshAndSelect(_board, _roomIds, _selectedRoomId, (int)WorldManager.DaysPast);

	private void SelectRoom(long roomId) {
		if (_selectedRoomId == roomId) {
			return;
		}
		_selectedRoomId = roomId;
		_status.Clear();
		BlurInputs();
		LoadSelectedRoom();
		_lastListSignature = string.Empty;
		RebuildListIfChanged();
	}

	private void LoadSelectedRoom() {
		bool hasRoom = _selectedRoomId != 0L;
		_w.MergeBtn.interactable = hasRoom;
		_w.ClearBtn.interactable = hasRoom;
		_w.SaveBtn.interactable = hasRoom;
		if (!hasRoom) {
			_w.EditorHeader.text = "NO ROOM";
			_w.LabelInput.SetValue(string.Empty);
			_w.MaskInput.SetValue(string.Empty);
			_draftExpiryDay = 0;
			_draftAllowMerge = false;
			_draftPreset = RoomLeasePreset.Permanent;
			ClaimRoomsListHelper.RenderMergeButton(_w.MergeBtn, false);
			RefreshExpiryDisplay();
			return;
		}

		_w.EditorHeader.text = ClaimRoomsListHelper.FormatEditorHeader(_board, _selectedRoomId);

		int currentDay = (int)WorldManager.DaysPast;
		if (_board.TryGetSubclaim(_selectedRoomId, out RoomSubclaim sub)) {
			_w.LabelInput.SetValue(sub.Label ?? string.Empty);
			_w.MaskInput.SetValue(sub.TenantMask ?? string.Empty);
			_draftExpiryDay = sub.ExpiryDay;
			_draftAllowMerge = sub.AllowMerge;
			_draftPreset = ClaimUiFormatting.DetectLeasePreset(sub.ExpiryDay, currentDay);
		} else {
			_w.LabelInput.SetValue(string.Empty);
			_w.MaskInput.SetValue(string.Empty);
			_draftExpiryDay = 0;
			_draftAllowMerge = false;
			_draftPreset = RoomLeasePreset.Permanent;
		}
		ClaimRoomsListHelper.RenderMergeButton(_w.MergeBtn, _draftAllowMerge);
		RefreshExpiryDisplay();
	}

	private void StepExpiry(int delta) {
		if (_selectedRoomId == 0L) {
			return;
		}
		int currentDay = (int)WorldManager.DaysPast;
		_draftPreset = ClaimUiFormatting.StepLeasePreset(_draftPreset, delta);
		_draftExpiryDay = ClaimUiFormatting.ComputeLeaseExpiryDay(_draftPreset, currentDay);
		RefreshExpiryDisplay();
	}

	private void RefreshExpiryDisplay() {
		int currentDay = (int)WorldManager.DaysPast;
		_w.ExpiryValueLabel.text = ClaimUiFormatting.FormatLeaseStepperLabel(_draftExpiryDay, currentDay);
		bool showRange = _draftExpiryDay > 0 && _draftExpiryDay >= currentDay;
		_w.ExpiryCaption.gameObject.SetActive(showRange);
		if (showRange) {
			_w.ExpiryCaption.text = ClaimUiFormatting.FormatLeaseCaption(_draftExpiryDay, currentDay);
		}
	}

	private void RebuildListIfChanged() {
		int currentDay = (int)WorldManager.DaysPast;
		string sig = ClaimRoomsListHelper.BuildSignature(_sigBuilder, _board, _roomIds, _selectedRoomId, currentDay);
		if (sig == _lastListSignature) {
			return;
		}
		_lastListSignature = sig;
		ClaimRoomsListHelper.PopulateRows(_board, _w, _roomIds, _selectedRoomId, currentDay, SelectRoom);
	}

	private void OnToggleMerge() {
		if (_selectedRoomId == 0L) {
			return;
		}
		_draftAllowMerge = !_draftAllowMerge;
		ClaimRoomsListHelper.RenderMergeButton(_w.MergeBtn, _draftAllowMerge);
	}

	private void OnSave() {
		if (_selectedRoomId == 0L) {
			return;
		}
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		string maskText = (_w.MaskInput.Value ?? string.Empty).Trim();
		if (!AccessMask.TryParse(maskText, out AccessMask mask) || !mask.IsSet) {
			_status.Show("INVALID MASK", ScreenTheme.VariantDanger);
			return;
		}

		BlurInputs();
		AreaClaimNetwork.RequestSetSubclaim(
			_board,
			_selectedRoomId,
			remove: false,
			_w.LabelInput.Value ?? string.Empty,
			mask.Pattern,
			_draftExpiryDay,
			_draftAllowMerge,
			HandleMutationOutcome
		);
	}

	private void OnClear() {
		if (_selectedRoomId == 0L) {
			return;
		}
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		BlurInputs();
		AreaClaimNetwork.RequestSetSubclaim(_board, _selectedRoomId, remove: true, string.Empty, string.Empty, 0, allowMerge: false, outcome => {
			if (outcome.Accepted && _w.Root != null) {
				_w.MaskInput.SetValue(string.Empty);
				_draftExpiryDay = 0;
				_draftAllowMerge = false;
				_draftPreset = RoomLeasePreset.Permanent;
				ClaimRoomsListHelper.RenderMergeButton(_w.MergeBtn, false);
				RefreshExpiryDisplay();
			}
			HandleMutationOutcome(outcome);
		});
	}

	private void HandleMutationOutcome(ClaimActionOutcome outcome) {
		if (_w.Root == null) {
			return;
		}
		_status.ShowOutcome(outcome);
		_lastListSignature = string.Empty;
		RebuildListIfChanged();
	}
}
