// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Structures;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.UI;

/// <summary>Built widget handles for <see cref="SecurityScannerAccessSubView"/>.</summary>
internal readonly struct SecurityScannerAccessWidgets {
	/// <summary>Root page GameObject for the config screen.</summary>
	public readonly GameObject Root;

	/// <summary>Tab bar shown on square/tall consoles to switch between Access and Filter panels.</summary>
	public readonly GameObject TabRow;

	/// <summary>Tab button selecting the Access mask panel.</summary>
	public readonly Button AccessTabButton;

	/// <summary>Tab button selecting the Contraband Filter panel.</summary>
	public readonly Button FilterTabButton;

	/// <summary>Horizontal split body hosting both Access and Filter columns.</summary>
	public readonly GameObject SplitBody;

	/// <summary>Left column containing the Admin and Security wildcard mask controls.</summary>
	public readonly GameObject AccessPanel;

	/// <summary>Column header shown only in wide side-by-side layout.</summary>
	public readonly GameObject AccessHeader;

	/// <summary>Validation error readout label.</summary>
	public readonly TextMeshProUGUI ErrorLabel;

	/// <summary>Inline text input for the Admin wildcard mask.</summary>
	public readonly ScreenInlineInput AdminInput;

	/// <summary>Inline text input for the Security exemption wildcard mask.</summary>
	public readonly ScreenInlineInput SecurityInput;

	/// <summary>Constructs a widget handle bundle for <see cref="SecurityScannerAccessSubView"/>.</summary>
	public SecurityScannerAccessWidgets(
		GameObject root,
		GameObject tabRow,
		Button accessTabButton,
		Button filterTabButton,
		GameObject splitBody,
		GameObject accessPanel,
		GameObject accessHeader,
		TextMeshProUGUI errorLabel,
		ScreenInlineInput adminInput,
		ScreenInlineInput securityInput
	) {
		Root = root;
		TabRow = tabRow;
		AccessTabButton = accessTabButton;
		FilterTabButton = filterTabButton;
		SplitBody = splitBody;
		AccessPanel = accessPanel;
		AccessHeader = accessHeader;
		ErrorLabel = errorLabel;
		AdminInput = adminInput;
		SecurityInput = securityInput;
	}
}

/// <summary>
/// Configuration screen for <see cref="SecurityScannerCircuitboardHost"/> combining the MkII
/// Admin/Security wildcard mask editor and per-scanner contraband category filter toggles.
/// Displays tabbed on 1x1/1x2 consoles and side-by-side on 2x1 wide consoles.
/// </summary>
internal sealed class SecurityScannerAccessSubView {
	private readonly Func<Thing> _getBoard;
	private readonly SecurityScannerAccessWidgets _w;
	private readonly SecurityScannerFilterSubView _filterView;

	private bool _isWide;
	private bool _showingFilterTab;

	/// <summary>Builds the diegetic config screen inside <paramref name="parent"/>.</summary>
	public SecurityScannerAccessSubView(
		RectTransform parent,
		Func<Thing> getBoard,
		Func<SecurityScanner> getScanner,
		Action onPrevScanner,
		Action onNextScanner
	) {
		_getBoard = getBoard;
		_w = SecurityScannerAccessLayout.Build(
			parent,
			() => SelectTab(showFilter: false),
			() => SelectTab(showFilter: true),
			OnClearClicked,
			OnSaveClicked
		);
		_filterView = new SecurityScannerFilterSubView(
			_w.SplitBody.transform,
			getBoard,
			getScanner,
			onPrevScanner,
			onNextScanner
		);
		ApplyVisibility();
	}

	/// <summary>Populates both inline inputs from the board's current masks and refreshes filter toggles.</summary>
	public void Open(int scannerIndex, int scannerCount) {
		Thing board = _getBoard?.Invoke();
		if (board.IsAlive()) {
			DeviceAccessRule rule = DeviceLockRegistry.GetRule(board);
			_w.AdminInput.SetValue(rule.AdminMask.IsSet ? rule.AdminMask.ToString() : string.Empty);
			_w.SecurityInput.SetValue(rule.UserMask.IsSet ? rule.UserMask.ToString() : string.Empty);
		}
		ClearError();
		_filterView.ClearStatus();
		_filterView.Refresh(scannerIndex, scannerCount);
		ApplyVisibility();
	}

	/// <summary>Refreshes the per-scanner contraband filter panel without disturbing text inputs.</summary>
	public void RefreshFilter(int scannerIndex, int scannerCount) =>
		_filterView.Refresh(scannerIndex, scannerCount);

	/// <summary>Switches between tabbed (1x1/1x2) and side-by-side (2x1 wide) layout.</summary>
	public void ApplyLayout(bool isWide) {
		if (_isWide == isWide) {
			return;
		}
		_isWide = isWide;
		ApplyVisibility();
	}

	/// <summary>Releases keyboard focus from both inline inputs.</summary>
	public void BlurInputs() {
		_w.AdminInput?.Blur();
		_w.SecurityInput?.Blur();
	}

	/// <summary>Switches between the Access and Contraband Filter tabs on square and tall consoles.</summary>
	private void SelectTab(bool showFilter) {
		if (_showingFilterTab == showFilter) {
			return;
		}
		_showingFilterTab = showFilter;
		if (showFilter) {
			BlurInputs();
		}
		ApplyVisibility();
	}

	/// <summary>Applies panel and tab-bar visibility for wide side-by-side vs tabbed console layouts.</summary>
	private void ApplyVisibility() {
		_w.TabRow.SetActive(!_isWide);
		_w.AccessHeader.SetActive(_isWide);
		_filterView.SetHeaderVisible(_isWide);
		if (_isWide) {
			_w.AccessPanel.SetActive(true);
			_filterView.Root.SetActive(true);
			return;
		}

		_w.AccessPanel.SetActive(!_showingFilterTab);
		_filterView.Root.SetActive(_showingFilterTab);
		ScreenButtonBuilder.SetVariant(_w.AccessTabButton, !_showingFilterTab ? ScreenVariant.Light : ScreenVariant.Neutral);
		ScreenButtonBuilder.SetVariant(_w.FilterTabButton, _showingFilterTab ? ScreenVariant.Light : ScreenVariant.Neutral);
	}

	/// <summary>Clears both Admin and Security masks on the Monitor board after verifying Admin clearance.</summary>
	private void OnClearClicked() {
		Thing board = _getBoard?.Invoke();
		Human actor = InventoryManager.ParentHuman;
		if (!board.IsAlive()) {
			return;
		}
		if (!DeviceLockRegistry.CanAdminister(board, actor)) {
			ShowError("ADMIN CARD REQUIRED");
			return;
		}
		AuthorisedPersonnelNetwork.RequestSetDeviceRule(board, actor, DeviceAccessRule.Unlocked);
		_w.AdminInput.SetValue(string.Empty);
		_w.SecurityInput.SetValue(string.Empty);
		BlurInputs();
		ShowStatus("CLEARED");
	}

	/// <summary>Validates Admin clearance and wildcard mask syntax, then submits the updated board lock rule.</summary>
	private void OnSaveClicked() {
		Thing board = _getBoard?.Invoke();
		Human actor = InventoryManager.ParentHuman;
		if (!board.IsAlive()) {
			return;
		}
		if (!DeviceLockRegistry.CanAdminister(board, actor)) {
			ShowError("ADMIN CARD REQUIRED");
			return;
		}
		if (!AccessMask.TryParse(_w.AdminInput.Value ?? string.Empty, out AccessMask adminMask)) {
			ShowError("INVALID ADMIN MASK");
			return;
		}
		if (!AccessMask.TryParse(_w.SecurityInput.Value ?? string.Empty, out AccessMask securityMask)) {
			ShowError("INVALID SECURITY MASK");
			return;
		}

		AuthorisedPersonnelNetwork.RequestSetDeviceRule(board, actor, new DeviceAccessRule(adminMask, securityMask));
		BlurInputs();
		ShowStatus("SAVED");
	}

	/// <summary>Displays a red validation error banner on the Access panel.</summary>
	private void ShowError(string message) {
		_w.ErrorLabel.color = ScreenTheme.VariantDanger;
		_w.ErrorLabel.text = message;
		_w.ErrorLabel.gameObject.SetActive(true);
	}

	/// <summary>Displays a green confirmation banner on the Access panel.</summary>
	private void ShowStatus(string message) {
		_w.ErrorLabel.color = UiTheme.TextSuccess;
		_w.ErrorLabel.text = message;
		_w.ErrorLabel.gameObject.SetActive(true);
	}

	/// <summary>Hides the validation/status banner on the Access panel.</summary>
	private void ClearError() => _w.ErrorLabel.gameObject.SetActive(false);
}

/// <summary>Builds the WorldSpace uGUI hierarchy for <see cref="SecurityScannerAccessSubView"/>.</summary>
internal static class SecurityScannerAccessLayout {
	/// <summary>Constructs the tabbed/side-by-side config page inside <paramref name="parent"/>.</summary>
	public static SecurityScannerAccessWidgets Build(
		RectTransform parent,
		Action onAccessTab,
		Action onFilterTab,
		Action onClear,
		Action onSave
	) {
		GameObject root = ScreenBuilder.CreatePage(parent, "ScannerConfigPage", spacing: 8f);

		GameObject tabRow = ScreenBuilder.CreateRow(root.transform, "ConfigTabs", height: 30f, spacing: 6f);
		Button accessTab = ScreenButtonBuilder.Create(tabRow.transform, "ACCESS", onAccessTab, height: 30f, variant: ScreenVariant.Light);
		Button filterTab = ScreenButtonBuilder.Create(tabRow.transform, "FILTER", onFilterTab, height: 30f, variant: ScreenVariant.Neutral);

		GameObject splitBody = ScreenBuilder.CreateRow(root.transform, "ConfigSplitBody", height: -1f, spacing: 10f);
		GameObject accessPanel = ScreenBuilder.CreateColumn(splitBody.transform, "ScannerAccessPanel", width: -1f, spacing: 6f);
		(GameObject accessHeader, _) = ScreenBuilder.CreateHeader(accessPanel.transform, "ACCESS");

		TextMeshProUGUI errorLabel = ScreenFormHelpers.CreateStatusBanner(accessPanel.transform, height: 18f, fontSize: 12.5f);

		ScreenInlineInput adminInput = ScreenFormHelpers.CreateLabeledInlineInput(accessPanel.transform, "ADMIN", "NONE", 8, onSave, labelHeight: 18f, labelFontSize: 12f, inputHeight: 34f, inputFontSize: 15f);
		ScreenInlineInput securityInput = ScreenFormHelpers.CreateLabeledInlineInput(accessPanel.transform, "SECURITY", "NONE", 8, onSave, labelHeight: 18f, labelFontSize: 12f, inputHeight: 34f, inputFontSize: 15f);

		ScreenFormHelpers.CreateSpacer(accessPanel.transform);

		GameObject actions = ScreenBuilder.CreateRow(accessPanel.transform, "AccessActions", height: 34f, spacing: 6f);
		ScreenButtonBuilder.Create(actions.transform, "CLEAR", onClear, height: 34f, variant: ScreenVariant.Neutral);
		ScreenButtonBuilder.Create(actions.transform, "SAVE", onSave, height: 34f, variant: ScreenVariant.Light);

		return new SecurityScannerAccessWidgets(
			root, tabRow, accessTab, filterTab, splitBody, accessPanel, accessHeader, errorLabel, adminInput, securityInput);
	}
}
