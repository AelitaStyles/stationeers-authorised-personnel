// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Restraints;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;

namespace AuthorisedPersonnel.UI;

/// <summary>
/// Compact UIKit modal showing non-auto-dropped items discovered while frisking a handcuffed player
/// (licences, credentials, licensed contraband, and notable tools) with per-item Take and Drop actions.
/// </summary>
internal sealed class FriskResultsModal : ModalWindowBase {
	private static readonly SingletonModalHost<FriskResultsModal> Host =
		new("AuthorisedPersonnel_FriskResultsModalHost");

	private FriskResultsModalView _view;
	private long _targetHumanId;

	/// <summary>True while the Frisk Results modal is currently visible.</summary>
	public static bool IsOpen => Host.Current != null && Host.Current.IsModalInputAcquired;

	/// <inheritdoc />
	protected override string InputStateKey => "AuthorisedPersonnel_FriskResultsModal";

	/// <summary>Returns <c>true</c> if the modal is currently open for <paramref name="targetHumanId"/>.</summary>
	public static bool IsOpenFor(long targetHumanId) =>
		IsOpen && Host.Current._targetHumanId == targetHumanId;

	/// <summary>Opens or refreshes the modal with <paramref name="outcome"/>.</summary>
	public static void Show(FriskOutcome outcome) {
		if (GameManager.IsBatchMode || outcome == null || outcome.TargetHumanId <= 0L) {
			return;
		}
		FriskResultsModal instance = Host.GetOrCreate();
		if (instance == null) {
			return;
		}
		instance._view ??= new FriskResultsModalView(instance.CloseModal);
		instance.OpenWith(outcome);
	}

	/// <summary>Closes the modal if currently open.</summary>
	public static void CloseIfOpen() => Host.Current?.CloseModal();

	/// <summary>Destroys the singleton modal on world teardown or shutdown.</summary>
	public static void Reset() => Host.Reset();

	/// <inheritdoc />
	protected override void OnEscapePressed() => CloseModal();

	/// <inheritdoc />
	protected override void Update() {
		if (IsModalInputAcquired && !IsTargetStillFriskable()) {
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
		_targetHumanId = 0L;
		_view?.SetVisible(false);
		ReleaseModalInput();
	}

	/// <summary>Populates the modal rows from <paramref name="outcome"/>, shows the window, and acquires modal input.</summary>
	private void OpenWith(FriskOutcome outcome) {
		_targetHumanId = outcome.TargetHumanId;
		_view.Populate(outcome, HandleItemAction);
		_view.SetVisible(true);
		AcquireModalInput();
	}

	/// <summary>Forwards a per-item Take or Drop button click to the frisk network layer.</summary>
	private void HandleItemAction(long itemId, bool takeToHand) {
		if (_targetHumanId <= 0L || itemId <= 0L) {
			return;
		}
		HandcuffFriskNetwork.RequestModalItemAction(
			_targetHumanId,
			itemId,
			takeToHand,
			HandcuffFriskClient.GetActiveFriskContainer()
		);
	}

	/// <summary>Returns <c>true</c> while the frisked player remains alive, cuffed, and within frisk reach.</summary>
	private bool IsTargetStillFriskable() =>
		_targetHumanId > 0L
		&& ThingLifetime.TryFindAlive(_targetHumanId, out Human target)
		&& HandcuffFriskEngine.CanFrisk(Human.LocalHuman, target);
}
