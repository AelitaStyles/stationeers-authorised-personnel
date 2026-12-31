// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;

namespace AuthorisedPersonnel.UI;

/// <summary>
/// UIKit modal for viewing and editing a device's dual-code MkII lock
/// (Admin mask + User mask, e.g. <c>01-00**</c> and <c>04-1***</c>).
/// Shared by both standalone <c>AccessControllerMkII</c> and <c>DelightfulDiegetics</c> compat.
/// </summary>
public sealed class DeviceLockModal : ModalWindowBase {
	private static readonly SingletonModalHost<DeviceLockModal> Host =
		new("AuthorisedPersonnel_DeviceLockModalHost");

	private DeviceLockModalView _view;
	private Thing _target;
	private Human _actor;
	private DeviceLockModalLabels _labels = DeviceLockModalLabels.Default;

	/// <inheritdoc />
	protected override string InputStateKey => "AuthorisedPersonnel_DeviceLockModal";

	/// <summary>Opens the dual-code lock editor for <paramref name="target"/> using default device labels.</summary>
	public static void Show(Thing target, Human actor) => Show(target, actor, DeviceLockModalLabels.Default);

	/// <summary>Opens the dual-code lock editor for <paramref name="target"/> with custom <paramref name="labels"/>.</summary>
	public static void Show(Thing target, Human actor, DeviceLockModalLabels labels) {
		if (GameManager.IsBatchMode || !DeviceLockRegistry.SupportsMkIIRule(target)) {
			return;
		}

		DeviceLockModal instance = Host.GetOrCreate();
		if (instance == null) {
			return;
		}
		instance._view ??= new DeviceLockModalView(
			instance.CloseModal,
			instance.ClearAndClose,
			instance.SaveAndClose
		);
		instance.OpenFor(target, actor, labels);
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
		_view?.Destroy();
		_view = null;
		Host.NotifyDestroyed(this);
	}

	/// <summary>Populates the modal with <paramref name="target"/>'s current masks and enforces Admin edit permissions.</summary>
	private void OpenFor(Thing target, Human actor, DeviceLockModalLabels labels) {
		_target = target;
		_actor = actor;
		_labels = labels;

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(target);
		bool canAdmin = DeviceLockRegistry.CanAdminister(target, actor);

		_view.Populate(
			target.DisplayName ?? string.Empty,
			rule.AdminMask.IsSet ? rule.AdminMask.ToString() : string.Empty,
			rule.UserMask.IsSet ? rule.UserMask.ToString() : string.Empty,
			canAdmin,
			rule.HasLock,
			labels
		);

		if (!canAdmin) {
			_view.SetStatus("Admin required.", UiTheme.TextDanger);
		} else {
			_view.SetStatus(string.Empty, UiTheme.TextMuted);
		}

		_view.SetVisible(true, focusAdmin: canAdmin);
		AcquireModalInput();
	}

	/// <summary>Clears both masks on the target device if the actor has Admin permission.</summary>
	private void ClearAndClose() {
		if (!_target.IsAlive()) {
			CloseModal();
			return;
		}
		if (!DeviceLockRegistry.CanAdminister(_target, _actor)) {
			_view.SetStatus("Admin required.", UiTheme.TextDanger);
			return;
		}
		AuthorisedPersonnelNetwork.RequestSetDeviceRule(_target, _actor, DeviceAccessRule.Unlocked);
		CloseModal();
	}

	/// <summary>Validates Admin and User mask inputs and submits the updated rule to the simulation host.</summary>
	private void SaveAndClose() {
		if (!_target.IsAlive()) {
			CloseModal();
			return;
		}

		if (!DeviceLockRegistry.CanAdminister(_target, _actor)) {
			_view.SetStatus("Admin required.", UiTheme.TextDanger);
			return;
		}

		if (!AccessMask.TryParse(_view.AdminMaskText, out AccessMask adminMask)) {
			_view.SetStatus("Invalid Admin mask.", UiTheme.TextDanger);
			return;
		}

		if (!AccessMask.TryParse(_view.UserMaskText, out AccessMask userMask)) {
			_view.SetStatus($"Invalid {_labels.SecondaryName} mask.", UiTheme.TextDanger);
			return;
		}

		DeviceAccessRule rule = new(adminMask, userMask);
		AuthorisedPersonnelNetwork.RequestSetDeviceRule(_target, _actor, rule);
		CloseModal();
	}

	/// <inheritdoc />
	public override void CloseModal() {
		_target = null;
		_actor = null;
		_view?.SetVisible(false);
		ReleaseModalInput();
	}
}
