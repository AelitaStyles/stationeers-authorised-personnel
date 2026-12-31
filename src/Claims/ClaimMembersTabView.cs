// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Claims;

/// <summary>Built widget references for <see cref="ClaimMembersTabView"/>.</summary>
internal readonly struct ClaimMembersTabWidgets {
	public readonly GameObject Root;
	public readonly TextMeshProUGUI RegStatusLabel;
	public readonly TextMeshProUGUI CountLabel;
	public readonly Button ToggleRegBtn;
	public readonly Button SelfBtn;
	public readonly TextMeshProUGUI StatusLabel;
	public readonly RectTransform ListContent;
	public readonly ScreenEmptyState EmptyState;

	public ClaimMembersTabWidgets(
		GameObject root,
		TextMeshProUGUI regStatusLabel,
		TextMeshProUGUI countLabel,
		Button toggleRegBtn,
		Button selfBtn,
		TextMeshProUGUI statusLabel,
		RectTransform listContent,
		ScreenEmptyState emptyState
	) {
		Root = root;
		RegStatusLabel = regStatusLabel;
		CountLabel = countLabel;
		ToggleRegBtn = toggleRegBtn;
		SelfBtn = selfBtn;
		StatusLabel = statusLabel;
		ListContent = listContent;
		EmptyState = emptyState;
	}
}

/// <summary>Builds the workstation toolbar, scrollable roster list, and member rows for <see cref="ClaimMembersTabView"/>.</summary>
internal static class ClaimMembersTabLayout {
	public static ClaimMembersTabWidgets Build(Transform parent, Action onToggleReg, Action onSelfAction) {
		GameObject root = ScreenBuilder.CreateColumn(parent, "MembersTab", width: -1f, spacing: 6f);

		GameObject toolbar = ScreenLayoutBuilder.CreateWellBar(root.transform, "MembersToolbar", height: 32f, spacing: 6f);
		TextMeshProUGUI regCaption = UiPrimitives.CreateLabel(toolbar.transform, "REGISTRATION", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		regCaption.enableWordWrapping = false;
		regCaption.raycastTarget = false;
		UiPrimitives.SetFixedHeight(regCaption.gameObject.AddComponent<LayoutElement>(), 24f, flexibleWidth: 0f);

		TextMeshProUGUI regStatus = UiPrimitives.CreateLabel(toolbar.transform, "CLOSED", 11.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		regStatus.enableWordWrapping = false;
		regStatus.raycastTarget = false;
		UiPrimitives.SetFixedHeight(regStatus.gameObject.AddComponent<LayoutElement>(), 24f, flexibleWidth: 0f);

		TextMeshProUGUI countLbl = UiPrimitives.CreateLabel(toolbar.transform, "0", 11f, ScreenTheme.TextMuted);
		countLbl.alignment = TextAlignmentOptions.MidlineLeft;
		countLbl.enableWordWrapping = false;
		countLbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(countLbl.gameObject.AddComponent<LayoutElement>(), 24f, flexibleWidth: 1f);

		Button toggleBtn = ScreenButtonBuilder.CreateCompactButton(toolbar.transform, "OPEN", onToggleReg, width: 72f, height: 24f, fontSize: 10.5f, variant: ScreenVariant.Light);
		Button selfBtn = ScreenButtonBuilder.CreateCompactButton(toolbar.transform, "REGISTER", onSelfAction, width: 84f, height: 24f, fontSize: 10.5f, variant: ScreenVariant.Light);

		TextMeshProUGUI status = ScreenFormHelpers.CreateStatusBanner(root.transform);

		(_, RectTransform listContent, _, _) = ScreenListBuilder.Create(root.transform, height: -1f, showFrame: true, showStepButtons: false, itemSpacing: 3f);
		ScreenEmptyState empty = ScreenListBuilder.CreateEmptyStateHandle(listContent, "No members");

		return new ClaimMembersTabWidgets(root, regStatus, countLbl, toggleBtn, selfBtn, status, listContent, empty);
	}
}

/// <summary>List population, change-signature, and formatting helpers for <see cref="ClaimMembersTabView"/>.</summary>
internal static class ClaimMemberListHelper {
	private const string EmptyTitle = "No members";

	public static string BuildSignature(StringBuilder sb, IReadOnlyList<ClaimMember> members, ulong localId, bool localIsAdmin) {
		sb.Clear();
		sb.Append(localId).Append('|').Append(localIsAdmin ? 'A' : 'U').Append('|');
		for (int i = 0; i < members.Count; i++) {
			sb.Append(members[i].ClientId).Append(':').Append(members[i].Name).Append(';');
		}
		return sb.ToString();
	}

	public static string FormatMemberCount(int count) {
		if (count >= 100) {
			return $"({count}/{ClaimRosterRules.MaxMembers})";
		}
		return count > 0 ? $"({count})" : string.Empty;
	}

	public static void RebuildRows(
		ClaimMembersTabWidgets w,
		IReadOnlyList<ClaimMember> members,
		ulong localId,
		bool localIsAdmin,
		Action<ulong, string> onRemove
	) {
		ScreenListBuilder.ClearRows(w.ListContent, w.EmptyState);
		if (members.Count == 0) {
			w.EmptyState.Show(EmptyTitle);
			return;
		}
		w.EmptyState.Hide();

		for (int i = 0; i < members.Count; i++) {
			ClaimMember member = members[i];
			ulong targetId = member.ClientId;
			string name = FormatMemberName(member);
			bool isSelf = targetId == localId;
			ClaimMemberRowBuilder.AddMemberRow(w.ListContent, name, isSelf, localIsAdmin, () => onRemove(targetId, name));
		}
	}

	private static string FormatMemberName(ClaimMember member) {
		string safeName = UiTextFormatter.EscapeRichText(member.Name);
		return !string.IsNullOrEmpty(safeName) ? safeName : $"ID {member.ClientId % 10000UL:D4}";
	}
}

/// <summary>Builds individual member roster rows for <see cref="ClaimMembersTabView"/>.</summary>
internal static class ClaimMemberRowBuilder {
	public static void AddMemberRow(RectTransform listContent, string displayName, bool isSelf, bool canRemove, Action onRemove) {
		GameObject row = UiPrimitives.CreateChild(
			listContent, "MemberRow", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(row.GetComponent<Image>(), ScreenAssets.FlatFill, ScreenTheme.RowFill, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			row.GetComponent<HorizontalLayoutGroup>(),
			spacing: 6f,
			padding: new RectOffset(10, 6, 3, 3),
			expandHeight: false,
			alignment: TextAnchor.MiddleLeft
		);
		UiPrimitives.SetFixedHeight(row.GetComponent<LayoutElement>(), 28f, flexibleWidth: 1f);

		TextMeshProUGUI nameLbl = UiPrimitives.CreateLabel(row.transform, displayName, 12.5f, ScreenTheme.TextPrimary, FontStyles.Bold);
		nameLbl.enableWordWrapping = false;
		nameLbl.overflowMode = TextOverflowModes.Ellipsis;
		nameLbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(nameLbl.gameObject.AddComponent<LayoutElement>(), 22f, flexibleWidth: 1f);

		if (isSelf) {
			TextMeshProUGUI youLbl = UiPrimitives.CreateLabel(row.transform, "YOU", 10.5f, UiTheme.TextSuccess, FontStyles.Bold);
			youLbl.alignment = TextAlignmentOptions.MidlineRight;
			youLbl.enableWordWrapping = false;
			youLbl.raycastTarget = false;
			UiPrimitives.SetFixedWidth(youLbl, 36f);
		} else if (canRemove) {
			ScreenButtonBuilder.CreateCompactButton(row.transform, "REMOVE", onRemove, width: 68f, height: 22f, fontSize: 10.5f, variant: ScreenVariant.Danger);
		}
	}
}

/// <summary>
/// Explicit claim roster and Admin self-registration tab inside <see cref="ClaimMotherboardScreenHost"/>.
/// Uses a compact workstation toolbar paired with a scrollable member list and inline per-row removal.
/// </summary>
internal sealed class ClaimMembersTabView {
	private readonly ClaimMotherboard _board;
	private readonly ScreenDialogOverlay _dialog;
	private readonly StringBuilder _signatureBuilder = new();
	private readonly ClaimMembersTabWidgets _w;
	private readonly ClaimTimedStatus _status;

	private string _lastListSignature = string.Empty;

	/// <summary>Root column GameObject for the Members tab.</summary>
	public GameObject Root => _w.Root;

	/// <summary>Builds the registration toolbar and scrollable roster list beneath <paramref name="parent"/>.</summary>
	public ClaimMembersTabView(Transform parent, ClaimMotherboard board, ScreenDialogOverlay dialog) {
		_board = board;
		_dialog = dialog;
		_w = ClaimMembersTabLayout.Build(parent, OnToggleRegistration, OnRegisterOrLeave);
		_status = new ClaimTimedStatus(_w.StatusLabel);
	}

	/// <summary>Clears transient status text and forces a fresh render when selecting this tab.</summary>
	public void Open() {
		_status.Clear();
		_lastListSignature = string.Empty;
		Render();
	}

	/// <summary>Refreshes toolbar controls and rebuilds the scrollable member list only when state changes.</summary>
	public void Render() {
		_status.Tick();
		IReadOnlyList<ClaimMember> members = _board.Members;
		bool regOpen = _board.RegistrationOpen;
		Human actor = InventoryManager.ParentHuman;
		ulong localId = ClaimMotherboard.ResolveActorClientId(actor);
		bool localRegistered = _board.ContainsMember(localId);
		bool localIsAdmin = DeviceLockRegistry.CanAdminister(_board.AccessTarget, actor);

		_w.RegStatusLabel.text = regOpen ? "OPEN" : "CLOSED";
		_w.RegStatusLabel.color = regOpen ? UiTheme.TextSuccess : ScreenTheme.TextMuted;
		_w.CountLabel.text = ClaimMemberListHelper.FormatMemberCount(members.Count);

		ScreenButtonBuilder.SetLabel(_w.ToggleRegBtn, regOpen ? "CLOSE" : "OPEN");
		ScreenButtonBuilder.SetVariant(_w.ToggleRegBtn, regOpen ? ScreenVariant.Warning : ScreenVariant.Light);
		ScreenButtonBuilder.SetLabel(_w.SelfBtn, localRegistered ? "LEAVE" : "REGISTER");
		ScreenButtonBuilder.SetVariant(_w.SelfBtn, localRegistered ? ScreenVariant.Neutral : ScreenVariant.Light);

		string sig = ClaimMemberListHelper.BuildSignature(_signatureBuilder, members, localId, localIsAdmin);
		if (sig != _lastListSignature) {
			_lastListSignature = sig;
			ClaimMemberListHelper.RebuildRows(_w, members, localId, localIsAdmin, ConfirmRemoveMember);
		}
	}

	private void OnToggleRegistration() {
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		bool next = !_board.RegistrationOpen;
		ClaimRosterNetwork.RequestSetRegistrationOpen(_board, next, HandleMutationOutcome);
	}

	private void OnRegisterOrLeave() {
		Human actor = InventoryManager.ParentHuman;
		ulong localId = ClaimMotherboard.ResolveActorClientId(actor);
		if (localId == 0UL) {
			return;
		}
		if (_board.ContainsMember(localId)) {
			ClaimRosterNetwork.RequestRemoveMember(_board, localId, HandleMutationOutcome);
			return;
		}

		bool isAdmin = DeviceLockRegistry.CanAdminister(_board.AccessTarget, actor);
		bool isUser = DeviceLockRegistry.CanOperate(_board.AccessTarget, actor);
		if (!isAdmin && !_board.RegistrationOpen) {
			_status.Show("REGISTRATIONS CLOSED", ScreenTheme.VariantDanger);
			return;
		}
		if (!ClaimRosterRules.CanRegisterSelf(isAdmin, isUser, _board.RegistrationOpen)) {
			_status.Show("CARD REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		if (_board.Members.Count >= ClaimRosterRules.MaxMembers) {
			_status.Show("ROSTER FULL", ScreenTheme.VariantDanger);
			return;
		}

		ClaimRosterNetwork.RequestRegisterSelf(_board, HandleMutationOutcome);
	}

	private void ConfirmRemoveMember(ulong targetClientId, string targetName) {
		if (!DeviceLockRegistry.CanAdminister(_board.AccessTarget, InventoryManager.ParentHuman)) {
			_status.Show("ADMIN REQUIRED", ScreenTheme.VariantDanger);
			return;
		}
		_dialog.ShowConfirm(
			"REMOVE MEMBER",
			$"Remove {targetName}?",
			"REMOVE",
			() => ClaimRosterNetwork.RequestRemoveMember(_board, targetClientId, HandleMutationOutcome),
			ScreenVariant.Danger
		);
	}

	private void HandleMutationOutcome(ClaimActionOutcome outcome) {
		if (_w.Root == null) {
			return;
		}
		_status.ShowOutcome(outcome);
		_lastListSignature = string.Empty;
		Render();
	}
}
