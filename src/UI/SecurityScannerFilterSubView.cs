// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Api;
using AuthorisedPersonnel.Structures;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.UI;

/// <summary>
/// Per-scanner contraband category filter panel mounted inside the Remote Security Monitor's
/// configuration screen. Respects the Monitor board's MkII Admin lock.
/// </summary>
internal sealed class SecurityScannerFilterSubView {
	private static readonly (ContrabandCategory Category, string Label)[] CategoryEntries = {
		(ContrabandCategory.Firearms, "FIREARMS"),
		(ContrabandCategory.StunAndRestraints, "STUN / CUFFS"),
		(ContrabandCategory.Explosives, "EXPLOSIVES"),
		(ContrabandCategory.HackingAndFirmware, "HACKING"),
		(ContrabandCategory.MusicAndMedia, "MUSIC / MEDIA"),
		(ContrabandCategory.Other, "OTHER")
	};

	private readonly Func<Thing> _getBoard;
	private readonly Func<SecurityScanner> _getScanner;
	private readonly Action _onPrevScanner;
	private readonly Action _onNextScanner;

	private GameObject _root;
	private GameObject _header;
	private ScreenDeviceNavRow _navRow;
	private TextMeshProUGUI _statusLabel;
	private Button[] _toggleButtons;
	private Button _allButton;
	private Button _noneButton;

	/// <summary>Root GameObject of the contraband filter panel.</summary>
	public GameObject Root => _root;

	/// <summary>Builds the per-scanner contraband category toggle panel inside <paramref name="parent"/>.</summary>
	public SecurityScannerFilterSubView(
		Transform parent,
		Func<Thing> getBoard,
		Func<SecurityScanner> getScanner,
		Action onPrevScanner,
		Action onNextScanner
	) {
		_getBoard = getBoard;
		_getScanner = getScanner;
		_onPrevScanner = onPrevScanner;
		_onNextScanner = onNextScanner;
		Build(parent);
	}

	/// <summary>Refreshes scanner header and toggle highlights from the currently selected scanner.</summary>
	public void Refresh(int scannerIndex, int scannerCount) {
		if (_root == null) {
			return;
		}

		SecurityScanner scanner = _getScanner?.Invoke();
		bool hasScanner = scanner.IsAlive();
		UpdateNav(scanner, hasScanner, scannerIndex, scannerCount);

		ContrabandCategory mask = hasScanner ? scanner.EnabledCategories : ContrabandCategory.None;
		for (int i = 0; i < CategoryEntries.Length; i++) {
			Button btn = _toggleButtons[i];
			btn.interactable = hasScanner;
			bool active = hasScanner && (mask & CategoryEntries[i].Category) != ContrabandCategory.None;
			ScreenButtonBuilder.SetVariant(btn, active ? ScreenVariant.Light : ScreenVariant.Neutral);
		}

		_allButton.interactable = hasScanner && mask != ContrabandCategory.All;
		_noneButton.interactable = hasScanner && mask != ContrabandCategory.None;
	}

	/// <summary>Shows or hides the column header (shown in wide side-by-side layout, hidden when tabbed).</summary>
	public void SetHeaderVisible(bool visible) => _header?.SetActive(visible);

	/// <summary>Hides any transient status/error message.</summary>
	public void ClearStatus() => _statusLabel?.gameObject.SetActive(false);

	/// <summary>Builds the category toggle grid and All/None actions beneath <paramref name="parent"/>.</summary>
	private void Build(Transform parent) {
		_root = ScreenBuilder.CreateColumn(parent, "ScannerFilterPanel", width: -1f, spacing: 6f);
		(_header, _) = ScreenBuilder.CreateHeader(_root.transform, "FILTER");

		_navRow = new ScreenDeviceNavRow(
			_root.transform,
			() => _onPrevScanner?.Invoke(),
			() => _onNextScanner?.Invoke(),
			"FilterScannerNav",
			height: 28f,
			buttonWidth: 32f,
			fontSize: 13f,
			initialText: "NO SCANNER"
		);

		_statusLabel = ScreenFormHelpers.CreateStatusBanner(_root.transform, height: 18f, fontSize: 12.5f);

		_toggleButtons = new Button[CategoryEntries.Length];
		for (int i = 0; i < CategoryEntries.Length; i += 2) {
			GameObject row = ScreenBuilder.CreateRow(_root.transform, $"FilterRow{i / 2}", height: 34f, spacing: 6f);
			_toggleButtons[i] = CreateCategoryButton(row.transform, CategoryEntries[i]);
			if (i + 1 < CategoryEntries.Length) {
				_toggleButtons[i + 1] = CreateCategoryButton(row.transform, CategoryEntries[i + 1]);
			}
		}

		ScreenFormHelpers.CreateSpacer(_root.transform);

		GameObject actions = ScreenBuilder.CreateRow(_root.transform, "FilterActions", height: 34f, spacing: 6f);
		_allButton = ScreenButtonBuilder.Create(actions.transform, "ALL", () => ApplyMask(ContrabandCategory.All), height: 34f, variant: ScreenVariant.Neutral);
		_noneButton = ScreenButtonBuilder.Create(actions.transform, "NONE", () => ApplyMask(ContrabandCategory.None), height: 34f, variant: ScreenVariant.Neutral);
	}

	/// <summary>Creates a single contraband category toggle button inside <paramref name="row"/>.</summary>
	private Button CreateCategoryButton(Transform row, (ContrabandCategory Category, string Label) entry) {
		ContrabandCategory cat = entry.Category;
		return ScreenButtonBuilder.Create(
			row,
			entry.Label,
			() => ToggleCategory(cat),
			height: 34f,
			variant: ScreenVariant.Light
		);
	}

	/// <summary>Toggles a single category bit on the currently selected scanner.</summary>
	private void ToggleCategory(ContrabandCategory category) {
		SecurityScanner scanner = _getScanner?.Invoke();
		if (!scanner.IsAlive()) {
			return;
		}
		ApplyMask(scanner.EnabledCategories ^ category);
	}

	/// <summary>Checks Monitor board Admin rights and requests updating the selected scanner's filter bitmask.</summary>
	private void ApplyMask(ContrabandCategory nextMask) {
		Thing board = _getBoard?.Invoke();
		SecurityScanner scanner = _getScanner?.Invoke();
		if (!board.IsAlive() || !scanner.IsAlive()) {
			return;
		}

		Human actor = InventoryManager.ParentHuman;
		if (!DeviceLockRegistry.CanAdminister(board, actor)) {
			_statusLabel.color = ScreenTheme.VariantDanger;
			_statusLabel.text = "ADMIN CARD REQUIRED";
			_statusLabel.gameObject.SetActive(true);
			return;
		}

		ClearStatus();
		scanner.RequestSetFilter(nextMask);
	}

	/// <summary>Updates the scanner selector header with the active scanner's name and index.</summary>
	private void UpdateNav(SecurityScanner scanner, bool hasScanner, int index, int count) {
		string title = string.Empty;
		if (hasScanner) {
			title = !string.IsNullOrEmpty(scanner.CustomName) ? scanner.CustomName : scanner.DisplayName;
		}
		_navRow.Render(hasScanner, title, index, count, hideRowWhenEmpty: false, emptyText: "NO SCANNER");
	}
}
