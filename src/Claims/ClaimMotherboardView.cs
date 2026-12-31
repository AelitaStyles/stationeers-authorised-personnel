// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Claims;

/// <summary>Builds the persistent header chrome and tab bar for <see cref="ClaimMotherboardScreenHost"/>.</summary>
internal static class ClaimShellLayout {
	private static readonly string[] TabLabels = { "STATUS", "MEMBERS", "ROOMS", "RELATIONS" };

	public static (GameObject Page, TextMeshProUGUI Title, TextMeshProUGUI Badge, ScreenTabBar TabBar) Build(
		RectTransform viewport,
		Action<int> onTabSelected
	) {
		GameObject page = ScreenBuilder.CreatePage(viewport, "ClaimRoot", spacing: 6f);
		(GameObject headerRow, TextMeshProUGUI titleLbl) = ScreenBuilder.CreateHeader(page.transform, "CLAIM");
		titleLbl.fontSizeMax = 18f;

		TextMeshProUGUI badge = UiPrimitives.CreateLabel(headerRow.transform, "INACTIVE", 11f, ScreenTheme.TextMuted, FontStyles.Bold);
		badge.alignment = TextAlignmentOptions.MidlineRight;
		badge.enableWordWrapping = false;
		badge.raycastTarget = false;
		LayoutElement badgeLe = badge.gameObject.AddComponent<LayoutElement>();
		badgeLe.flexibleWidth = 0f;
		badgeLe.preferredHeight = 26f;

		ScreenTabBar tabBar = ScreenTabBar.Create(headerRow.transform, TabLabels, onTabSelected, height: 26f, tabWidth: 82f, spacing: 3f, initialIndex: 0);
		return (page, titleLbl, badge, tabBar);
	}
}

/// <summary>
/// Manages the WorldSpace workstation UI mounted on a <see cref="ClaimMotherboard"/> inside a <see cref="Computer"/>.
/// </summary>
internal sealed class ClaimMotherboardScreenHost : IDisposable {
	private readonly ClaimMotherboard _board;
	private readonly MotherboardScreenHost _host;
	private readonly TextMeshProUGUI _headerTitle;
	private readonly TextMeshProUGUI _headerBadge;
	private readonly ScreenTabBar _tabBar;
	private readonly ScreenDialogOverlay _dialog;
	private readonly ClaimStatusTabView _statusTab;
	private readonly ClaimMembersTabView _membersTab;
	private readonly ClaimRoomsTabView _roomsTab;
	private readonly ClaimContestTabView _contestTab;

	/// <summary>Mounts the four-tab Claim terminal inside <paramref name="board"/>'s Computer viewport.</summary>
	public ClaimMotherboardScreenHost(ClaimMotherboard board) {
		_board = board;
		_host = new MotherboardScreenHost(board, "ClaimMotherboard_Live", ScreenStyle.Terminal, 480f, ScreenScaleMode.FitReference);

		(GameObject page, TextMeshProUGUI title, TextMeshProUGUI badge, ScreenTabBar tabBar) = ClaimShellLayout.Build(_host.Viewport, OnTabSelected);
		_headerTitle = title;
		_headerBadge = badge;
		_tabBar = tabBar;
		_dialog = ScreenDialogOverlay.Create(_host.Viewport);

		_statusTab = new ClaimStatusTabView(page.transform, board, _dialog);
		_membersTab = new ClaimMembersTabView(page.transform, board, _dialog);
		_roomsTab = new ClaimRoomsTabView(page.transform, board);
		_contestTab = new ClaimContestTabView(page.transform, board, _dialog);

		_tabBar.BindPanels(_statusTab.Root, _membersTab.Root, _roomsTab.Root, _contestTab.Root);
		RenderHeader();
		_statusTab.Open();
	}

	/// <summary>Refreshes the persistent header and active tab when the host Computer screen is visible.</summary>
	public void TickRefresh(IComputer parentComputer) {
		if (!_host.IsVisible(parentComputer)) {
			return;
		}
		RenderHeader();
		switch (_tabBar.SelectedIndex) {
			case 0: _statusTab.Render(); break;
			case 1: _membersTab.Render(); break;
			case 2: _roomsTab.Render(); break;
			case 3: _contestTab.Render(); break;
		}
	}

	/// <summary>Dismisses overlays, releases keyboard focus, and destroys mounted UI roots.</summary>
	public void Dispose() {
		_dialog.Dismiss();
		_statusTab.BlurInputs();
		_roomsTab.BlurInputs();
		_host.Dispose();
	}

	private void RenderHeader() {
		string safeName = UiTextFormatter.EscapeRichText(_board.ClaimName);
		string title = string.IsNullOrEmpty(safeName)
			? $"CLAIM #{_board.ClaimId}"
			: $"#{_board.ClaimId} {safeName.ToUpperInvariant()}";
		if (_headerTitle.text != title) {
			_headerTitle.text = title;
		}
		(string badgeText, Color badgeColor) = ClaimUiStatusHelpers.ResolveStatusBadge(_board);
		if (_headerBadge.text != badgeText) {
			_headerBadge.text = badgeText;
		}
		_headerBadge.color = badgeColor;
	}

	private void OnTabSelected(int index) {
		_dialog.Dismiss();
		_statusTab.BlurInputs();
		_roomsTab.BlurInputs();

		if (index == 0) _statusTab.Open();
		else if (index == 1) _membersTab.Open();
		else if (index == 2) _roomsTab.Open();
		else if (index == 3) _contestTab.Open();
	}
}

/// <summary>Built widget references for <see cref="ClaimStatusTabView"/>.</summary>
internal readonly struct ClaimStatusTabWidgets {
	public readonly GameObject Root;
	public readonly RectTransform LeftPane;
	public readonly TextMeshProUGUI FlagsValue;
	public readonly TextMeshProUGUI PowerValue;
	public readonly Image[] SignalBars;
	public readonly TextMeshProUGUI RelayValue;
	public readonly TextMeshProUGUI IdleValue;
	public readonly ClaimPerimeterGraphic PerimeterPlot;

	public ClaimStatusTabWidgets(
		GameObject root,
		RectTransform leftPane,
		TextMeshProUGUI flagsValue,
		TextMeshProUGUI powerValue,
		Image[] signalBars,
		TextMeshProUGUI relayValue,
		TextMeshProUGUI idleValue,
		ClaimPerimeterGraphic perimeterPlot
	) {
		Root = root;
		LeftPane = leftPane;
		FlagsValue = flagsValue;
		PowerValue = powerValue;
		SignalBars = signalBars;
		RelayValue = relayValue;
		IdleValue = idleValue;
		PerimeterPlot = perimeterPlot;
	}
}

/// <summary>Builds the split-pane Status telemetry + Setup host (left) and vector perimeter map (right).</summary>
internal static class ClaimStatusTabLayout {
	public static ClaimStatusTabWidgets Build(Transform parent) {
		GameObject root = ScreenBuilder.CreateColumn(parent, "StatusTab", width: -1f, spacing: 6f);
		(RectTransform leftPane, RectTransform rightPane) = ScreenLayoutBuilder.CreateSplitPane(
			root.transform,
			name: "StatusSplit",
			leftWeight: 0.50f,
			leftMinWidth: 250f,
			leftPreferredWidth: 310f,
			rightMinWidth: 240f,
			rightPreferredWidth: 310f,
			panePadding: 9,
			paneSpacing: 5f,
			gap: 6f
		);

		(_, TextMeshProUGUI flagsVal) = ScreenDisplayBuilder.CreateCompactMetricRow(leftPane, "PERIMETER", "0 / 3", height: 20f);
		(_, TextMeshProUGUI powerVal) = ScreenDisplayBuilder.CreateCompactMetricRow(leftPane, "POWER", "0 W", height: 20f);

		GameObject relayRow = ScreenBuilder.CreateRow(leftPane, "RelaySignalRow", height: 20f, spacing: 6f);
		TextMeshProUGUI relayLbl = UiPrimitives.CreateLabel(relayRow.transform, "ODA RELAY", 12f, ScreenTheme.TextMuted, FontStyles.Bold);
		relayLbl.raycastTarget = false;
		UiPrimitives.SetFixedHeight(relayLbl.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 1f);
		(_, Image[] signalBars) = ScreenDisplayBuilder.CreateSignalBars(relayRow.transform);
		TextMeshProUGUI relayVal = UiPrimitives.CreateLabel(relayRow.transform, "-", 12f, UiTheme.TextWarning, FontStyles.Bold);
		relayVal.alignment = TextAlignmentOptions.MidlineRight;
		relayVal.raycastTarget = false;
		UiPrimitives.SetFixedHeight(relayVal.gameObject.AddComponent<LayoutElement>(), 20f, flexibleWidth: 0f);

		(_, TextMeshProUGUI idleVal) = ScreenDisplayBuilder.CreateCompactMetricRow(leftPane, "IDLE", "-", height: 20f);

		ScreenBuilder.CreateDivider(leftPane, height: 1f, color: UiTheme.WithAlpha(ScreenTheme.PanelBorder, 0.55f));

		GameObject lcdWell = ScreenLayoutBuilder.CreateLcdWell(rightPane, "PerimeterLcdWell", height: -1f, padX: 4, padY: 4, spacing: 0f);
		GameObject plotGo = UiPrimitives.CreateChild(lcdWell.transform, "PerimeterPlot", typeof(RectTransform), typeof(ClaimPerimeterGraphic), typeof(LayoutElement));
		ScreenLayoutBuilder.SetFlexibleLayout(plotGo.GetComponent<LayoutElement>(), 1f, 1f);
		ClaimPerimeterGraphic plot = plotGo.GetComponent<ClaimPerimeterGraphic>();
		plot.raycastTarget = false;

		return new ClaimStatusTabWidgets(root, leftPane, flagsVal, powerVal, signalBars, relayVal, idleVal, plot);
	}
}

/// <summary>
/// Split-pane Status and Setup tab pairing live telemetry and claim configuration (left) with
/// a live 2D vector perimeter schematic (right).
/// </summary>
internal sealed class ClaimStatusTabView {
	private readonly ClaimMotherboard _board;
	private readonly List<Vertex2D> _flagBuffer = new();
	private readonly ClaimStatusTabWidgets _w;
	private readonly ClaimSetupSection _setup;

	/// <summary>Root column GameObject for the Status tab.</summary>
	public GameObject Root => _w.Root;

	/// <summary>Builds the telemetry, inline setup form, and vector perimeter map beneath <paramref name="parent"/>.</summary>
	public ClaimStatusTabView(Transform parent, ClaimMotherboard board, ScreenDialogOverlay dialog) {
		_board = board;
		_w = ClaimStatusTabLayout.Build(parent);
		_setup = new ClaimSetupSection(_w.LeftPane, board, dialog, Render);
	}

	/// <summary>Reloads editable setup fields and refreshes telemetry and perimeter map on tab entry.</summary>
	public void Open() {
		_setup.Open();
		Render();
	}

	/// <summary>Updates live telemetry, perimeter schematic, and setup status banner without clobbering active inputs.</summary>
	public void Render() {
		_setup.Tick();
		RenderPerimeterMetric();
		_w.PowerValue.text = _board.IsServerClaim ? "0 W" : UnitFormatting.FormatPowerWatts(_board.RequiredPowerWatts);
		RenderRelayMetrics();
		RenderPerimeterPlot();
	}

	/// <summary>Releases keyboard focus from embedded setup inline inputs.</summary>
	public void BlurInputs() => _setup.BlurInputs();

	private void RenderPerimeterMetric() {
		float maxSpacing = AuthorisedPersonnelConfig.ClaimMaxFlagSpacingMeters;
		if (_board.FlagCount >= 3 && _board.HasOverlapConflict) {
			_w.FlagsValue.text = "OVERLAP";
			_w.FlagsValue.color = ScreenTheme.VariantDanger;
		} else if (_board.FlagCount >= 3 && _board.HasOversizedEdge) {
			_w.FlagsValue.text = $"GAP {_board.MaxEdgeLengthMeters:0}m > {maxSpacing:0}m";
			_w.FlagsValue.color = UiTheme.TextWarning;
		} else {
			_w.FlagsValue.text = _board.FlagCount >= 3
				? $"{_board.FlagCount} flags ({_board.AreaSquareMeters:0} m²)"
				: $"{_board.FlagCount} / 3 flags";
			_w.FlagsValue.color = ScreenTheme.TextPrimary;
		}
	}

	private void RenderRelayMetrics() {
		bool exempt = _board.IsServerClaim;
		bool locked = exempt || _board.SatelliteSignal >= OdaRelaySatellite.LockedSignalThreshold;
		ClaimUiStatusHelpers.RenderSignalBars(_w.SignalBars, _board.SatelliteSignal, exempt);
		if (exempt) {
			_w.RelayValue.text = "EXEMPT";
		} else if (locked) {
			_w.RelayValue.text = $"{Mathf.RoundToInt(_board.SatelliteSignal * 100f)}%";
		} else {
			_w.RelayValue.text = $"H {OdaRelaySatellite.AzimuthDegrees:0.#}°  V {OdaRelaySatellite.VerticalDegrees:0.#}°";
		}
		_w.RelayValue.color = locked ? UiTheme.TextSuccess : UiTheme.TextWarning;

		_w.IdleValue.text = exempt
			? "EXEMPT"
			: ClaimUiFormatting.FormatInactivityReadout(
				_board.InactiveSeconds,
				AuthorisedPersonnelConfig.ClaimInactivityExpiryDays,
				_board.Status == AreaClaimStatus.Derelict);
		_w.IdleValue.color = _board.Status == AreaClaimStatus.Derelict ? UiTheme.TextWarning : ScreenTheme.TextPrimary;
	}

	private void RenderPerimeterPlot() {
		AreaClaimRegistry.CollectClaimFlagPositions(_board.ClaimId, _flagBuffer);
		Thing hostThing = _board.AccessTarget;
		bool hasComp = hostThing.IsAlive();
		Vertex2D compPos = hasComp ? new Vertex2D(hostThing.Position.x, hostThing.Position.z) : default;
		float maxSpacing = AuthorisedPersonnelConfig.ClaimMaxFlagSpacingMeters;

		_w.PerimeterPlot.SetPlotData(
			_flagBuffer,
			hasComp,
			compPos,
			maxSpacing,
			_board.Status,
			_board.HasOversizedEdge,
			_board.HasOverlapConflict
		);
	}
}
