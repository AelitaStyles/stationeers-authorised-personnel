// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Printer;
using AuthorisedPersonnel.UI;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Standalone MkII Access Controller tablet cartridge used when <c>DelightfulDiegetics</c>
/// is not installed. Displays the aimed device's Admin and User masks and opens
/// <see cref="DeviceLockModal"/> (or <see cref="SecurityPrinterConfigModal"/> for a Security Printer) on scan.
/// </summary>
public class AccessControllerMkII : Cartridge {
	private AccessControllerScreenView _screenView;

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
			return target is SecurityPrinter ? "Configure Badge" : "Configure Access";
		}
	}

	/// <inheritdoc />
	public override void Awake() {
		base.Awake();
		if (!GameManager.IsBatchMode && RectTransform != null) {
			_screenView = new AccessControllerScreenView(RectTransform);
		}
	}

	/// <inheritdoc />
	public override void OnScreenUpdate() {
		base.OnScreenUpdate();
		if (GameManager.IsBatchMode || _screenView == null || !_screenView.IsReady) {
			return;
		}

		Thing target = ScannedThing;
		if (!target.IsAlive()) {
			_screenView.SetText("NO TARGET", "ADMIN: ----", "USER:  ----");
			return;
		}

		string targetName = (target.DisplayName ?? string.Empty).ToUpperInvariant();
		if (target is SecurityPrinter printer) {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
			string expiry = cfg.ExpiryDay > 0 ? $"EXPIRY: DAY {cfg.ExpiryDay}" : "EXPIRY: PERMANENT";
			_screenView.SetText(targetName, $"ID: {cfg.Code}", expiry);
			return;
		}

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(target);
		Human holder = Tablet.IsAlive() ? Tablet.RootParentHuman : null;
		string status = DeviceLockRegistry.CanAdminister(target, holder) ? null : "ADMIN CARD REQUIRED";
		_screenView.SetText(targetName, $"ADMIN: {rule.AdminMask}", $"USER:  {rule.UserMask}", status);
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
			Human holder = Tablet.IsAlive() ? Tablet.RootParentHuman : null;
			DeviceLockModal.Show(thing, holder);
		}
	}
}
