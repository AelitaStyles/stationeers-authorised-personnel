// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Bureaucracy.Access;
using Bureaucracy.Printer;
using Bureaucracy.UI;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Bureaucracy.Items;

/// <summary>
/// Standalone MkII Access Controller tablet cartridge used when <c>DelightfulDiegetics</c>
/// is not installed. Displays the aimed device's Admin and User masks and opens
/// <see cref="DeviceLockModal"/> (or <see cref="SecurityPrinterConfigModal"/> for a Security Printer) on scan.
/// </summary>
public class AccessControllerMkII : Cartridge {
	private GameObject _uiRoot;
	private TextMeshProUGUI _targetLabel;
	private TextMeshProUGUI _adminLabel;
	private TextMeshProUGUI _userLabel;
	private TextMeshProUGUI _hintLabel;

	/// <summary>Currently aimed access-capable device or Security Printer.</summary>
	public Thing ScannedThing {
		get {
			if (!RootParent.IsAlive() || !RootParent.HasAuthority || !CursorManager.CursorThing.IsAlive()) {
				return null;
			}
			Thing cursor = CursorManager.CursorThing;
			if (cursor.HasAccessState || cursor is SecurityPrinter) {
				return cursor;
			}
			return null;
		}
	}

	/// <inheritdoc />
	public override float ScanTime => 0.35f;

	/// <inheritdoc />
	public override string ScanActionText {
		get {
			Thing target = ScannedThing;
			if (!target.IsAlive()) {
				return string.Empty;
			}
			if (target is SecurityPrinter) {
				return "Configure MkII Card Printer";
			}
			return "Configure MkII Access";
		}
	}

	/// <inheritdoc />
	public override void Awake() {
		base.Awake();
		if (!GameManager.IsBatchMode) {
			BuildScreenUi();
		}
	}

	/// <inheritdoc />
	public override void OnScreenUpdate() {
		base.OnScreenUpdate();
		if (GameManager.IsBatchMode || _uiRoot == null) {
			return;
		}

		Thing target = ScannedThing;
		if (!target.IsAlive()) {
			_targetLabel.text = "NO TARGET";
			_adminLabel.text = "ADMIN: ----";
			_userLabel.text = "USER:  ----";
			_hintLabel.text = "Aim at a lockable device or Security Printer and scan.";
			return;
		}

		_targetLabel.text = target.DisplayName.ToUpperInvariant();
		if (target is SecurityPrinter printer) {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
			_adminLabel.text = $"STAMP: {cfg.Code}";
			_userLabel.text = cfg.ExpiryDay > 0 ? $"EXPIRY: DAY {cfg.ExpiryDay}" : "EXPIRY: PERMANENT";
			_hintLabel.text = "Scan to edit MkII printer settings.";
			return;
		}

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(target);
		_adminLabel.text = $"ADMIN: {rule.AdminMask}";
		_userLabel.text = $"USER:  {rule.UserMask}";
		Human holder = Tablet?.RootParentHuman;
		bool canAdmin = DeviceLockRegistry.CanAdminister(target, holder);
		_hintLabel.text = canAdmin
			? "Scan to edit Admin / User masks."
			: "LOCKED: Admin MkII card required.";
	}

	/// <inheritdoc />
	public override void OnTabletScanned(Thing thing) {
		base.OnTabletScanned(thing);
		if (GameManager.IsBatchMode || !thing.IsAlive()) {
			return;
		}

		if (thing is SecurityPrinter printer) {
			SecurityPrinterConfigModal.Show(printer);
			return;
		}

		if (thing.HasAccessState) {
			DeviceLockModal.Show(thing, Tablet?.RootParentHuman);
		}
	}

	private void BuildScreenUi() {
		if (RectTransform == null) {
			return;
		}

		TabletScreenHost.SoftHideChildren(RectTransform);

		_uiRoot = UiPrimitives.CreateChild(RectTransform, "MkIIAccessScreen", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
		UiPrimitives.StretchFull(_uiRoot.GetComponent<RectTransform>());
		_uiRoot.GetComponent<Image>().color = ScreenTheme.LcdBlack;
		UiPrimitives.ConfigureVerticalLayout(_uiRoot.GetComponent<VerticalLayoutGroup>(), spacing: 10f, padding: new RectOffset(14, 14, 14, 14), expandHeight: false);

		TextMeshProUGUI header = UiPrimitives.CreateLabel(_uiRoot.transform, "MKII ACCESS CTRL", 18f, UiTheme.AccentOrange, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(header.gameObject.AddComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		_targetLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "NO TARGET", 15f, ScreenTheme.TextPrimary, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_targetLabel.gameObject.AddComponent<LayoutElement>(), 24f, flexibleWidth: 1f);

		_adminLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "ADMIN: ----", 16f, UiTheme.TextWarning, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_adminLabel.gameObject.AddComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		_userLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "USER:  ----", 16f, UiTheme.TextSuccess, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_userLabel.gameObject.AddComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		_hintLabel = UiPrimitives.CreateLabel(_uiRoot.transform, string.Empty, 12f, ScreenTheme.TextMuted);
		UiPrimitives.SetFixedHeight(_hintLabel.gameObject.AddComponent<LayoutElement>(), 42f, flexibleWidth: 1f);
	}
}
