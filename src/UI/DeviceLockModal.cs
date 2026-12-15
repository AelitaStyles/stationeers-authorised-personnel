// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Bureaucracy.Access;
using Bureaucracy.Networking;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Bureaucracy.UI;

/// <summary>
/// UIKit modal for viewing and editing a device's dual-code MkII lock
/// (Admin mask + User mask, e.g. <c>01-00**</c> and <c>04-1***</c>).
/// Shared by both standalone <c>AccessControllerMkII</c> and <c>DelightfulDiegetics</c> compat.
/// </summary>
public sealed class DeviceLockModal : ModalWindowBase {
	private static readonly SingletonModalHost<DeviceLockModal> Host =
		new("Bureaucracy_DeviceLockModalHost");

	private GameObject _modalRoot;
	private bool _uiBuilt;
	private TextMeshProUGUI _titleLabel;
	private TextMeshProUGUI _subtitleLabel;
	private TMP_InputField _adminInput;
	private TMP_InputField _userInput;
	private TextMeshProUGUI _statusLabel;
	private Button _useCardButton;
	private Button _useIssuerButton;
	private Button _saveButton;
	private Button _clearButton;

	private Thing _target;
	private Human _actor;

	/// <inheritdoc />
	protected override string InputStateKey => "Bureaucracy_DeviceLockModal";

	/// <summary>Opens the dual-code lock editor for <paramref name="target"/>.</summary>
	public static void Show(Thing target, Human actor) {
		if (GameManager.IsBatchMode || !target.IsAlive() || !target.HasAccessState) {
			return;
		}

		DeviceLockModal instance = Host.GetOrCreate();
		if (instance == null) {
			return;
		}
		if (!instance._uiBuilt) {
			instance.BuildUi();
			instance._uiBuilt = true;
		}
		instance.OpenFor(target, actor);
	}

	/// <summary>Destroys the singleton modal on shutdown or world teardown.</summary>
	public static void Reset() => Host.Reset();

	/// <inheritdoc />
	protected override void OnEscapePressed() => CloseModal();

	/// <inheritdoc />
	protected override void OnSubmitPressed() => SaveAndClose();

	/// <inheritdoc />
	protected override void Update() {
		if (IsModalInputAcquired && !_target.IsAlive()) {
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
		(_modalRoot, RectTransform content) = ModalBuilder.Create("BureaucracyDeviceLockModal", 520f, 400f, autoFitHeight: true);

		_titleLabel = ModalBuilder.CreateHeader(content, "MKII DEVICE ACCESS");

		_subtitleLabel = UiPrimitives.CreateLabel(content, "Use 6 digits or * wildcards (e.g. 04-12**, 01-0001, or blank).", 12f, UiTheme.TextMuted);
		UiPrimitives.SetFixedHeight(_subtitleLabel.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);

		ModalBuilder.CreateSectionHeader(content, "Admin Mask (Operate + Edit Lock)");
		_adminInput = InputFieldBuilder.Create(content, "NONE (e.g. 01-00**)", characterLimit: 8, height: 38f);

		ModalBuilder.CreateSectionHeader(content, "User Mask (Operate Only)");
		_userInput = InputFieldBuilder.Create(content, "NONE (e.g. 04-1***)", characterLimit: 8, height: 38f);

		// Quick helpers row
		GameObject helperRow = ModalBuilder.CreateRow(content, "HelperRow", height: 32f, spacing: 6f);
		_useCardButton = ButtonBuilder.Create(helperRow.transform, "Use Held Card (Admin)", () => FillFromHeldCard(isAdmin: true, issuerWildcard: false), height: 30f);
		_useIssuerButton = ButtonBuilder.Create(helperRow.transform, "Use Held Issuer (User)", () => FillFromHeldCard(isAdmin: false, issuerWildcard: true), height: 30f);

		_statusLabel = UiPrimitives.CreateLabel(content, string.Empty, 12f, UiTheme.TextMuted);
		UiPrimitives.SetFixedHeight(_statusLabel.gameObject.AddComponent<LayoutElement>(), 22f, flexibleWidth: 1f);

		// Footer buttons
		GameObject footer = ModalBuilder.CreateRow(content, "FooterRow", height: 38f, spacing: 8f);
		ButtonBuilder.Create(footer.transform, "Cancel", CloseModal, height: 36f);
		_clearButton = ButtonBuilder.Create(footer.transform, "Unlock", ClearAndClose, height: 36f);
		_saveButton = ButtonBuilder.Create(footer.transform, "Apply", SaveAndClose, height: 36f, style: ButtonStyle.Primary);

		_modalRoot.SetActive(false);
	}

	private void OpenFor(Thing target, Human actor) {
		_target = target;
		_actor = actor;

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(target);
		bool canAdmin = DeviceLockRegistry.CanAdminister(target, actor);

		_titleLabel.text = $"MKII ACCESS: {target.DisplayName.ToUpperInvariant()}";
		_adminInput.text = rule.AdminMask.IsSet ? rule.AdminMask.ToString() : string.Empty;
		_userInput.text = rule.UserMask.IsSet ? rule.UserMask.ToString() : string.Empty;

		_adminInput.interactable = canAdmin;
		_userInput.interactable = canAdmin;
		_useCardButton.interactable = canAdmin;
		_useIssuerButton.interactable = canAdmin;
		_saveButton.interactable = canAdmin;
		_clearButton.interactable = canAdmin && rule.HasLock;

		if (!canAdmin) {
			_statusLabel.text = "Access denied: Admin MkII card required.";
			_statusLabel.color = UiTheme.TextDanger;
		} else {
			_statusLabel.text = rule.HasLock ? "Authorised to edit lock." : "Unlocked. Set an Admin or User mask.";
			_statusLabel.color = UiTheme.TextMuted;
		}

		_modalRoot.SetActive(true);
		AcquireModalInput();
		if (canAdmin) {
			_adminInput.ActivateInputField();
		}
	}

	private void FillFromHeldCard(bool isAdmin, bool issuerWildcard) {
		if (!_actor.IsAlive()) {
			return;
		}
		List<AccessCode> codes = DeviceLockRegistry.CollectValidCodes(_actor);
		if (codes.Count == 0) {
			_statusLabel.text = "No valid MkII card held or in Uniform.";
			_statusLabel.color = UiTheme.TextWarning;
			return;
		}
		AccessCode first = codes[0];
		AccessMask mask = issuerWildcard ? AccessMask.FromIssuer(first.Issuer) : AccessMask.FromCode(first);
		if (isAdmin) {
			_adminInput.text = mask.ToString();
		} else {
			_userInput.text = mask.ToString();
		}
	}

	private void ClearAndClose() {
		if (!_target.IsAlive()) {
			CloseModal();
			return;
		}
		BureaucracyNetwork.RequestSetDeviceRule(_target, _actor, DeviceAccessRule.Unlocked);
		CloseModal();
	}

	private void SaveAndClose() {
		if (!_target.IsAlive()) {
			CloseModal();
			return;
		}

		if (!DeviceLockRegistry.CanAdminister(_target, _actor)) {
			_statusLabel.text = "Access denied: Admin MkII card required.";
			_statusLabel.color = UiTheme.TextDanger;
			return;
		}

		if (!AccessMask.TryParse(_adminInput.text, out AccessMask adminMask)) {
			_statusLabel.text = "Invalid Admin mask. Use 6 digits or * (e.g. 01-00**).";
			_statusLabel.color = UiTheme.TextDanger;
			return;
		}

		if (!AccessMask.TryParse(_userInput.text, out AccessMask userMask)) {
			_statusLabel.text = "Invalid User mask. Use 6 digits or * (e.g. 04-1***).";
			_statusLabel.color = UiTheme.TextDanger;
			return;
		}

		DeviceAccessRule rule = new(adminMask, userMask);
		BureaucracyNetwork.RequestSetDeviceRule(_target, _actor, rule);
		CloseModal();
	}

	/// <inheritdoc />
	public override void CloseModal() {
		_target = null;
		_actor = null;
		if (_modalRoot != null) {
			_modalRoot.SetActive(false);
		}
		ReleaseModalInput();
	}
}
