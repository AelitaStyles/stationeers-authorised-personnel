// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Printer;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Compat;

/// <summary>Built uGUI widget references for <see cref="DelightfulDiegeticsCardEncoderPage"/>.</summary>
internal readonly struct DiegeticCardEncoderWidgets {
	/// <summary>Root page object toggled when opening or closing the encoder.</summary>
	public readonly GameObject Root;
	/// <summary>Inline error line shown only when the entered ID is invalid.</summary>
	public readonly TextMeshProUGUI ErrorLabel;
	/// <summary>Inline text input for the 6-digit MkII card ID.</summary>
	public readonly ScreenInlineInput IdInput;
	/// <summary>Readout label inside the Expiry cycle row.</summary>
	public readonly TextMeshProUGUI ExpiryValue;
	/// <summary>Toggle controlling automatic badge increment.</summary>
	public readonly Toggle AutoIncToggle;

	/// <summary>Initialises the widget reference bundle.</summary>
	public DiegeticCardEncoderWidgets(
		GameObject root,
		TextMeshProUGUI errorLabel,
		ScreenInlineInput idInput,
		TextMeshProUGUI expiryValue,
		Toggle autoIncToggle
	) {
		Root = root;
		ErrorLabel = errorLabel;
		IdInput = idInput;
		ExpiryValue = expiryValue;
		AutoIncToggle = autoIncToggle;
	}
}

/// <summary>
/// Builds the compact diegetic layout for <see cref="DelightfulDiegeticsCardEncoderPage"/>
/// matching Delightful Diegetics' inline input and stepper style.
/// </summary>
internal static class DiegeticCardEncoderLayout {
	/// <summary>Builds the diegetic Badge Encoder page hierarchy under <paramref name="parent"/>.</summary>
	public static DiegeticCardEncoderWidgets Build(
		Transform parent,
		Action<int> onStepExpiry,
		Action<bool> onAutoIncChanged,
		Action onBack,
		Action onSave
	) {
		GameObject root = ScreenBuilder.CreatePage(parent, "AuthorisedPersonnelCardEncoderPage", spacing: 6f);
		ScreenBuilder.CreateHeader(root.transform, "ENCODE");

		TextMeshProUGUI errorLabel = ScreenFormHelpers.CreateStatusBanner(root.transform, height: 16f, fontSize: 11.5f);

		ScreenInlineInput idInput = ScreenFormHelpers.CreateLabeledInlineInput(root.transform, "ID", "00-0001", 7, onSave, labelHeight: 16f, labelFontSize: 11f, inputHeight: 32f, inputFontSize: 14f);
		TextMeshProUGUI expiryValue = ScreenButtonBuilder.CreateStepperRow(
			root.transform, "EXPIRY", "Permanent", onStepExpiry, height: 30f, buttonWidth: 32f, spacing: 4f);
		Toggle autoIncToggle = ScreenButtonBuilder.CreateToggle(root.transform, "AUTO +1", initialValue: false, onAutoIncChanged, height: 30f);

		ScreenFormHelpers.CreateSpacer(root.transform);

		GameObject footer = ScreenBuilder.CreateRow(root.transform, "EncoderFooter", height: 34f, spacing: 6f);
		ScreenButtonBuilder.Create(footer.transform, "BACK", onBack, height: 34f, variant: ScreenVariant.Neutral);
		ScreenButtonBuilder.Create(footer.transform, "SAVE", onSave, height: 34f, variant: ScreenVariant.Light);

		root.SetActive(false);
		return new DiegeticCardEncoderWidgets(root, errorLabel, idInput, expiryValue, autoIncToggle);
	}
}

/// <summary>
/// Diegetic WorldSpace Badge Encoder page mounted on a Delightful Diegetics Security Printer monitor
/// as a sibling of <c>FabricatorIdlePage</c>.
/// </summary>
internal sealed class DelightfulDiegeticsCardEncoderPage {
	private static readonly ValidityPreset[] ExpiryCycle = {
		ValidityPreset.Permanent,
		ValidityPreset.OneDay,
		ValidityPreset.FiveDays,
		ValidityPreset.TwentyDays
	};

	private readonly DiegeticCardEncoderWidgets _widgets;
	private readonly Action _onClosed;

	private SecurityPrinter _printer;
	private int _expiryIndex;
	private int _expiryDay;
	private bool _autoIncrement;

	/// <summary>Whether the underlying uGUI controls are still alive.</summary>
	public bool IsReady => _widgets.Root != null;

	/// <summary>Whether the diegetic encoder page is currently visible on the monitor.</summary>
	public bool IsOpen => _widgets.Root != null && _widgets.Root.activeSelf;

	/// <summary>Constructs the inline diegetic Badge Encoder page under <paramref name="screenContent"/>.</summary>
	public DelightfulDiegeticsCardEncoderPage(Transform screenContent, Action onClosed) {
		_onClosed = onClosed;
		_widgets = DiegeticCardEncoderLayout.Build(
			screenContent,
			StepExpiry,
			OnAutoIncChanged,
			Close,
			SaveAndClose
		);
	}

	/// <summary>Loads <paramref name="printer"/>'s current stamp config and shows the diegetic encoder page.</summary>
	public void Open(SecurityPrinter printer) {
		if (!IsReady || !printer.IsAlive()) {
			return;
		}

		_printer = printer;
		SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
		_expiryDay = cfg.ExpiryDay;
		_autoIncrement = cfg.AutoIncrementBadge;

		int currentDay = (int)WorldManager.DaysPast;
		ValidityPreset detected = SecurityPrinterEncoderFormatter.DetectPreset(_expiryDay, currentDay);
		_expiryIndex = detected == ValidityPreset.Custom ? 0 : (int)detected;

		_widgets.IdInput.SetValue(cfg.Code.ToString());
		_widgets.AutoIncToggle.SetIsOnWithoutNotify(_autoIncrement);
		_widgets.ErrorLabel.gameObject.SetActive(false);
		_widgets.Root.SetActive(true);
		RefreshExpiryLabel();
	}

	/// <summary>Hides the diegetic encoder page and notifies its host to restore the Idle page if needed.</summary>
	public void Close() {
		if (!IsOpen) {
			return;
		}
		_widgets.IdInput?.Blur();
		_widgets.Root.SetActive(false);
		_printer = null;
		_onClosed?.Invoke();
	}

	/// <summary>Silently hides the page when Delightful Diegetics transitions away from Idle mode.</summary>
	public void HideSilently() {
		_widgets.IdInput?.Blur();
		if (_widgets.Root != null && _widgets.Root.activeSelf) {
			_widgets.Root.SetActive(false);
		}
		_printer = null;
	}

	/// <summary>Closes the page automatically if the bound printer loses power, dies, or becomes unauthorised.</summary>
	public void ValidateOpenState(SecurityPrinter printer) {
		if (!IsOpen) {
			return;
		}
		bool authorised = printer.IsAlive()
			&& (!DeviceLockRegistry.HasMkIILock(printer) || DeviceLockRegistry.CanOperate(printer, Human.LocalHuman));
		if (!authorised || !printer.Powered || !printer.OnOff) {
			Close();
		}
	}

	/// <summary>Cycles the card validity preset backward or forward and recalculates the expiry day.</summary>
	private void StepExpiry(int delta) {
		_expiryIndex = (_expiryIndex + delta + ExpiryCycle.Length) % ExpiryCycle.Length;
		int currentDay = (int)WorldManager.DaysPast;
		_expiryDay = SecurityPrinterEncoderFormatter.ComputeExpiryDay(ExpiryCycle[_expiryIndex], currentDay);
		RefreshExpiryLabel();
	}

	/// <summary>Stores the updated auto-increment toggle state.</summary>
	private void OnAutoIncChanged(bool enabled) => _autoIncrement = enabled;

	/// <summary>Validates authorisation and 6-digit ID input, submits the printer config update, and closes the encoder.</summary>
	private void SaveAndClose() {
		if (!_printer.IsAlive()) {
			Close();
			return;
		}
		if (DeviceLockRegistry.HasMkIILock(_printer) && !DeviceLockRegistry.CanOperate(_printer, Human.LocalHuman)) {
			Close();
			return;
		}

		if (!AccessCode.TryParse(_widgets.IdInput.Value ?? string.Empty, out AccessCode code)) {
			_widgets.ErrorLabel.text = "INVALID ID";
			_widgets.ErrorLabel.gameObject.SetActive(true);
			return;
		}

		SecurityPrinterCardConfig next = new() {
			Code = code,
			ExpiryDay = _expiryDay,
			AutoIncrementBadge = _autoIncrement
		};
		AuthorisedPersonnelNetwork.RequestSetPrinterConfig(_printer, next, Human.LocalHuman);
		Close();
	}

	/// <summary>Updates the expiry stepper text readout for the current world day.</summary>
	private void RefreshExpiryLabel() {
		if (!IsReady) {
			return;
		}
		int currentDay = (int)WorldManager.DaysPast;
		_widgets.ExpiryValue.text = SecurityPrinterEncoderFormatter.FormatValidityReadout(_expiryDay, currentDay);
	}
}
