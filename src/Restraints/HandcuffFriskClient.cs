// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.UI;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Restraints;

/// <summary>
/// Client-side Right-Click frisk hold controller, brief frisk result toast,
/// and cuffed-target "Being frisked..." notice state.
/// </summary>
internal static class HandcuffFriskClient {
	private const float ToastDurationSeconds = 3.5f;
	private const float BeingFriskedSafetyTimeoutSeconds = 3.0f;

	private static long _holdingTargetId;
	private static float _holdElapsed;
	private static bool _requireRelease;
	private static bool _notifiedTarget;

	private static float _beingFriskedUntil;
	private static string _toastText = string.Empty;
	private static float _toastUntil;

	/// <summary>True when the local cuffed player is currently being frisked by another officer.</summary>
	public static bool IsLocalPlayerBeingFrisked =>
		Time.unscaledTime < _beingFriskedUntil && HandcuffManager.IsCuffed(Human.LocalHuman);

	/// <summary>Updates the local player's Right-Click frisk hold and returns any active hold prompt text.</summary>
	public static string TickAndGetHoldPrompt() {
		if (GameManager.IsBatchMode) {
			return null;
		}

		bool rmbHeld = Input.GetMouseButton(1);
		if (!rmbHeld) {
			_requireRelease = false;
			CancelActiveHold();
			return null;
		}
		if (_requireRelease) {
			return null;
		}

		if (!TryResolveFriskCandidate(out Human target, out DynamicThing heldContainer)) {
			CancelActiveHold();
			return null;
		}

		if (_holdingTargetId != target.ReferenceId) {
			CancelActiveHold();
			_holdingTargetId = target.ReferenceId;
			_holdElapsed = 0f;
			_notifiedTarget = true;
			HandcuffFriskNetwork.RequestFriskProgress(target, active: true);
		}

		_holdElapsed += Time.unscaledDeltaTime;
		int pct = Mathf.Clamp(Mathf.RoundToInt((_holdElapsed / HandcuffManager.FriskDurationSeconds) * 100f), 0, 100);
		if (_holdElapsed >= HandcuffManager.FriskDurationSeconds) {
			_requireRelease = true;
			_holdingTargetId = 0L;
			_holdElapsed = 0f;
			_notifiedTarget = false;
			HandcuffFriskNetwork.RequestFrisk(target, heldContainer);
			return null;
		}

		return $"Frisking {pct}%";
	}

	/// <summary>Returns the currently active short frisk summary toast, or <c>null</c> if expired.</summary>
	public static string GetActiveToast() =>
		!string.IsNullOrEmpty(_toastText) && Time.unscaledTime < _toastUntil ? _toastText : null;

	/// <summary>Applies a "being frisked" notification received from the server for <paramref name="targetHumanId"/>.</summary>
	public static void ApplyBeingFriskedStatus(long targetHumanId, bool active) {
		Human local = Human.LocalHuman;
		if (!local.IsAlive() || local.ReferenceId != targetHumanId) {
			return;
		}
		_beingFriskedUntil = active ? Time.unscaledTime + BeingFriskedSafetyTimeoutSeconds : 0f;
	}

	/// <summary>Handles a frisk outcome returned by the server (or local host).</summary>
	public static void ReceiveFriskOutcome(FriskOutcome outcome) {
		if (GameManager.IsBatchMode || outcome == null) {
			return;
		}

		int confiscated = outcome.DroppedToFloorCount + outcome.PlacedInContainerCount;
		int modalCount = outcome.ModalItems != null ? outcome.ModalItems.Length : 0;

		if (confiscated > 0) {
			ShowToast(BuildConfiscatedSummary(outcome));
		} else if ((outcome.SkipModal || modalCount == 0) && !FriskResultsModal.IsOpenFor(outcome.TargetHumanId)) {
			ShowToast("Nothing found");
		}

		if (!outcome.SkipModal && modalCount > 0) {
			FriskResultsModal.Show(outcome);
		} else if (FriskResultsModal.IsOpenFor(outcome.TargetHumanId)) {
			FriskResultsModal.CloseIfOpen();
		}
	}

	/// <summary>Resolves the officer's active-hand container if it is eligible for auto-stowing confiscated items.</summary>
	public static DynamicThing GetActiveFriskContainer() {
		DynamicThing held = InventoryManager.ActiveHandSlot?.Get();
		return IsEligibleContainer(held) ? held : null;
	}

	/// <summary>Closes the Frisk Results modal if it is currently showing <paramref name="targetHumanId"/>.</summary>
	public static void NotifyTargetUncuffed(long targetHumanId) {
		if (!GameManager.IsBatchMode && FriskResultsModal.IsOpenFor(targetHumanId)) {
			FriskResultsModal.CloseIfOpen();
		}
	}

	/// <summary>Clears all client-side frisk hold, toast, and modal state on world reset.</summary>
	public static void Reset() {
		_holdingTargetId = 0L;
		_holdElapsed = 0f;
		_requireRelease = false;
		_notifiedTarget = false;
		_beingFriskedUntil = 0f;
		_toastText = string.Empty;
		_toastUntil = 0f;
		HandcuffFriskNetwork.Reset();
		FriskResultsModal.Reset();
	}

	/// <summary>Checks cursor target, distance, and active-hand container eligibility for starting a Right-Click frisk.</summary>
	private static bool TryResolveFriskCandidate(out Human target, out DynamicThing heldContainer) {
		target = null;
		heldContainer = null;

		if (Cursor.visible || KeyManager.InputState == KeyInputState.Typing || FriskResultsModal.IsOpen) {
			return false;
		}
		if (CursorManager.CursorThing is not Human candidate) {
			return false;
		}
		if (!HandcuffFriskEngine.CanFrisk(Human.LocalHuman, candidate)) {
			return false;
		}

		DynamicThing activeItem = InventoryManager.ActiveHandSlot?.Get();
		if (activeItem.IsAlive()) {
			if (!IsEligibleContainer(activeItem)) {
				return false;
			}
			heldContainer = activeItem;
		}

		target = candidate;
		return true;
	}

	/// <summary>Returns <c>true</c> when <paramref name="item"/> can accept auto-confiscated contraband.</summary>
	private static bool IsEligibleContainer(DynamicThing item) =>
		HandcuffFriskEngine.IsStorageContainer(item);

	/// <summary>Clears in-progress frisk hold timers and clears the target's "being frisked" banner.</summary>
	private static void CancelActiveHold() {
		if (_notifiedTarget && _holdingTargetId > 0L && ThingLifetime.TryFindAlive(_holdingTargetId, out Human target)) {
			HandcuffFriskNetwork.RequestFriskProgress(target, active: false);
		}
		_holdingTargetId = 0L;
		_holdElapsed = 0f;
		_notifiedTarget = false;
	}

	/// <summary>Displays a transient bottom-screen frisk outcome message.</summary>
	private static void ShowToast(string message) {
		_toastText = message ?? string.Empty;
		_toastUntil = Time.unscaledTime + ToastDurationSeconds;
	}

	/// <summary>Formats the confiscation toast describing how many items were stowed or dropped.</summary>
	private static string BuildConfiscatedSummary(FriskOutcome outcome) {
		int total = outcome.DroppedToFloorCount + outcome.PlacedInContainerCount;
		if (outcome.PlacedInContainerCount > 0 && outcome.DroppedToFloorCount == 0) {
			return $"Stowed {total} contraband";
		}
		if (outcome.PlacedInContainerCount > 0) {
			return $"Stowed {outcome.PlacedInContainerCount}, dropped {outcome.DroppedToFloorCount}";
		}
		return $"Dropped {total} contraband";
	}
}

/// <summary>
/// Owns the shared restraint HUD prompt canvas, coordinating frisk hold progress,
/// slip-out escape progress, prisoner frisk alerts, and brief completion toasts.
/// </summary>
internal sealed class HandcuffHudPromptController {
	private readonly Stationeers.UiKit.ScreenHudPrompt _prompt = new("AuthorisedPersonnel_SlipPromptCanvas");
	private float _slipHoldElapsed;

	/// <summary>Advances local frisk and slip-out prompts for the current frame.</summary>
	public void Tick() {
		string friskHoldPrompt = HandcuffFriskClient.TickAndGetHoldPrompt();
		string slipPrompt = TickLocalSlipEscape();

		if (!string.IsNullOrEmpty(friskHoldPrompt)) {
			_prompt.Show(friskHoldPrompt);
		} else if (!string.IsNullOrEmpty(slipPrompt) && _slipHoldElapsed > 0f) {
			_prompt.Show(slipPrompt);
		} else if (HandcuffFriskClient.IsLocalPlayerBeingFrisked) {
			_prompt.Show("Being frisked");
		} else if (!string.IsNullOrEmpty(slipPrompt)) {
			_prompt.Show(slipPrompt);
		} else {
			string toast = HandcuffFriskClient.GetActiveToast();
			if (!string.IsNullOrEmpty(toast)) {
				_prompt.Show(toast);
			} else {
				_prompt.Hide();
			}
		}
	}

	/// <summary>Destroys the underlying HUD prompt canvas.</summary>
	public void Destroy() => _prompt.Destroy();

	/// <summary>Advances the Space-hold slip-out timer for the local cuffed player once their escape window is open.</summary>
	private string TickLocalSlipEscape() {
		Human local = Human.LocalHuman;
		if (!HandcuffManager.CanSlipFree(local)) {
			_slipHoldElapsed = 0f;
			return null;
		}

		if (KeyManager.InputState != KeyInputState.Typing && Input.GetKey(KeyCode.Space)) {
			_slipHoldElapsed += Time.unscaledDeltaTime;
			int pct = Mathf.Clamp(Mathf.RoundToInt((_slipHoldElapsed / HandcuffManager.SlipHoldDurationSeconds) * 100f), 0, 100);
			if (_slipHoldElapsed >= HandcuffManager.SlipHoldDurationSeconds) {
				_slipHoldElapsed = 0f;
				HandcuffManager.RequestSlipFree(local);
				return null;
			}
			return $"Slipping cuffs {pct}%";
		}

		_slipHoldElapsed = 0f;
		return "Hold Space to slip cuffs";
	}
}
