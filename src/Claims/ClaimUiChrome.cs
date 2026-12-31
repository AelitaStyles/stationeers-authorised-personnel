// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Claim-specific ScreenKit form helpers for <see cref="ClaimMotherboardScreenHost"/> tabs.
/// </summary>
internal static class ClaimUiChrome {
	/// <summary>Creates a compact uppercase section label inside a framed workstation panel.</summary>
	public static TextMeshProUGUI CreateSectionLabel(Transform parent, string text, float height = 16f) {
		TextMeshProUGUI lbl = UiPrimitives.CreateLabel(parent, text, 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		lbl.alignment = TextAlignmentOptions.MidlineLeft;
		lbl.enableWordWrapping = false;
		lbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(lbl.gameObject.AddComponent<LayoutElement>(), height, flexibleWidth: 1f);
		return lbl;
	}

	/// <summary>Creates a compact labelled inline text input sized for widescreen Computer forms.</summary>
	public static ScreenInlineInput CreateCompactField(
		Transform parent,
		string labelText,
		string placeholder,
		int maxLength,
		Action onSubmit
	) => ScreenFormHelpers.CreateLabeledInlineInput(
		parent,
		labelText,
		placeholder,
		maxLength,
		onSubmit,
		labelHeight: 15f,
		labelFontSize: 10.5f,
		inputHeight: 26f,
		inputFontSize: 12.5f
	);
}

/// <summary>
/// Drives a terminal status banner <see cref="TextMeshProUGUI"/> using <see cref="TimedStatusMessage"/>
/// so transient confirmations and server RPC error responses auto-hide cleanly.
/// </summary>
internal sealed class ClaimTimedStatus {
	private const float DefaultDurationSeconds = 3.5f;

	private readonly TextMeshProUGUI _label;
	private readonly TimedStatusMessage _timer = new();

	public ClaimTimedStatus(TextMeshProUGUI label) {
		_label = label;
	}

	/// <summary>Displays <paramref name="text"/> in <paramref name="color"/> until <paramref name="durationSeconds"/> elapses.</summary>
	public void Show(string text, Color color, float durationSeconds = DefaultDurationSeconds) {
		if (_label == null || string.IsNullOrEmpty(text)) {
			Clear();
			return;
		}
		_timer.Set(text, Time.unscaledTime, durationSeconds);
		ScreenFormHelpers.ShowStatus(_label, text, color);
	}

	/// <summary>Displays a server-authoritative <see cref="ClaimActionOutcome"/>.</summary>
	public void ShowOutcome(ClaimActionOutcome outcome) {
		if (string.IsNullOrEmpty(outcome.Message)) {
			Clear();
			return;
		}
		Color color = ScreenTheme.VariantDanger;
		if (outcome.Accepted) {
			color = outcome.IsWarning ? UiTheme.TextWarning : UiTheme.TextSuccess;
		}
		Show(outcome.Message, color);
	}

	/// <summary>Clears any visible status banner immediately.</summary>
	public void Clear() {
		_timer.Clear();
		if (_label != null && _label.gameObject.activeSelf) {
			_label.gameObject.SetActive(false);
		}
	}

	/// <summary>Hides the banner once its timer expires.</summary>
	public void Tick() {
		if (_label != null && _label.gameObject.activeSelf && !_timer.IsActive(Time.unscaledTime)) {
			_timer.Clear();
			_label.gameObject.SetActive(false);
		}
	}
}

/// <summary>Domain-aware badge and signal-meter colour helpers for <see cref="ClaimMotherboard"/> views.</summary>
internal static class ClaimUiStatusHelpers {
	/// <summary>Updates a 5-bar signal strength meter from a <c>0..1</c> signal value.</summary>
	public static void RenderSignalBars(Image[] bars, float signal, bool exempt) {
		Color activeColor = exempt || signal >= OdaRelaySatellite.LockedSignalThreshold
			? UiTheme.TextSuccess
			: UiTheme.TextWarning;
		ScreenDisplayBuilder.RenderSignalBars(bars, signal, activeColor, forceFull: exempt);
	}

	/// <summary>Resolves the concise status text and colour for <paramref name="board"/>.</summary>
	public static (string Text, Color Color) ResolveStatusBadge(ClaimMotherboard board) {
		if (board.IsServerClaim && board.Status == AreaClaimStatus.Active) {
			return ("SERVER", UiTheme.TextSuccess);
		}
		if (board.IsContestPreparing) {
			return ($"PREP {ClaimUiFormatting.FormatCountdown(board.ContestTimers.PrepRemaining)}", UiTheme.TextWarning);
		}
		if (board.ContestedWithClaimId > 0 && board.ContestTimers.IsCeasefirePending) {
			return ($"CEASEFIRE {ClaimUiFormatting.FormatCountdown(board.ContestTimers.CeasefireRemaining)}", UiTheme.TextWarning);
		}
		return board.Status switch {
			AreaClaimStatus.Active => ("ACTIVE", UiTheme.TextSuccess),
			AreaClaimStatus.GracePeriod => ($"GRACE {Mathf.CeilToInt(board.GraceRemainingSeconds)}s", UiTheme.TextWarning),
			AreaClaimStatus.Contested => ($"CONTEST #{board.ContestedWithClaimId}", ScreenTheme.VariantDanger),
			AreaClaimStatus.Derelict => ("DERELICT", UiTheme.TextWarning),
			_ => ("INACTIVE", ScreenTheme.TextMuted)
		};
	}
}
