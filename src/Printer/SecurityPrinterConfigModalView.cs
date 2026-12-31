// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Printer;

/// <summary>
/// Callback bundle wiring <see cref="SecurityPrinterConfigModalView"/> events back to <see cref="SecurityPrinterConfigModal"/>.
/// </summary>
internal readonly struct BadgeEncoderModalCallbacks {
	/// <summary>Invoked when any text input changes.</summary>
	public readonly Action OnInputsChanged;
	/// <summary>Invoked when a badge step button (<c>-1</c> / <c>+1</c>) is clicked.</summary>
	public readonly Action<int> OnStepBadge;
	/// <summary>Invoked when the randomise badge button is clicked.</summary>
	public readonly Action OnRandomiseBadge;
	/// <summary>Invoked when a validity preset tab is selected.</summary>
	public readonly Action<ValidityPreset> OnPresetSelected;
	/// <summary>Invoked when the auto-increment checkbox is toggled.</summary>
	public readonly Action<bool> OnAutoIncrementChanged;
	/// <summary>Invoked when Cancel is clicked.</summary>
	public readonly Action OnCancel;
	/// <summary>Invoked when Save is clicked.</summary>
	public readonly Action OnSave;

	/// <summary>Creates a callback bundle for <see cref="SecurityPrinterConfigModalView"/>.</summary>
	public BadgeEncoderModalCallbacks(
		Action onInputsChanged,
		Action<int> onStepBadge,
		Action onRandomiseBadge,
		Action<ValidityPreset> onPresetSelected,
		Action<bool> onAutoIncrementChanged,
		Action onCancel,
		Action onSave
	) {
		OnInputsChanged = onInputsChanged;
		OnStepBadge = onStepBadge;
		OnRandomiseBadge = onRandomiseBadge;
		OnPresetSelected = onPresetSelected;
		OnAutoIncrementChanged = onAutoIncrementChanged;
		OnCancel = onCancel;
		OnSave = onSave;
	}
}

/// <summary>Built widget references for <see cref="SecurityPrinterConfigModalView"/>.</summary>
internal sealed class BadgeEncoderModalWidgets {
	/// <summary>Root modal <see cref="GameObject"/>.</summary>
	public GameObject ModalRoot;
	/// <summary>Live formatted code preview label.</summary>
	public TextMeshProUGUI PreviewCodeLabel;
	/// <summary>Live validity and auto-increment preview subtitle.</summary>
	public TextMeshProUGUI PreviewSubLabel;
	/// <summary>Live Pharmacode barcode preview image.</summary>
	public RawImage BarcodeImage;
	/// <summary>Two-digit issuer input field.</summary>
	public TMP_InputField IssuerInput;
	/// <summary>Four-digit badge input field.</summary>
	public TMP_InputField BadgeInput;
	/// <summary>Validity preset tab buttons.</summary>
	public Button[] PresetTabs;
	/// <summary>Container row shown when the Custom validity tab is active.</summary>
	public GameObject CustomDaysRow;
	/// <summary>Relative day-count input for custom expiry.</summary>
	public TMP_InputField CustomDaysInput;
	/// <summary>Resolved target day label next to the custom duration field.</summary>
	public TextMeshProUGUI CustomDayResolvedLabel;
	/// <summary>Checkbox toggling post-print badge auto-increment.</summary>
	public Toggle AutoIncToggle;
	/// <summary>Validation error message label.</summary>
	public TextMeshProUGUI ErrorLabel;
}

/// <summary>Builds the top live badge preview card (formatted code, validity subtitle, and Pharmacode strip).</summary>
internal static class BadgeEncoderPreviewCard {
	/// <summary>Creates the live badge preview card under <paramref name="parent"/> and populates <paramref name="w"/>.</summary>
	public static void Build(Transform parent, BadgeEncoderModalWidgets w) {
		GameObject card = UiPrimitives.CreateChild(
			parent, "BadgePreviewCard", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(card.GetComponent<Image>(), UiAssets.RecessedSurface, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			card.GetComponent<HorizontalLayoutGroup>(), spacing: 12f, padding: new RectOffset(14, 14, 10, 10),
			expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(card.GetComponent<LayoutElement>(), 64f, flexibleWidth: 1f);

		GameObject textCol = UiPrimitives.CreateChild(
			card.transform, "PreviewTextCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(textCol.GetComponent<VerticalLayoutGroup>(), spacing: 2f, expandHeight: false);
		UiPrimitives.SetFixedHeight(textCol.GetComponent<LayoutElement>(), 44f, flexibleWidth: 1f);

		w.PreviewCodeLabel = UiPrimitives.CreateLabel(textCol.transform, "00-0001", 22f, UiTheme.TextPrimary, FontStyles.Bold);
		w.PreviewCodeLabel.enableWordWrapping = false;
		UiPrimitives.SetFixedHeight(w.PreviewCodeLabel, 26f, flexibleWidth: 1f);

		w.PreviewSubLabel = UiPrimitives.CreateLabel(textCol.transform, "Permanent", 12f, UiTheme.TextMuted);
		w.PreviewSubLabel.enableWordWrapping = false;
		UiPrimitives.SetFixedHeight(w.PreviewSubLabel, 16f, flexibleWidth: 1f);

		GameObject barcodeGo = UiPrimitives.CreateChild(
			card.transform, "BarcodePreview", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
		w.BarcodeImage = barcodeGo.GetComponent<RawImage>();
		w.BarcodeImage.raycastTarget = false;
		UiPrimitives.SetFixedSize(barcodeGo.GetComponent<LayoutElement>(), width: 152f, height: 24f);
	}
}

/// <summary>Constructs the Stationeers UIKit widget hierarchy for <see cref="SecurityPrinterConfigModalView"/>.</summary>
internal static class BadgeEncoderModalLayout {
	/// <summary>Creates the complete Badge Encoder modal hierarchy and wires <paramref name="cb"/>.</summary>
	public static BadgeEncoderModalWidgets Build(BadgeEncoderModalCallbacks cb) {
		BadgeEncoderModalWidgets w = new();
		(w.ModalRoot, RectTransform content) = ModalBuilder.Create("SecurityPrinterConfigModal", 500f, 410f, autoFitHeight: true);

		ModalBuilder.CreateHeader(content, "BADGE ENCODER");
		BadgeEncoderPreviewCard.Build(content, w);

		ModalBuilder.CreateSectionHeader(content, "Issuer & Badge");
		BuildIdInputRow(content, cb, w);

		ModalBuilder.CreateSectionHeader(content, "Validity");
		w.PresetTabs = BuildValidityTabs(content, cb.OnPresetSelected);
		BuildCustomDaysRow(content, cb.OnInputsChanged, w);

		w.AutoIncToggle = ButtonBuilder.CreateCheckbox(content, "Auto-increment badge", cb.OnAutoIncrementChanged);
		w.ErrorLabel = BuildErrorLabel(content);

		Button saveBtn = ModalBuilder.CreateCancelConfirmFooter(content, cb.OnCancel, cb.OnSave);
		ButtonBuilder.SetLabel(saveBtn, "Save");

		w.ModalRoot.SetActive(false);
		return w;
	}

	/// <summary>Builds the Issuer/Badge input fields alongside <c>-1</c>, <c>+1</c>, and <c>Rnd</c> steppers.</summary>
	private static void BuildIdInputRow(Transform parent, BadgeEncoderModalCallbacks cb, BadgeEncoderModalWidgets w) {
		GameObject row = ModalBuilder.CreateRow(parent, "IdInputRow", height: 38f, spacing: 6f);

		w.IssuerInput = CreateNumericField(row.transform, "00", maxChars: 2, width: 64f, cb.OnInputsChanged);

		TextMeshProUGUI dash = UiPrimitives.CreateLabel(row.transform, "-", 20f, UiTheme.TextMuted, FontStyles.Bold);
		dash.alignment = TextAlignmentOptions.Center;
		UiPrimitives.SetFixedSize(dash.gameObject.AddComponent<LayoutElement>(), width: 16f, height: 36f);

		w.BadgeInput = CreateNumericField(row.transform, "0001", maxChars: 4, width: 112f, cb.OnInputsChanged);

		ButtonBuilder.Create(row.transform, "-1", () => cb.OnStepBadge?.Invoke(-1), height: 36f, width: 44f);
		ButtonBuilder.Create(row.transform, "+1", () => cb.OnStepBadge?.Invoke(1), height: 36f, width: 44f);
		ButtonBuilder.Create(row.transform, "Rnd", cb.OnRandomiseBadge, height: 36f, width: 58f);
	}

	/// <summary>Creates a centred integer-only text input field wired to <paramref name="onChanged"/>.</summary>
	private static TMP_InputField CreateNumericField(
		Transform parent,
		string placeholder,
		int maxChars,
		float width,
		Action onChanged
	) {
		TMP_InputField field = InputFieldBuilder.Create(parent, placeholder, characterLimit: maxChars, height: 36f);
		field.contentType = TMP_InputField.ContentType.IntegerNumber;
		if (field.textComponent != null) {
			field.textComponent.alignment = TextAlignmentOptions.Center;
		}
		UiPrimitives.SetFixedSize(field.GetComponent<LayoutElement>(), width: width, height: 36f);
		field.onValueChanged.AddListener(_ => onChanged?.Invoke());
		return field;
	}

	/// <summary>Builds the segmented tab bar for Permanent, 1-day, 5-day, 20-day, and Custom validity presets.</summary>
	private static Button[] BuildValidityTabs(Transform parent, Action<ValidityPreset> onSelected) {
		GameObject tabBar = ButtonBuilder.CreateTabBar(parent, "ValidityTabBar");
		return new[] {
			ButtonBuilder.CreateTab(tabBar.transform, "Permanent", () => onSelected?.Invoke(ValidityPreset.Permanent)),
			ButtonBuilder.CreateTab(tabBar.transform, "1 Day", () => onSelected?.Invoke(ValidityPreset.OneDay)),
			ButtonBuilder.CreateTab(tabBar.transform, "5 Days", () => onSelected?.Invoke(ValidityPreset.FiveDays)),
			ButtonBuilder.CreateTab(tabBar.transform, "20 Days", () => onSelected?.Invoke(ValidityPreset.TwentyDays)),
			ButtonBuilder.CreateTab(tabBar.transform, "Custom", () => onSelected?.Invoke(ValidityPreset.Custom))
		};
	}

	/// <summary>Builds the relative day-count input row shown only when the Custom validity preset is selected.</summary>
	private static void BuildCustomDaysRow(Transform parent, Action onChanged, BadgeEncoderModalWidgets w) {
		w.CustomDaysRow = ModalBuilder.CreateRow(parent, "CustomDaysRow", height: 36f, spacing: 8f);

		TextMeshProUGUI prefix = UiPrimitives.CreateLabel(w.CustomDaysRow.transform, "Expires in", 13f, UiTheme.TextMuted);
		prefix.enableWordWrapping = false;
		UiPrimitives.SetFixedSize(prefix.gameObject.AddComponent<LayoutElement>(), width: 76f, height: 34f);

		w.CustomDaysInput = CreateNumericField(w.CustomDaysRow.transform, "10", maxChars: 4, width: 76f, onChanged);

		w.CustomDayResolvedLabel = UiPrimitives.CreateLabel(w.CustomDaysRow.transform, "days", 13f, UiTheme.TextMuted);
		w.CustomDayResolvedLabel.enableWordWrapping = false;
		UiPrimitives.SetFixedHeight(w.CustomDayResolvedLabel, 34f, flexibleWidth: 1f);

		w.CustomDaysRow.SetActive(false);
	}

	/// <summary>Creates the hidden validation error line above the modal footer.</summary>
	private static TextMeshProUGUI BuildErrorLabel(Transform parent) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(parent, string.Empty, 12f, UiTheme.TextDanger);
		UiPrimitives.SetFixedHeight(label, 20f, flexibleWidth: 1f);
		label.gameObject.SetActive(false);
		return label;
	}
}

/// <summary>
/// Holds and updates the uGUI controls for the non-diegetic <see cref="SecurityPrinterConfigModal"/>.
/// </summary>
internal sealed class SecurityPrinterConfigModalView {
	private readonly OwnedUnityResourceBag _resources = new();
	private readonly BadgeEncoderModalWidgets _w;

	/// <summary>Current text inside the 2-digit Issuer input.</summary>
	public string IssuerText {
		get => _w.IssuerInput.text;
		set => _w.IssuerInput.SetTextWithoutNotify(value ?? string.Empty);
	}

	/// <summary>Current text inside the 4-digit Badge input.</summary>
	public string BadgeText {
		get => _w.BadgeInput.text;
		set => _w.BadgeInput.SetTextWithoutNotify(value ?? string.Empty);
	}

	/// <summary>Current text inside the custom relative-days input.</summary>
	public string CustomDaysText {
		get => _w.CustomDaysInput.text;
		set => _w.CustomDaysInput.SetTextWithoutNotify(value ?? string.Empty);
	}

	/// <summary>Builds the Badge Encoder modal widget hierarchy.</summary>
	public SecurityPrinterConfigModalView(BadgeEncoderModalCallbacks cb) {
		_w = BadgeEncoderModalLayout.Build(cb);
		_resources.Track(_w.ModalRoot);
	}

	/// <summary>Updates the live badge preview header and Pharmacode strip.</summary>
	public void SetPreview(string formattedCode, string subtitle, Texture2D barcodeTex) {
		_w.PreviewCodeLabel.text = formattedCode;
		_w.PreviewSubLabel.text = subtitle;
		_w.BarcodeImage.texture = barcodeTex;
		_w.BarcodeImage.enabled = barcodeTex != null;
	}

	/// <summary>Highlights the active validity preset tab and toggles the custom duration row.</summary>
	public void SetActivePreset(ValidityPreset preset, string resolvedDayText) {
		int activeIdx = (int)preset;
		for (int i = 0; i < _w.PresetTabs.Length; i++) {
			ButtonBuilder.SetTabActive(_w.PresetTabs[i], i == activeIdx);
		}
		bool isCustom = preset == ValidityPreset.Custom;
		if (_w.CustomDaysRow.activeSelf != isCustom) {
			_w.CustomDaysRow.SetActive(isCustom);
		}
		_w.CustomDayResolvedLabel.text = resolvedDayText ?? string.Empty;
	}

	/// <summary>Updates the auto-increment checkbox state without re-triggering its callback.</summary>
	public void SetAutoIncrement(bool enabled) => _w.AutoIncToggle.SetIsOnWithoutNotify(enabled);

	/// <summary>Shows or clears the validation error line.</summary>
	public void SetError(string message) {
		bool hasError = !string.IsNullOrEmpty(message);
		_w.ErrorLabel.text = message ?? string.Empty;
		if (_w.ErrorLabel.gameObject.activeSelf != hasError) {
			_w.ErrorLabel.gameObject.SetActive(hasError);
		}
	}

	/// <summary>Shows or hides the modal root and optionally focuses the badge field.</summary>
	public void SetVisible(bool visible, bool focusBadge = false) {
		if (_w.ModalRoot != null) {
			_w.ModalRoot.SetActive(visible);
		}
		if (visible && focusBadge) {
			_w.BadgeInput.ActivateInputField();
		}
	}

	/// <summary>Destroys the modal root <see cref="GameObject"/> if still alive.</summary>
	public void Destroy() => _resources.DestroyAll();
}
