// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Bureaucracy.Access;
using Bureaucracy.Networking;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Bureaucracy.Printer;

/// <summary>
/// UIKit modal for configuring the Issuer-Badge ID (<c>00-0000</c>), optional expiry day,
/// and badge auto-increment on a <see cref="SecurityPrinter"/>.
/// </summary>
internal sealed class SecurityPrinterConfigModal : ModalWindowBase {
	private static readonly SingletonModalHost<SecurityPrinterConfigModal> Host =
		new("Bureaucracy_SecurityPrinterConfigHost");

	private GameObject _modalRoot;
	private bool _uiBuilt;
	private TMP_InputField _codeInput;
	private TMP_InputField _expiryInput;
	private TextMeshProUGUI _statusLabel;
	private TextMeshProUGUI _autoIncLabel;
	private bool _autoIncrement;
	private SecurityPrinter _printer;

	/// <inheritdoc />
	protected override string InputStateKey => "Bureaucracy_SecurityPrinterConfig";

	/// <summary>Opens the configuration modal for <paramref name="printer"/>.</summary>
	public static void Show(SecurityPrinter printer) {
		if (GameManager.IsBatchMode || !printer.IsAlive()) {
			return;
		}

		SecurityPrinterConfigModal instance = Host.GetOrCreate();
		if (instance == null) {
			return;
		}
		if (!instance._uiBuilt) {
			instance.BuildUi();
			instance._uiBuilt = true;
		}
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
		if (_modalRoot != null) {
			Destroy(_modalRoot);
			_modalRoot = null;
		}
		Host.NotifyDestroyed(this);
	}

	private void BuildUi() {
		(_modalRoot, RectTransform content) = ModalBuilder.Create("SecurityPrinterConfigModal", 500f, 380f, autoFitHeight: true);

		ModalBuilder.CreateHeader(content, "MKII ACCESS CARD CONFIG");
		ModalBuilder.CreateSectionHeader(content, "ID Code (Issuer-Badge, e.g. 04-1337)");
		_codeInput = InputFieldBuilder.Create(content, "00-0001", characterLimit: 8, height: 38f);

		ModalBuilder.CreateSectionHeader(content, "Expiry Day (0 = Permanent)");
		_expiryInput = InputFieldBuilder.Create(content, "0", characterLimit: 6, height: 38f);

		// Quick expiry preset row
		GameObject presetRow = ModalBuilder.CreateRow(content, "PresetRow", height: 32f, spacing: 6f);
		ButtonBuilder.Create(presetRow.transform, "Never", () => SetExpiryOffset(0), height: 30f);
		ButtonBuilder.Create(presetRow.transform, "+1 Day", () => SetExpiryOffset(1), height: 30f);
		ButtonBuilder.Create(presetRow.transform, "+5 Days", () => SetExpiryOffset(5), height: 30f);
		ButtonBuilder.Create(presetRow.transform, "+20 Days", () => SetExpiryOffset(20), height: 30f);

		// Auto-increment toggle button
		Button autoBtn = ButtonBuilder.Create(content, "Auto-Increment Badge: OFF", ToggleAutoIncrement, height: 32f);
		_autoIncLabel = autoBtn.GetComponentInChildren<TextMeshProUGUI>();

		_statusLabel = UiPrimitives.CreateLabel(content, string.Empty, 12f, UiTheme.TextMuted);
		UiPrimitives.SetFixedHeight(_statusLabel.gameObject.AddComponent<LayoutElement>(), 22f, flexibleWidth: 1f);

		// Footer buttons
		GameObject footer = ModalBuilder.CreateRow(content, "FooterRow", height: 38f, spacing: 8f);
		ButtonBuilder.Create(footer.transform, "Cancel", CloseModal, height: 36f);
		ButtonBuilder.Create(footer.transform, "Save", SaveAndClose, height: 36f, style: ButtonStyle.Primary);

		_modalRoot.SetActive(false);
	}

	private void OpenFor(SecurityPrinter printer) {
		_printer = printer;
		SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
		_codeInput.text = cfg.Code.ToString();
		_expiryInput.text = cfg.ExpiryDay.ToString(CultureInfo.InvariantCulture);
		_autoIncrement = cfg.AutoIncrementBadge;
		RefreshAutoIncLabel();
		_statusLabel.text = $"Current World Day: {WorldManager.DaysPast}";
		_statusLabel.color = UiTheme.TextMuted;

		_modalRoot.SetActive(true);
		AcquireModalInput();
		_codeInput.ActivateInputField();
	}

	private void SetExpiryOffset(int daysFromNow) {
		int target = daysFromNow > 0 ? (int)WorldManager.DaysPast + daysFromNow : 0;
		_expiryInput.text = target.ToString(CultureInfo.InvariantCulture);
	}

	private void ToggleAutoIncrement() {
		_autoIncrement = !_autoIncrement;
		RefreshAutoIncLabel();
	}

	private void RefreshAutoIncLabel() {
		if (_autoIncLabel != null) {
			_autoIncLabel.text = _autoIncrement ? "Auto-Increment Badge: ON" : "Auto-Increment Badge: OFF";
		}
	}

	private void SaveAndClose() {
		if (!_printer.IsAlive()) {
			CloseModal();
			return;
		}

		if (DeviceLockRegistry.HasMkIILock(_printer) && !DeviceLockRegistry.CanOperate(_printer, Human.LocalHuman)) {
			_statusLabel.text = "Access denied: MkII card required.";
			_statusLabel.color = UiTheme.TextDanger;
			return;
		}

		if (!AccessCode.TryParse(_codeInput.text, out AccessCode parsedCode)) {
			_statusLabel.text = "Invalid ID code. Use 6 digits (e.g. 04-1337).";
			_statusLabel.color = UiTheme.TextDanger;
			return;
		}

		int expiryDay = 0;
		string expText = (_expiryInput.text ?? string.Empty).Trim();
		if (!string.IsNullOrEmpty(expText)) {
			if (!int.TryParse(expText, NumberStyles.Integer, CultureInfo.InvariantCulture, out expiryDay) || expiryDay < 0) {
				_statusLabel.text = "Invalid expiry day. Use 0 for permanent or a positive day.";
				_statusLabel.color = UiTheme.TextDanger;
				return;
			}
		}

		SecurityPrinterCardConfig next = new() {
			Code = parsedCode,
			ExpiryDay = expiryDay,
			AutoIncrementBadge = _autoIncrement
		};
		BureaucracyNetwork.RequestSetPrinterConfig(_printer, next, Human.LocalHuman);
		CloseModal();
	}

	/// <inheritdoc />
	public override void CloseModal() {
		_printer = null;
		if (_modalRoot != null) {
			_modalRoot.SetActive(false);
		}
		ReleaseModalInput();
	}
}
