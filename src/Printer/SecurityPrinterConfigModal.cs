// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Motherboards;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace AuthorisedPersonnel.Printer;

/// <summary>
/// UIKit Badge Encoder modal for configuring a <see cref="SecurityPrinter"/>'s Issuer-Badge ID,
/// validity duration, and badge auto-increment when Delightful Diegetics is absent or via Shift+Interact.
/// </summary>
internal sealed class SecurityPrinterConfigModal : ModalWindowBase {
	private static readonly SingletonModalHost<SecurityPrinterConfigModal> Host =
		new("AuthorisedPersonnel_SecurityPrinterConfigHost");
	private static readonly System.Random BadgeRng = new();

	private SecurityPrinterConfigModalView _view;
	private SecurityPrinter _printer;
	private ValidityPreset _preset;
	private bool _autoIncrement;

	/// <inheritdoc />
	protected override string InputStateKey => "AuthorisedPersonnel_SecurityPrinterConfig";

	/// <summary>Opens the Badge Encoder modal for <paramref name="printer"/>.</summary>
	public static void Show(SecurityPrinter printer) {
		if (GameManager.IsBatchMode || !printer.IsAlive()) {
			return;
		}

		SecurityPrinterConfigModal instance = Host.GetOrCreate();
		if (instance == null) {
			return;
		}
		instance._view ??= new SecurityPrinterConfigModalView(new BadgeEncoderModalCallbacks(
			instance.RefreshPreview,
			instance.StepBadge,
			instance.RandomiseBadge,
			instance.SelectPreset,
			instance.SetAutoIncrement,
			instance.CloseModal,
			instance.SaveAndClose
		));
		instance.OpenFor(printer);
	}

	/// <summary>Destroys the singleton modal on shutdown or world teardown.</summary>
	public static void Reset() => Host.Reset();

	/// <inheritdoc />
	protected override void OnEscapePressed() => CloseModal();

	/// <inheritdoc />
	protected override void OnSubmitPressed() => SaveAndClose();

	/// <inheritdoc />
	protected override void Update() {
		if (IsModalInputAcquired && !_printer.IsAlive()) {
			CloseModal();
			return;
		}
		base.Update();
	}

	/// <inheritdoc />
	protected override void OnDestroy() {
		base.OnDestroy();
		_view?.Destroy();
		_view = null;
		Host.NotifyDestroyed(this);
	}

	/// <inheritdoc />
	public override void CloseModal() {
		_printer = null;
		_view?.SetVisible(false);
		ReleaseModalInput();
	}

	/// <summary>Loads <paramref name="printer"/>'s current configuration into the modal widgets and acquires input.</summary>
	private void OpenFor(SecurityPrinter printer) {
		_printer = printer;
		int currentDay = (int)WorldManager.DaysPast;
		SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);

		_view.IssuerText = cfg.Code.Issuer.ToString("D2", CultureInfo.InvariantCulture);
		_view.BadgeText = cfg.Code.Badge.ToString("D4", CultureInfo.InvariantCulture);

		_preset = SecurityPrinterEncoderFormatter.DetectPreset(cfg.ExpiryDay, currentDay);
		int initialDays = cfg.ExpiryDay > currentDay ? cfg.ExpiryDay - currentDay : 10;
		_view.CustomDaysText = initialDays.ToString(CultureInfo.InvariantCulture);

		_autoIncrement = cfg.AutoIncrementBadge;
		_view.SetAutoIncrement(_autoIncrement);
		_view.SetError(null);

		RefreshPreview();
		_view.SetVisible(true, focusBadge: true);
		AcquireModalInput();
	}

	/// <summary>Adjusts the 4-digit badge field by <paramref name="delta"/> with wrap-around and refreshes the preview.</summary>
	private void StepBadge(int delta) {
		int issuer = ParseOrDefault(_view.IssuerText, 0, 99);
		int badge = ParseOrDefault(_view.BadgeText, 0, 9999);
		badge = SecurityPrinterEncoderFormatter.StepBadge(badge, delta);
		_view.IssuerText = issuer.ToString("D2", CultureInfo.InvariantCulture);
		_view.BadgeText = badge.ToString("D4", CultureInfo.InvariantCulture);
		RefreshPreview();
	}

	/// <summary>Generates a random 4-digit badge number (<c>0001..9999</c>) and refreshes the preview.</summary>
	private void RandomiseBadge() {
		int badge = BadgeRng.Next(1, 10000);
		_view.BadgeText = badge.ToString("D4", CultureInfo.InvariantCulture);
		RefreshPreview();
	}

	/// <summary>Switches the active validity preset tab and refreshes the preview.</summary>
	private void SelectPreset(ValidityPreset preset) {
		_preset = preset;
		RefreshPreview();
	}

	/// <summary>Updates the auto-increment toggle state and refreshes the preview subtitle.</summary>
	private void SetAutoIncrement(bool enabled) {
		_autoIncrement = enabled;
		RefreshPreview();
	}

	/// <summary>Recomputes the live formatted code, validity subtitle, and Pharmacode preview from current inputs.</summary>
	private void RefreshPreview() {
		int currentDay = (int)WorldManager.DaysPast;
		bool codeOk = SecurityPrinterEncoderFormatter.TryParseParts(_view.IssuerText, _view.BadgeText, out AccessCode code);
		bool expiryOk = TryResolveExpiryDay(currentDay, out int expiryDay);

		string customHint = expiryOk && expiryDay > 0 ? $"days  (Day {expiryDay})" : "days";
		_view.SetActivePreset(_preset, customHint);

		string codeDisplay = codeOk ? code.ToString() : "-- ----";
		string subtitle = expiryOk
			? SecurityPrinterEncoderFormatter.FormatPreviewSubtitle(code, expiryDay, currentDay, _autoIncrement)
			: "Invalid duration";

		ColorSwatch whiteSwatch = GameManager.GetColorSwatch((int)ColorType.White);
		Texture2D barcode = codeOk ? AccessBarcodeGenerator.GetOrCreate(code, whiteSwatch) : null;
		_view.SetPreview(codeDisplay, subtitle, barcode);
		_view.SetError(null);
	}

	/// <summary>Resolves the target expiry day from either the active preset or the custom relative-days input.</summary>
	private bool TryResolveExpiryDay(int currentDay, out int expiryDay) {
		if (_preset != ValidityPreset.Custom) {
			expiryDay = SecurityPrinterEncoderFormatter.ComputeExpiryDay(_preset, currentDay);
			return true;
		}
		string raw = (_view.CustomDaysText ?? string.Empty).Trim();
		if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int days) && days > 0) {
			expiryDay = currentDay + days;
			return true;
		}
		expiryDay = 0;
		return false;
	}

	/// <summary>Validates authorisation and input fields, submits the updated config, and closes the modal.</summary>
	private void SaveAndClose() {
		if (!_printer.IsAlive()) {
			CloseModal();
			return;
		}
		if (DeviceLockRegistry.HasMkIILock(_printer) && !DeviceLockRegistry.CanOperate(_printer, Human.LocalHuman)) {
			_view.SetError("Access denied.");
			return;
		}
		if (!SecurityPrinterEncoderFormatter.TryParseParts(_view.IssuerText, _view.BadgeText, out AccessCode parsedCode)) {
			_view.SetError("Invalid ID.");
			return;
		}

		int currentDay = (int)WorldManager.DaysPast;
		if (!TryResolveExpiryDay(currentDay, out int expiryDay)) {
			_view.SetError("Invalid duration.");
			return;
		}

		SecurityPrinterCardConfig next = new() {
			Code = parsedCode,
			ExpiryDay = expiryDay,
			AutoIncrementBadge = _autoIncrement
		};
		AuthorisedPersonnelNetwork.RequestSetPrinterConfig(_printer, next, Human.LocalHuman);
		CloseModal();
	}

	/// <summary>Parses a bounded integer from <paramref name="raw"/> or returns <paramref name="min"/> when invalid.</summary>
	private static int ParseOrDefault(string raw, int min, int max) {
		if (int.TryParse((raw ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int val)
			&& val >= min && val <= max) {
			return val;
		}
		return min;
	}
}
