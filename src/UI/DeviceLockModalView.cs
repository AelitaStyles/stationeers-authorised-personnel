// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.UI;

/// <summary>Label presets for <see cref="DeviceLockModal"/>.</summary>
public readonly struct DeviceLockModalLabels {
	/// <summary>Default labels for access-capable devices.</summary>
	public static readonly DeviceLockModalLabels Default = new("ACCESS", "Admin", "User", "User");

	/// <summary>Header prefix before the target name.</summary>
	public string TitlePrefix { get; }

	/// <summary>Section header for the Admin mask field.</summary>
	public string AdminSection { get; }

	/// <summary>Section header for the secondary (User or Security) mask field.</summary>
	public string SecondarySection { get; }

	/// <summary>Short field name used in validation messages.</summary>
	public string SecondaryName { get; }

	/// <summary>Creates a label preset for <see cref="DeviceLockModal"/>.</summary>
	public DeviceLockModalLabels(string titlePrefix, string adminSection, string secondarySection, string secondaryName) {
		TitlePrefix = titlePrefix;
		AdminSection = adminSection;
		SecondarySection = secondarySection;
		SecondaryName = secondaryName;
	}
}

/// <summary>
/// Builds and holds the uGUI controls for <see cref="DeviceLockModal"/>.
/// </summary>
internal sealed class DeviceLockModalView {
	private readonly OwnedUnityResourceBag _resources = new();
	private readonly GameObject _modalRoot;
	private readonly TextMeshProUGUI _titleLabel;
	private readonly TextMeshProUGUI _adminSectionLabel;
	private readonly TextMeshProUGUI _userSectionLabel;
	private readonly TMP_InputField _adminInput;
	private readonly TMP_InputField _userInput;
	private readonly TextMeshProUGUI _statusLabel;
	private readonly Button _saveButton;
	private readonly Button _clearButton;

	/// <summary>Current text inside the Admin mask input field.</summary>
	public string AdminMaskText {
		get => _adminInput.text;
		set => _adminInput.text = value;
	}

	/// <summary>Current text inside the User mask input field.</summary>
	public string UserMaskText {
		get => _userInput.text;
		set => _userInput.text = value;
	}

	/// <summary>Builds the device lock modal widget hierarchy.</summary>
	public DeviceLockModalView(Action onCancel, Action onClear, Action onSave) {
		(_modalRoot, RectTransform content) = ModalBuilder.Create("AuthorisedPersonnelDeviceLockModal", 520f, 360f, autoFitHeight: true);
		_resources.Track(_modalRoot);

		_titleLabel = ModalBuilder.CreateHeader(content, "ACCESS");

		_adminSectionLabel = ModalBuilder.CreateSectionHeader(content, DeviceLockModalLabels.Default.AdminSection);
		_adminInput = InputFieldBuilder.Create(content, "01-00**", characterLimit: 8, height: 38f);

		_userSectionLabel = ModalBuilder.CreateSectionHeader(content, DeviceLockModalLabels.Default.SecondarySection);
		_userInput = InputFieldBuilder.Create(content, "04-1***", characterLimit: 8, height: 38f);

		_statusLabel = ModalBuilder.CreateStatusBanner(content, height: 22f);

		GameObject footer = ModalBuilder.CreateRow(content, "FooterRow", height: 38f, spacing: 8f);
		ButtonBuilder.Create(footer.transform, "Cancel", onCancel, height: 36f);
		_clearButton = ButtonBuilder.Create(footer.transform, "Unlock", onClear, height: 36f);
		_saveButton = ButtonBuilder.Create(footer.transform, "Apply", onSave, height: 36f, style: ButtonStyle.Primary);

		_modalRoot.SetActive(false);
	}

	/// <summary>Updates the header title, section labels, mask inputs, and interactable states for the opened target.</summary>
	public void Populate(string deviceName, string adminMask, string userMask, bool canAdmin, bool hasLock, DeviceLockModalLabels labels) {
		_titleLabel.text = $"{labels.TitlePrefix}: {deviceName.ToUpperInvariant()}";
		_adminSectionLabel.text = labels.AdminSection;
		_userSectionLabel.text = labels.SecondarySection;
		_adminInput.text = adminMask;
		_userInput.text = userMask;

		_adminInput.interactable = canAdmin;
		_userInput.interactable = canAdmin;
		_saveButton.interactable = canAdmin;
		_clearButton.interactable = canAdmin && hasLock;
	}

	/// <summary>Updates the status line text and colour.</summary>
	public void SetStatus(string text, Color color) {
		_statusLabel.text = text;
		_statusLabel.color = color;
	}

	/// <summary>Shows or hides the modal root and optionally focuses the Admin mask field.</summary>
	public void SetVisible(bool visible, bool focusAdmin = false) {
		if (_modalRoot != null) {
			_modalRoot.SetActive(visible);
		}
		if (visible && focusAdmin) {
			_adminInput.ActivateInputField();
		}
	}

	/// <summary>Destroys the modal root <see cref="GameObject"/> if still alive.</summary>
	public void Destroy() => _resources.DestroyAll();
}
