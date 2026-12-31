// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using AuthorisedPersonnel.Structures;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.UI;

/// <summary>Single linkable device entry shown on the Checkpoint Console's Config list.</summary>
internal readonly struct CheckpointDeviceRow {
	/// <summary>Device reference ID.</summary>
	public readonly long ReferenceId;

	/// <summary>Device display or custom name.</summary>
	public readonly string Label;

	/// <summary>Device thumbnail sprite, if available.</summary>
	public readonly Sprite Icon;

	/// <summary>Role tag shown on the right of the row (<c>SCANNER</c>, <c>+ SCANNER</c>, <c>ENTRY</c>, <c>EXIT</c>, <c>+ ENTRY</c>, <c>+ EXIT</c>).</summary>
	public readonly string RoleTag;

	/// <summary>Whether this device is currently linked to the checkpoint.</summary>
	public readonly bool IsLinked;

	/// <summary>Whether this row represents a <c>Door</c> (otherwise a <see cref="SecurityScanner"/>).</summary>
	public readonly bool IsDoor;

	/// <summary>Whether clicking this row currently performs a link or unlink action.</summary>
	public readonly bool IsActionable;

	/// <summary>Constructs an immutable device row entry.</summary>
	public CheckpointDeviceRow(long referenceId, string label, Sprite icon, string roleTag, bool isLinked, bool isDoor, bool isActionable) {
		ReferenceId = referenceId;
		Label = label ?? "Device";
		Icon = icon;
		RoleTag = roleTag ?? string.Empty;
		IsLinked = isLinked;
		IsDoor = isDoor;
		IsActionable = isActionable;
	}
}

/// <summary>Snapshot rendered by <see cref="SecurityCheckpointBoardView"/>.</summary>
internal readonly struct SecurityCheckpointDisplaySnapshot {
	/// <summary>Whether a Security Scanner is linked and alive.</summary>
	public readonly bool IsConfigured;

	/// <summary>Whether the linked scanner is powered and switched on.</summary>
	public readonly bool IsScannerOnline;

	/// <summary>Current operating state of the linked scanner.</summary>
	public readonly SecurityScannerState State;

	/// <summary>Scan progress (<c>0..1</c>) while sweeping.</summary>
	public readonly float ScanProgress01;

	/// <summary>Number of contraband items detected on the last scan.</summary>
	public readonly int ContrabandCount;

	/// <summary>Number of devices currently linked to this checkpoint (0..3).</summary>
	public readonly int LinkedCount;

	/// <summary>Sorted linkable scanners and doors on the data network.</summary>
	public readonly IReadOnlyList<CheckpointDeviceRow> Devices;

	/// <summary>Constructs an immutable snapshot for <see cref="SecurityCheckpointBoardView"/>.</summary>
	public SecurityCheckpointDisplaySnapshot(
		bool isConfigured,
		bool isScannerOnline,
		SecurityScannerState state,
		float scanProgress01,
		int contrabandCount,
		int linkedCount,
		IReadOnlyList<CheckpointDeviceRow> devices
	) {
		IsConfigured = isConfigured;
		IsScannerOnline = isScannerOnline;
		State = state;
		ScanProgress01 = scanProgress01;
		ContrabandCount = contrabandCount;
		LinkedCount = linkedCount;
		Devices = devices ?? Array.Empty<CheckpointDeviceRow>();
	}
}

/// <summary>
/// Scrollable paired-device list rendered in Config mode on the Checkpoint Console,
/// matching Stationeers and Delightful Diegetics circuitboard device pairing screens.
/// </summary>
internal sealed class SecurityCheckpointConfigListView {
	private readonly List<GameObject> _rowObjects = new();
	private readonly StringBuilder _sigBuilder = new();

	private TextMeshProUGUI _linkedCountBadge;
	private RectTransform _listContent;
	private ScreenEmptyState _emptyState;
	private Action<long, bool> _onToggleDevice;
	private string _lastListSignature = string.Empty;

	/// <summary>Builds the paired-device Config page inside <paramref name="viewport"/>.</summary>
	public void Build(RectTransform viewport, Action<long, bool> onToggleDevice) {
		_onToggleDevice = onToggleDevice;
		GameObject setupPage = ScreenBuilder.CreatePage(viewport, "CheckpointConfigPage", spacing: 8f);
		(_, _linkedCountBadge) = ScreenLayoutBuilder.CreateBadgedHeader(
			setupPage.transform, "CONFIG", "0 linked", height: 28f, titleSize: 16f, badgeSize: 13f, rowName: "ConfigHeader");

		(_, _listContent, _, _) = ScreenListBuilder.Create(
			setupPage.transform, height: -1f, showFrame: true, autoHideStepButtons: true);

		_emptyState = ScreenListBuilder.CreateEmptyStateHandle(_listContent, "No devices");
		_lastListSignature = string.Empty;
	}

	/// <summary>Forces the Config device list rows to rebuild on the next render.</summary>
	public void Invalidate() => _lastListSignature = string.Empty;

	/// <summary>Updates the linked badge and rebuilds rows when the network or link state changes.</summary>
	public void Render(int linkedCount, IReadOnlyList<CheckpointDeviceRow> devices) {
		if (_listContent == null) {
			return;
		}
		if (_linkedCountBadge != null) {
			_linkedCountBadge.text = linkedCount == 1 ? "1 linked" : $"{linkedCount} linked";
		}

		string sig = BuildListSignature(devices);
		if (sig == _lastListSignature) {
			return;
		}
		_lastListSignature = sig;
		RebuildDeviceRows(devices);
	}

	/// <summary>Destroys old Config list buttons and instantiates fresh rows for <paramref name="devices"/>.</summary>
	private void RebuildDeviceRows(IReadOnlyList<CheckpointDeviceRow> devices) {
		for (int i = 0; i < _rowObjects.Count; i++) {
			if (_rowObjects[i] != null) {
				Object.Destroy(_rowObjects[i]);
			}
		}
		_rowObjects.Clear();

		if (_emptyState != null) {
			if (devices.Count == 0) {
				_emptyState.Show("No devices");
			} else {
				_emptyState.Hide();
			}
		}
		for (int i = 0; i < devices.Count; i++) {
			AddDeviceRow(devices[i]);
		}
	}

	/// <summary>Adds a single selectable scanner or door row with its role tag to the Config list.</summary>
	private void AddDeviceRow(CheckpointDeviceRow row) {
		long id = row.ReferenceId;
		bool isDoor = row.IsDoor;
		Button btn = ScreenListBuilder.CreateItem(
			_listContent,
			UiTextFormatter.EscapeRichText(row.Label),
			row.Icon,
			() => _onToggleDevice?.Invoke(id, isDoor),
			selected: row.IsLinked,
			height: 32f
		);
		btn.interactable = row.IsActionable;
		if (!string.IsNullOrEmpty(row.RoleTag)) {
			Color tagColor = row.IsLinked ? ScreenTheme.TextDark : ScreenTheme.TextMuted;
			ScreenListBuilder.AttachRightTag(btn, row.RoleTag, selected: row.IsLinked, tagWidth: 86f, color: tagColor);
		}
		_rowObjects.Add(btn.gameObject);
	}

	/// <summary>Computes a stable signature string so unchanged Config device lists skip row recreation.</summary>
	private string BuildListSignature(IReadOnlyList<CheckpointDeviceRow> devices) {
		_sigBuilder.Clear();
		for (int i = 0; i < devices.Count; i++) {
			CheckpointDeviceRow r = devices[i];
			_sigBuilder.Append(r.ReferenceId).Append(':')
				.Append(r.Label).Append(':')
				.Append(r.RoleTag).Append(':')
				.Append(r.IsLinked ? '1' : '0')
				.Append(r.IsActionable ? '1' : '0')
				.Append(';');
		}
		return _sigBuilder.ToString();
	}
}

/// <summary>
/// Diegetic Console screen view for <see cref="SecurityCheckpointCircuitboardHost"/>,
/// featuring a walk-up main scan screen and a paired-device Config list for linking
/// the Security Scanner and Entry/Exit doors.
/// </summary>
internal sealed class SecurityCheckpointBoardView {
	private readonly SecurityCheckpointConfigListView _configList = new();

	private GameObject _mainPage;
	private GameObject _wideBodyRow;
	private GameObject _actionsRow;
	private TextMeshProUGUI _statusValue;
	private ScreenGauge _progressGauge;
	private Button _scanButton;
	private ScreenAspectLayout _layout = ScreenAspectLayout.Square;

	/// <summary>Builds the walk-up main scan page inside <paramref name="viewport"/>.</summary>
	public void BuildMain(RectTransform viewport, Action onScan) {
		_mainPage = ScreenBuilder.CreatePage(viewport, "CheckpointMainPage", spacing: 10f);
		ScreenBuilder.CreateHeader(_mainPage.transform, "SECURITY SCANNER");

		_wideBodyRow = ScreenBuilder.CreateRow(_mainPage.transform, "CheckpointBodyRow", height: -1f, spacing: 10f);
		RectTransform statusPanel = ScreenBuilder.CreateFramedPanel(_wideBodyRow.transform, "StatusPanel", height: -1f, padding: 12, spacing: 8f);
		(_, _statusValue) = ScreenDisplayBuilder.CreateMetricRow(statusPanel, "STATUS", "NOT LINKED", height: 28f);
		_progressGauge = ScreenDisplayBuilder.CreateGauge(statusPanel, 0f, ScreenVariant.Warning, vertical: false, thickness: 14f);
		_progressGauge.gameObject.SetActive(false);

		_actionsRow = ScreenBuilder.CreateRow(_mainPage.transform, "Actions", height: 42f, spacing: 8f);
		_scanButton = ScreenButtonBuilder.Create(_actionsRow.transform, "SCAN", onScan, height: 42f, variant: ScreenVariant.Light);
	}

	/// <summary>Adapts the walk-up main screen cleanly for 2x1 wide consoles.</summary>
	public void ApplyViewportSize(Vector2 virtualSize) {
		ScreenAspectLayout layout = ScreenViewportScaler.ClassifyAspect(virtualSize);
		if (_layout == layout || _scanButton == null) {
			return;
		}
		_layout = layout;
		bool isWide = layout == ScreenAspectLayout.Wide;
		if (isWide) {
			_actionsRow.transform.SetParent(_wideBodyRow.transform, worldPositionStays: false);
			LayoutElement actionLe = _actionsRow.GetComponent<LayoutElement>();
			if (actionLe != null) {
				actionLe.preferredWidth = 220f;
				actionLe.flexibleWidth = 0f;
				actionLe.preferredHeight = -1f;
				actionLe.flexibleHeight = 1f;
			}
			LayoutElement btnLe = _scanButton.GetComponent<LayoutElement>();
			if (btnLe != null) {
				btnLe.preferredHeight = -1f;
				btnLe.flexibleHeight = 1f;
			}
		} else {
			_actionsRow.transform.SetParent(_mainPage.transform, worldPositionStays: false);
			LayoutElement actionLe = _actionsRow.GetComponent<LayoutElement>();
			if (actionLe != null) {
				actionLe.preferredWidth = -1f;
				actionLe.flexibleWidth = 1f;
				actionLe.preferredHeight = 42f;
				actionLe.flexibleHeight = 0f;
			}
			LayoutElement btnLe = _scanButton.GetComponent<LayoutElement>();
			if (btnLe != null) {
				btnLe.preferredHeight = 42f;
				btnLe.flexibleHeight = 0f;
			}
		}
	}

	/// <summary>Builds the paired-device Config page inside <paramref name="viewport"/>.</summary>
	public void BuildConfig(RectTransform viewport, Action<long, bool> onToggleDevice) =>
		_configList.Build(viewport, onToggleDevice);

	/// <summary>Forces the Config device list rows to rebuild on the next render.</summary>
	public void InvalidateConfigList() => _configList.Invalidate();

	/// <summary>Updates visible widgets on both the main and config screens from <paramref name="snap"/>.</summary>
	public void Render(in SecurityCheckpointDisplaySnapshot snap) {
		RenderMain(in snap);
		_configList.Render(snap.LinkedCount, snap.Devices);
	}

	/// <summary>Updates the main status readout, sweep gauge, and Scan button interactability.</summary>
	private void RenderMain(in SecurityCheckpointDisplaySnapshot snap) {
		if (_statusValue == null) {
			return;
		}
		(string text, Color color) = ResolveStatus(snap);
		_statusValue.text = text;
		_statusValue.color = color;

		bool scanning = snap.IsConfigured && snap.IsScannerOnline && snap.State == SecurityScannerState.Scanning;
		_progressGauge.gameObject.SetActive(scanning);
		if (scanning) {
			_progressGauge.SetValue(snap.ScanProgress01);
		}

		_scanButton.interactable = snap.IsConfigured && snap.IsScannerOnline && snap.State == SecurityScannerState.Idle;
	}

	/// <summary>Maps a checkpoint snapshot to its status text and theme colour.</summary>
	private static (string text, Color color) ResolveStatus(in SecurityCheckpointDisplaySnapshot snap) {
		if (!snap.IsConfigured) {
			return ("NOT LINKED", ScreenTheme.TextMuted);
		}
		if (!snap.IsScannerOnline) {
			return ("OFFLINE", ScreenTheme.TextMuted);
		}
		return snap.State switch {
			SecurityScannerState.Scanning => ("SCANNING", UiTheme.TextWarning),
			SecurityScannerState.Clear => ("CLEAR", UiTheme.TextSuccess),
			SecurityScannerState.Contraband => ($"CONTRABAND ({snap.ContrabandCount})", ScreenTheme.VariantDanger),
			_ => ("READY", ScreenTheme.TextPrimary)
		};
	}
}
