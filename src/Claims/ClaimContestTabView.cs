// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Inventory;
using AuthorisedPersonnel.Access;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Claims;

/// <summary>Built widget references for <see cref="ClaimContestTabView"/>.</summary>
internal readonly struct ClaimContestTabWidgets {
	public readonly GameObject Root;
	public readonly GameObject IncomingBanner;
	public readonly TextMeshProUGUI IncomingText;
	public readonly RectTransform RivalListContent;
	public readonly ScreenEmptyState EmptyState;
	public readonly TextMeshProUGUI TargetLabel;
	public readonly TextMeshProUGUI TargetVal;
	public readonly TextMeshProUGUI PerimeterVal;
	public readonly TextMeshProUGUI ProtectionVal;
	public readonly GameObject TimerRow;
	public readonly TextMeshProUGUI TimerLabel;
	public readonly TextMeshProUGUI TimerVal;
	public readonly TextMeshProUGUI StatusLabel;
	public readonly Button ChallengeBtn;
	public readonly Button CeasefireBtn;
	public readonly Button SeizeBtn;
	public readonly Button DissolveBtn;

	public ClaimContestTabWidgets(
		GameObject root,
		GameObject incomingBanner,
		TextMeshProUGUI incomingText,
		RectTransform rivalListContent,
		ScreenEmptyState emptyState,
		TextMeshProUGUI targetLabel,
		TextMeshProUGUI targetVal,
		TextMeshProUGUI perimeterVal,
		TextMeshProUGUI protectionVal,
		GameObject timerRow,
		TextMeshProUGUI timerLabel,
		TextMeshProUGUI timerVal,
		TextMeshProUGUI statusLabel,
		Button challengeBtn,
		Button ceasefireBtn,
		Button seizeBtn,
		Button dissolveBtn
	) {
		Root = root;
		IncomingBanner = incomingBanner;
		IncomingText = incomingText;
		RivalListContent = rivalListContent;
		EmptyState = emptyState;
		TargetLabel = targetLabel;
		TargetVal = targetVal;
		PerimeterVal = perimeterVal;
		ProtectionVal = protectionVal;
		TimerRow = timerRow;
		TimerLabel = timerLabel;
		TimerVal = timerVal;
		StatusLabel = statusLabel;
		ChallengeBtn = challengeBtn;
		CeasefireBtn = ceasefireBtn;
		SeizeBtn = seizeBtn;
		DissolveBtn = dissolveBtn;
	}
}

/// <summary>Builds the incoming alert banner, rival list, and detail pane for <see cref="ClaimContestTabView"/>.</summary>
internal static class ClaimContestTabLayout {
	public static ClaimContestTabWidgets Build(
		Transform parent,
		Action onAcceptIncoming,
		Action onDismissIncoming,
		Action onChallengeSelected,
		Action onCeasefire,
		Action onSeize,
		Action onDissolve
	) {
		GameObject root = ScreenBuilder.CreateColumn(parent, "ContestTab", width: -1f, spacing: 6f);

		GameObject incomingBanner = ScreenLayoutBuilder.CreateWellBar(root.transform, "IncomingChallengeBar", height: 30f, spacing: 6f);
		TextMeshProUGUI incomingText = UiPrimitives.CreateLabel(incomingBanner.transform, "Incoming challenge", 11.5f, UiTheme.TextWarning, FontStyles.Bold);
		incomingText.enableWordWrapping = false;
		incomingText.overflowMode = TextOverflowModes.Ellipsis;
		incomingText.raycastTarget = false;
		UiPrimitives.SetFixedHeight(incomingText.gameObject.AddComponent<LayoutElement>(), 22f, flexibleWidth: 1f);
		ScreenButtonBuilder.CreateCompactButton(incomingBanner.transform, "ACCEPT", onAcceptIncoming, width: 72f, height: 22f, fontSize: 10.5f, variant: ScreenVariant.Warning);
		ScreenButtonBuilder.CreateCompactButton(incomingBanner.transform, "DISMISS", onDismissIncoming, width: 72f, height: 22f, fontSize: 10.5f, variant: ScreenVariant.Neutral);
		incomingBanner.SetActive(false);

		(RectTransform leftPane, RectTransform rightPane) = ScreenLayoutBuilder.CreateSplitPane(
			root.transform,
			name: "ContestSplit",
			leftWeight: 0.42f,
			leftMinWidth: 205f,
			leftPreferredWidth: 250f,
			rightMinWidth: 270f,
			rightPreferredWidth: 360f,
			panePadding: 8,
			paneSpacing: 5f,
			gap: 6f
		);

		(_, RectTransform rivalListContent, _, _) = ScreenListBuilder.Create(leftPane, height: -1f, showFrame: false, showStepButtons: false, itemSpacing: 3f);
		ScreenEmptyState empty = ScreenListBuilder.CreateEmptyStateHandle(rivalListContent, "No other claims");

		(TextMeshProUGUI targetLbl, TextMeshProUGUI targetVal) = ScreenDisplayBuilder.CreateCompactMetricRow(rightPane, "TARGET", "-");
		(_, TextMeshProUGUI perimeterVal) = ScreenDisplayBuilder.CreateCompactMetricRow(rightPane, "PERIMETER", "-");
		(_, TextMeshProUGUI protectionVal) = ScreenDisplayBuilder.CreateCompactMetricRow(rightPane, "PROTECTION", "FULL");
		(TextMeshProUGUI timerLbl, TextMeshProUGUI timerVal) = ScreenDisplayBuilder.CreateCompactMetricRow(rightPane, "TIMER", "-");
		GameObject timerRow = timerLbl.transform.parent.gameObject;
		timerRow.SetActive(false);

		TextMeshProUGUI status = ScreenFormHelpers.CreateStatusBanner(rightPane);
		ScreenFormHelpers.CreateSpacer(rightPane);

		GameObject actions = ScreenBuilder.CreateRow(rightPane, "ContestActions", height: 28f, spacing: 6f);
		Button challengeBtn = ScreenButtonBuilder.CreateCompactButton(actions.transform, "CHALLENGE", onChallengeSelected, width: -1f, height: 28f, fontSize: 11f, variant: ScreenVariant.Warning, flexWidth: true);
		Button ceasefireBtn = ScreenButtonBuilder.CreateCompactButton(actions.transform, "CEASEFIRE", onCeasefire, width: -1f, height: 28f, fontSize: 11f, variant: ScreenVariant.Light, flexWidth: true);
		Button seizeBtn = ScreenButtonBuilder.CreateCompactButton(actions.transform, "SEIZE", onSeize, width: -1f, height: 28f, fontSize: 11f, variant: ScreenVariant.Warning, flexWidth: true);
		Button dissolveBtn = ScreenButtonBuilder.CreateCompactButton(actions.transform, "DISSOLVE", onDissolve, width: -1f, height: 28f, fontSize: 11f, variant: ScreenVariant.Danger, flexWidth: true);

		return new ClaimContestTabWidgets(
			root, incomingBanner, incomingText, rivalListContent, empty,
			targetLbl, targetVal, perimeterVal, protectionVal, timerRow, timerLbl, timerVal, status,
			challengeBtn, ceasefireBtn, seizeBtn, dissolveBtn);
	}

	public static void AddRivalRow(RectTransform listContent, string title, string tag, Color tagColor, bool selected, Action onClick) {
		Button row = ScreenListBuilder.CreateItem(listContent, title, onClick, selected: selected, height: 26f, fontSize: 12f);
		if (!string.IsNullOrEmpty(tag)) {
			ScreenListBuilder.AttachRightTag(row, tag, selected, tagWidth: 74f, color: tagColor);
		}
	}
}

/// <summary>Rival claim discovery, list rendering, and detail-pane updates for <see cref="ClaimContestTabView"/>.</summary>
internal static class ClaimContestListHelper {
	public static int RefreshRivals(ClaimMotherboard self, List<ClaimMotherboard> rivals, int currentSelectedId) {
		rivals.Clear();
		List<ClaimMotherboard> all = new();
		AreaClaimRegistry.CollectActiveBoards(all);
		for (int i = 0; i < all.Count; i++) {
			ClaimMotherboard candidate = all[i];
			if (candidate != self && candidate.ClaimId != self.ClaimId && !candidate.IsServerClaim) {
				rivals.Add(candidate);
			}
		}
		if (self.ContestedWithClaimId > 0) {
			for (int i = 0; i < rivals.Count; i++) {
				if (rivals[i].ClaimId == self.ContestedWithClaimId) {
					return self.ContestedWithClaimId;
				}
			}
		}
		for (int i = 0; i < rivals.Count; i++) {
			if (rivals[i].ClaimId == currentSelectedId) {
				return currentSelectedId;
			}
		}
		return rivals.Count > 0 ? rivals[0].ClaimId : 0;
	}

	public static string BuildSignature(StringBuilder sb, ClaimMotherboard self, List<ClaimMotherboard> rivals, int selectedRivalId) {
		sb.Clear();
		sb.Append(selectedRivalId).Append('|').Append(self.IsServerClaim ? 'S' : 'N').Append('|').Append(self.ContestedWithClaimId).Append('|');
		for (int i = 0; i < rivals.Count; i++) {
			ClaimMotherboard r = rivals[i];
			sb.Append(r.ClaimId).Append(':').Append(r.ClaimName).Append(':').Append((int)r.Status)
				.Append(':').Append(r.ContestedWithClaimId).Append(':').Append(r.PendingContestFromClaimId).Append(';');
		}
		return sb.ToString();
	}

	public static void PopulateRows(
		ClaimMotherboard self,
		ClaimContestTabWidgets w,
		List<ClaimMotherboard> rivals,
		int selectedRivalId,
		Action<int> onSelect
	) {
		ScreenListBuilder.ClearRows(w.RivalListContent, w.EmptyState);
		if (rivals.Count == 0 || self.IsServerClaim) {
			w.EmptyState.Show("No other claims");
			return;
		}
		w.EmptyState.Hide();

		for (int i = 0; i < rivals.Count; i++) {
			ClaimMotherboard rival = rivals[i];
			int rivalId = rival.ClaimId;
			bool selected = rivalId == selectedRivalId;
			string title = FormatClaimLabel(rival);
			(string tag, Color color) = ResolveRivalTag(self, rival, selected);
			ClaimContestTabLayout.AddRivalRow(w.RivalListContent, title, tag, color, selected, () => onSelect(rivalId));
		}
	}

	public static void RenderIncomingBanner(ClaimMotherboard board, ClaimContestTabWidgets w) {
		bool showIncoming = !board.IsServerClaim && board.ContestedWithClaimId <= 0 && board.PendingContestFromClaimId > 0;
		w.IncomingBanner.SetActive(showIncoming);
		if (!showIncoming) {
			return;
		}
		int fromId = board.PendingContestFromClaimId;
		ClaimMotherboard challenger = AreaClaimRegistry.FindBoardByClaimId(fromId);
		string name = challenger != null ? FormatClaimLabel(challenger) : $"#{fromId}";
		w.IncomingText.text = $"Challenge from {name}";
	}

	public static string FormatClaimLabel(ClaimMotherboard claim) {
		string safeName = UiTextFormatter.EscapeRichText(claim.ClaimName);
		return string.IsNullOrEmpty(safeName) ? $"#{claim.ClaimId}" : $"#{claim.ClaimId} {safeName}";
	}

	private static (string Tag, Color Color) ResolveRivalTag(ClaimMotherboard self, ClaimMotherboard rival, bool selected) {
		if (rival.ClaimId == self.ContestedWithClaimId) {
			return ("OPPONENT", selected ? ScreenTheme.TextDark : ScreenTheme.VariantDanger);
		}
		if (rival.ContestedWithClaimId > 0) {
			return ("CONTESTED", selected ? ScreenTheme.TextDark : ScreenTheme.VariantDanger);
		}
		if (rival.PendingContestFromClaimId == self.ClaimId) {
			return ("PENDING", selected ? ScreenTheme.TextDark : UiTheme.TextWarning);
		}
		if (rival.Status == AreaClaimStatus.Derelict) {
			return ("DERELICT", selected ? ScreenTheme.TextDark : UiTheme.TextWarning);
		}
		return (string.Empty, ScreenTheme.TextMuted);
	}
}

/// <summary>Detail pane, timer readout, and context-sensitive action renderer for <see cref="ClaimContestTabView"/>.</summary>
internal static class ClaimContestDetailRenderer {
	public static void RenderDetailPane(ClaimMotherboard board, ClaimContestTabWidgets w, ClaimMotherboard focusRival) {
		bool serverClaim = board.IsServerClaim;
		bool contested = !serverClaim && board.ContestedWithClaimId > 0;

		w.TargetLabel.text = contested ? "OPPONENT" : "TARGET";
		RenderFocusTarget(board, w, focusRival, serverClaim, contested);
		RenderProtectionRow(board, w, serverClaim);
		RenderTimerRow(board, w, serverClaim, contested);
		RenderActionButtons(board, w, focusRival, serverClaim, contested);
	}

	private static void RenderFocusTarget(
		ClaimMotherboard board,
		ClaimContestTabWidgets w,
		ClaimMotherboard focusRival,
		bool serverClaim,
		bool contested
	) {
		if (serverClaim) {
			w.TargetVal.text = "EXEMPT";
			w.TargetVal.color = ScreenTheme.TextMuted;
			w.PerimeterVal.text = "-";
			return;
		}
		if (focusRival == null) {
			w.TargetVal.text = contested ? $"#{board.ContestedWithClaimId}" : "-";
			w.TargetVal.color = contested ? ScreenTheme.VariantDanger : ScreenTheme.TextMuted;
			w.PerimeterVal.text = "-";
			return;
		}
		w.TargetVal.text = ClaimContestListHelper.FormatClaimLabel(focusRival);
		w.TargetVal.color = contested ? ScreenTheme.VariantDanger : ScreenTheme.TextPrimary;
		w.PerimeterVal.text = focusRival.FlagCount >= 3
			? $"{focusRival.FlagCount} flags ({focusRival.AreaSquareMeters:0} m²)"
			: $"{focusRival.FlagCount} flags";
	}

	private static void RenderProtectionRow(ClaimMotherboard board, ClaimContestTabWidgets w, bool serverClaim) {
		ContestRulesSummary rules = ClaimUiFormatting.BuildContestRulesSummary(board.Status, serverClaim);
		w.ProtectionVal.text = rules.Protection;
		if (rules.CombatOpen) {
			w.ProtectionVal.color = ScreenTheme.VariantDanger;
		} else if (rules.CrackingOpen) {
			w.ProtectionVal.color = UiTheme.TextWarning;
		} else {
			w.ProtectionVal.color = UiTheme.TextSuccess;
		}
	}

	private static void RenderTimerRow(ClaimMotherboard board, ClaimContestTabWidgets w, bool serverClaim, bool contested) {
		if (serverClaim || !contested) {
			w.TimerRow.SetActive(false);
			return;
		}
		ContestTimers timers = board.ContestTimers;
		if (timers.IsPrepActive) {
			w.TimerRow.SetActive(true);
			w.TimerLabel.text = "STARTS IN";
			w.TimerVal.text = ClaimUiFormatting.FormatCountdown(timers.PrepRemaining);
			w.TimerVal.color = UiTheme.TextWarning;
		} else if (timers.IsCeasefirePending) {
			w.TimerRow.SetActive(true);
			w.TimerLabel.text = "CEASEFIRE IN";
			w.TimerVal.text = ClaimUiFormatting.FormatCountdown(timers.CeasefireRemaining);
			w.TimerVal.color = UiTheme.TextWarning;
		} else if (timers.LockRemaining > 0f) {
			w.TimerRow.SetActive(true);
			w.TimerLabel.text = "CEASEFIRE LOCK";
			w.TimerVal.text = ClaimUiFormatting.FormatCountdown(timers.LockRemaining);
			w.TimerVal.color = ScreenTheme.TextMuted;
		} else {
			w.TimerRow.SetActive(false);
		}
	}

	private static void RenderActionButtons(
		ClaimMotherboard board,
		ClaimContestTabWidgets w,
		ClaimMotherboard focusRival,
		bool serverClaim,
		bool contested
	) {
		ulong localId = ClaimMotherboard.ResolveActorClientId(InventoryManager.ParentHuman);
		bool isMember = localId != 0UL && board.ContainsMember(localId);

		bool showChallenge = !serverClaim && !contested;
		bool canChallengeTarget = focusRival != null
			&& focusRival.ContestedWithClaimId <= 0
			&& focusRival.PendingContestFromClaimId != board.ClaimId;
		w.ChallengeBtn.gameObject.SetActive(showChallenge);
		w.ChallengeBtn.interactable = showChallenge && canChallengeTarget;

		bool showCeasefire = !serverClaim && ClaimUiFormatting.CanCallCeasefire(board.ContestedWithClaimId, board.Members.Count, isMember);
		bool canRequestCeasefire = showCeasefire
			&& !board.ContestTimers.IsCeasefireLocked
			&& !board.ContestTimers.IsCeasefirePending;
		bool showTakeover = ClaimUiFormatting.CanSeizeClaim(board.Status, serverClaim, board.IsContestLive, isMember);

		w.CeasefireBtn.gameObject.SetActive(showCeasefire);
		w.CeasefireBtn.interactable = canRequestCeasefire;
		w.SeizeBtn.gameObject.SetActive(showTakeover);
		w.DissolveBtn.gameObject.SetActive(showTakeover);
		if (showTakeover) {
			ScreenButtonBuilder.SetLabel(w.SeizeBtn, $"SEIZE #{board.ClaimId}");
			ScreenButtonBuilder.SetLabel(w.DissolveBtn, $"DISSOLVE #{board.ClaimId}");
		}
	}
}

/// <summary>
/// Mutual claim contest, incoming challenge alert banner, rival claim browser, and confirmed
/// takeover tab inside <see cref="ClaimMotherboardScreenHost"/>.
/// </summary>
internal sealed class ClaimContestTabView {
	private readonly ClaimMotherboard _board;
	private readonly ScreenDialogOverlay _dialog;
	private readonly List<ClaimMotherboard> _rivals = new();
	private readonly StringBuilder _sigBuilder = new();
	private readonly ClaimContestTabWidgets _w;
	private readonly ClaimTimedStatus _status;

	private int _selectedRivalId;
	private string _lastRivalSignature = string.Empty;

	/// <summary>Root column GameObject for the Contest tab.</summary>
	public GameObject Root => _w.Root;

	/// <summary>Builds the incoming alert bar, rival claim list, and detail pane beneath <paramref name="parent"/>.</summary>
	public ClaimContestTabView(Transform parent, ClaimMotherboard board, ScreenDialogOverlay dialog) {
		_board = board;
		_dialog = dialog;
		_w = ClaimContestTabLayout.Build(
			parent,
			ConfirmAcceptIncoming,
			OnDismissIncoming,
			OnChallengeSelected,
			OnCeasefire,
			() => ConfirmTakeover(dissolve: false),
			() => ConfirmTakeover(dissolve: true)
		);
		_status = new ClaimTimedStatus(_w.StatusLabel);
	}

	/// <summary>Clears transient status text and refreshes rival lists and state when selecting this tab.</summary>
	public void Open() {
		_status.Clear();
		_lastRivalSignature = string.Empty;
		Render();
	}

	/// <summary>Refreshes incoming challenge alert, rival list, detail pane, and context-sensitive actions.</summary>
	public void Render() {
		_status.Tick();
		_selectedRivalId = ClaimContestListHelper.RefreshRivals(_board, _rivals, _selectedRivalId);
		ClaimContestListHelper.RenderIncomingBanner(_board, _w);
		ClaimContestDetailRenderer.RenderDetailPane(_board, _w, FindFocusRival());
		RebuildRivalListIfChanged();
	}

	private ClaimMotherboard FindFocusRival() {
		int targetId = _board.ContestedWithClaimId > 0 ? _board.ContestedWithClaimId : _selectedRivalId;
		for (int i = 0; i < _rivals.Count; i++) {
			if (_rivals[i].ClaimId == targetId) {
				return _rivals[i];
			}
		}
		return null;
	}

	private void RebuildRivalListIfChanged() {
		string sig = ClaimContestListHelper.BuildSignature(_sigBuilder, _board, _rivals, _selectedRivalId);
		if (sig == _lastRivalSignature) {
			return;
		}
		_lastRivalSignature = sig;
		ClaimContestListHelper.PopulateRows(_board, _w, _rivals, _selectedRivalId, SelectRival);
	}

	private void SelectRival(int rivalId) {
		if (_selectedRivalId == rivalId) {
			return;
		}
		_selectedRivalId = rivalId;
		_lastRivalSignature = string.Empty;
		RebuildRivalListIfChanged();
		ClaimContestDetailRenderer.RenderDetailPane(_board, _w, FindFocusRival());
	}

	private void OnChallengeSelected() {
		if (_selectedRivalId <= 0) {
			return;
		}
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		AreaClaimNetwork.RequestContestAction(_board, ClaimContestAction.Challenge, _selectedRivalId, HandleMutationOutcome);
	}

	private void ConfirmAcceptIncoming() {
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		int challengerId = _board.PendingContestFromClaimId;
		float prepSeconds = AuthorisedPersonnelConfig.ClaimContestPrepSeconds;
		string body = prepSeconds > 0f
			? $"Disables protection in both claims (#{challengerId}) after {ClaimUiFormatting.FormatCountdown(prepSeconds)}."
			: $"Disables protection in both claims (#{challengerId}).";
		_dialog.ShowConfirm(
			"ACCEPT CONTEST",
			body,
			"ACCEPT",
			() => AreaClaimNetwork.RequestContestAction(_board, ClaimContestAction.Accept, 0, HandleMutationOutcome),
			ScreenVariant.Warning
		);
	}

	private void OnDismissIncoming() {
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		AreaClaimNetwork.RequestContestAction(_board, ClaimContestAction.Decline, 0, HandleMutationOutcome);
	}

	private void OnCeasefire() {
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		AreaClaimNetwork.RequestContestAction(_board, ClaimContestAction.Ceasefire, 0, HandleMutationOutcome);
	}

	private void ConfirmTakeover(bool dissolve) {
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		string title = dissolve ? $"DISSOLVE CLAIM #{_board.ClaimId}" : $"SEIZE CLAIM #{_board.ClaimId}";
		string body = dissolve
			? "Clears roster, leases, and locks."
			: "Transfers locks and roster to you.";
		_dialog.ShowConfirm(
			title,
			body,
			dissolve ? "DISSOLVE" : "SEIZE",
			() => {
				ClaimContestAction action = dissolve ? ClaimContestAction.Dissolve : ClaimContestAction.Seize;
				AreaClaimNetwork.RequestContestAction(_board, action, 0, HandleMutationOutcome);
			},
			dissolve ? ScreenVariant.Danger : ScreenVariant.Warning
		);
	}

	private void HandleMutationOutcome(ClaimActionOutcome outcome) {
		if (_w.Root == null) {
			return;
		}
		_status.ShowOutcome(outcome);
		_lastRivalSignature = string.Empty;
		Render();
	}
}
