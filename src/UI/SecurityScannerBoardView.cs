// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Text;
using AuthorisedPersonnel.Structures;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.UI;

/// <summary>Snapshot rendered by <see cref="SecurityScannerBoardView"/>.</summary>
internal readonly struct SecurityScannerDisplaySnapshot {
	/// <summary><c>true</c> when at least one scanner is connected on the data network.</summary>
	public readonly bool HasScanner;

	/// <summary><c>true</c> when the selected scanner is powered and switched on.</summary>
	public readonly bool IsOnline;

	/// <summary>Display name of the selected scanner.</summary>
	public readonly string ScannerTitle;

	/// <summary>Zero-based index of the selected scanner.</summary>
	public readonly int ScannerIndex;

	/// <summary>Total number of scanners discovered on the data network.</summary>
	public readonly int ScannerCount;

	/// <summary>Current operating state of the selected scanner.</summary>
	public readonly SecurityScannerState State;

	/// <summary>Current scan sweep progress (<c>0..1</c>).</summary>
	public readonly float ScanProgress01;

	/// <summary>Display name of the most recently scanned subject.</summary>
	public readonly string SubjectName;

	/// <summary>Contraband item display names detected on the most recent scan.</summary>
	public readonly string[] DetectedItems;

	/// <summary>Constructs an immutable display snapshot for <see cref="SecurityScannerBoardView"/>.</summary>
	public SecurityScannerDisplaySnapshot(
		bool hasScanner,
		bool isOnline,
		string scannerTitle,
		int scannerIndex,
		int scannerCount,
		SecurityScannerState state,
		float scanProgress01,
		string subjectName,
		string[] detectedItems
	) {
		HasScanner = hasScanner;
		IsOnline = isOnline;
		ScannerTitle = scannerTitle ?? string.Empty;
		ScannerIndex = scannerIndex;
		ScannerCount = scannerCount;
		State = state;
		ScanProgress01 = scanProgress01;
		SubjectName = subjectName ?? string.Empty;
		DetectedItems = detectedItems ?? Array.Empty<string>();
	}
}

/// <summary>Console live-screen view for <see cref="SecurityScannerCircuitboardHost"/>.</summary>
internal sealed class SecurityScannerBoardView {
	private GameObject _mainPage;
	private ScreenDeviceNavRow _navRow;
	private RectTransform _statusPanel;
	private RectTransform _wideLogPanel;
	private TextMeshProUGUI _statusValue;
	private ScreenGauge _progressGauge;
	private TextMeshProUGUI _subjectValue;
	private TextMeshProUGUI _itemsText;
	private Button _scanButton;
	private Button _resetButton;
	private ScreenAspectLayout _layout = ScreenAspectLayout.Square;

	/// <summary>Builds the console live page widgets inside <paramref name="viewport"/>.</summary>
	public void Build(RectTransform viewport, Action onPrev, Action onNext, Action onScan, Action onReset) {
		_mainPage = ScreenBuilder.CreatePage(viewport, "ScannerMainPage", spacing: 8f);
		ScreenBuilder.CreateHeader(_mainPage.transform, "SCANNER MONITOR");

		_navRow = new ScreenDeviceNavRow(_mainPage.transform, onPrev, onNext, "ScannerNav", height: 30f, buttonWidth: 34f, fontSize: 14f);

		GameObject bodyRow = ScreenBuilder.CreateRow(_mainPage.transform, "ScannerBodyRow", height: -1f, spacing: 8f);
		_statusPanel = ScreenBuilder.CreateFramedPanel(bodyRow.transform, "ScannerPanel", height: -1f, padding: 10, spacing: 6f);
		(_, _statusValue) = ScreenDisplayBuilder.CreateMetricRow(_statusPanel, "STATUS", "NO SCANNER", height: 26f);
		_progressGauge = ScreenDisplayBuilder.CreateGauge(_statusPanel, 0f, ScreenVariant.Warning, vertical: false, thickness: 12f);
		_progressGauge.gameObject.SetActive(false);

		(_, _subjectValue) = ScreenDisplayBuilder.CreateMetricRow(_statusPanel, "SUBJECT", "-", height: 26f);
		_itemsText = ScreenDisplayBuilder.CreateWrappedText(_statusPanel, string.Empty, ScreenTheme.TextPrimary, fontSize: 13.5f);

		_wideLogPanel = ScreenBuilder.CreateFramedPanel(bodyRow.transform, "ScannerLogPanel", height: -1f, padding: 10, spacing: 6f);
		_wideLogPanel.gameObject.SetActive(false);

		GameObject actions = ScreenBuilder.CreateRow(_mainPage.transform, "Actions", height: 36f, spacing: 6f);
		_scanButton = ScreenButtonBuilder.Create(actions.transform, "SCAN", onScan, height: 36f, variant: ScreenVariant.Light);
		_resetButton = ScreenButtonBuilder.Create(actions.transform, "RESET", onReset, height: 36f, variant: ScreenVariant.Neutral);
	}

	/// <summary>Adapts the detection list placement and item cap for square, 2x1 wide, and 1x2 tall consoles.</summary>
	public void ApplyViewportSize(Vector2 virtualSize) {
		ScreenAspectLayout layout = ScreenViewportScaler.ClassifyAspect(virtualSize);
		if (_layout == layout || _itemsText == null) {
			return;
		}
		_layout = layout;
		bool isWide = layout == ScreenAspectLayout.Wide;
		_wideLogPanel.gameObject.SetActive(isWide);
		_itemsText.transform.SetParent(isWide ? _wideLogPanel : _statusPanel, worldPositionStays: false);
	}

	/// <summary>Shows or hides the live scanner page.</summary>
	public void SetActive(bool active) => _mainPage?.SetActive(active);

	/// <summary>Updates all widgets from <paramref name="snap"/>.</summary>
	public void Render(in SecurityScannerDisplaySnapshot snap) {
		if (_statusValue == null) {
			return;
		}

		RenderNavigation(snap);
		RenderStatus(snap);
		RenderDetections(snap);
		RenderButtons(snap);
	}

	/// <summary>Updates the multi-scanner navigation bar visibility and label.</summary>
	private void RenderNavigation(in SecurityScannerDisplaySnapshot snap) =>
		_navRow.Render(snap.HasScanner, snap.ScannerTitle, snap.ScannerIndex, snap.ScannerCount, hideRowWhenEmpty: true);

	/// <summary>Updates the scanner status text and active sweep progress gauge.</summary>
	private void RenderStatus(in SecurityScannerDisplaySnapshot snap) {
		(string text, Color color) = SecurityScannerBoardFormatter.ResolveStatus(snap);
		_statusValue.text = text;
		_statusValue.color = color;

		bool scanning = snap.HasScanner && snap.IsOnline && snap.State == SecurityScannerState.Scanning;
		_progressGauge.gameObject.SetActive(scanning);
		if (scanning) {
			_progressGauge.SetValue(snap.ScanProgress01);
		}
	}

	/// <summary>Updates the most recent subject name and capped detected contraband list.</summary>
	private void RenderDetections(in SecurityScannerDisplaySnapshot snap) {
		if (!snap.HasScanner) {
			_subjectValue.text = "-";
			_itemsText.text = string.Empty;
			return;
		}

		_subjectValue.text = string.IsNullOrEmpty(snap.SubjectName)
			? "-"
			: UiTextFormatter.EscapeRichText(snap.SubjectName);
		int maxItems = _layout switch {
			ScreenAspectLayout.Tall => 16,
			ScreenAspectLayout.Wide => 12,
			_ => 8
		};
		_itemsText.text = SecurityScannerBoardFormatter.FormatContraband(snap.DetectedItems, maxItems);
	}

	/// <summary>Updates Scan and Reset button interactability from scanner power and operating state.</summary>
	private void RenderButtons(in SecurityScannerDisplaySnapshot snap) {
		_scanButton.interactable = snap.HasScanner && snap.IsOnline && snap.State == SecurityScannerState.Idle;
		_resetButton.interactable = snap.HasScanner && snap.State != SecurityScannerState.Idle;
	}
}

/// <summary>Formatting helpers for <see cref="SecurityScannerBoardView"/>.</summary>
internal static class SecurityScannerBoardFormatter {
	/// <summary>Resolves the status text and theme colour for <paramref name="snap"/>.</summary>
	public static (string text, Color color) ResolveStatus(in SecurityScannerDisplaySnapshot snap) {
		if (!snap.HasScanner) {
			return ("NO SCANNER", ScreenTheme.TextMuted);
		}
		if (!snap.IsOnline) {
			return ("OFFLINE", ScreenTheme.TextMuted);
		}
		return snap.State switch {
			SecurityScannerState.Scanning => ("SCANNING", UiTheme.TextWarning),
			SecurityScannerState.Clear => ("CLEAR", UiTheme.TextSuccess),
			SecurityScannerState.Contraband => ($"CONTRABAND ({snap.DetectedItems.Length})", ScreenTheme.VariantDanger),
			_ => ("IDLE", ScreenTheme.TextPrimary)
		};
	}

	/// <summary>Formats detected contraband names as a capped bullet list for the console screen.</summary>
	public static string FormatContraband(string[] items, int maxDisplayed = 8) {
		if (items == null || items.Length == 0) {
			return string.Empty;
		}

		StringBuilder sb = new();
		int limit = Math.Min(items.Length, Math.Max(1, maxDisplayed));
		for (int i = 0; i < limit; i++) {
			sb.Append("- ").AppendLine(UiTextFormatter.EscapeRichText(items[i]));
		}
		if (items.Length > limit) {
			sb.Append($"+ {items.Length - limit} more");
		}
		return sb.ToString().TrimEnd();
	}
}
