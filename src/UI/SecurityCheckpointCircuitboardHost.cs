// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Structures;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace AuthorisedPersonnel.UI;

/// <summary>
/// <see cref="ManagedCircuitboardHost"/> for <c>Circuitboard (Security Checkpoint)</c>.
/// Drives linked Entry/Exit doors alongside a <see cref="SecurityScanner"/>, exposes a walk-up
/// <c>SCAN</c> button and inline Setup screen, and forwards Console IC10 logic.
/// </summary>
public sealed class SecurityCheckpointCircuitboardHost : ManagedCircuitboardHost, ISecurityCheckpointController {
	private const float RefreshIntervalSeconds = 0.15f;

	private readonly SecurityCheckpointBoardView _view = new();
	private readonly CheckpointDoorTracker _doorTracker = new();
	private readonly List<CheckpointDeviceRow> _deviceRows = new();
	private float _nextRefreshAt;

	private volatile int _cachedMode;
	private volatile int _cachedContrabandCount;
	private volatile int _cachedActive;
	private volatile bool _pendingIc10Scan;
	private volatile bool _pendingIc10Reset;

	private SecurityCheckpointCircuitboard CheckpointBoard => Board as SecurityCheckpointCircuitboard;

	/// <inheritdoc />
	bool ISecurityCheckpointController.IsControllerAlive => this != null && HostConsole.IsAlive() && CheckpointBoard != null;

	/// <inheritdoc />
	bool ISecurityCheckpointController.IsControllerPowered => HostConsole.IsAlive() && HostConsole.OnOff && HostConsole.Powered;

	/// <inheritdoc />
	long ISecurityCheckpointController.LinkedEntryDoorId => CheckpointBoard != null ? CheckpointBoard.EntryDoorId : 0L;

	/// <inheritdoc />
	long ISecurityCheckpointController.LinkedExitDoorId => CheckpointBoard != null ? CheckpointBoard.ExitDoorId : 0L;

	/// <inheritdoc />
	SecurityScanner ISecurityCheckpointController.ResolveLinkedScanner() {
		SecurityCheckpointCircuitboard board = CheckpointBoard;
		CableNetwork net = GetDataNetwork();
		return board != null && net != null
			? SecurityCheckpointRuntime.ResolveLinked<SecurityScanner>(net, board.ScannerId)
			: null;
	}

	/// <inheritdoc />
	protected override ScreenStyle MainScreenStyle => ScreenStyle.Terminal;

	/// <inheritdoc />
	protected override void BuildMainScreen(RectTransform viewport) {
		_view.BuildMain(viewport, TriggerScan);
	}

	/// <inheritdoc />
	protected override void BuildConfigScreen(RectTransform viewport) {
		_view.BuildConfig(viewport, ToggleDeviceLink);
	}

	/// <inheritdoc />
	protected override void OnViewportSizeChanged(Vector2 virtualSize) {
		_view.ApplyViewportSize(virtualSize);
	}

	/// <inheritdoc />
	protected override void OnBoardReady() {
		SecurityCheckpointRuntime.RegisterController(this);
		RefreshNow();
	}

	/// <inheritdoc />
	protected override void OnModeChanged(bool isNormal) {
		if (!isNormal) {
			_view.InvalidateConfigList();
		}
		RefreshNow();
	}

	/// <summary>Unregisters this checkpoint controller and unlocks driven doors when deactivated.</summary>
	private void OnDisable() {
		SecurityCheckpointRuntime.UnregisterController(this);
		_doorTracker.ReleaseServer();
	}

	/// <inheritdoc />
	protected override void OnDestroy() {
		SecurityCheckpointRuntime.UnregisterController(this);
		_doorTracker.ReleaseServer();
		base.OnDestroy();
	}

	/// <summary>Flushes queued IC10 commands, drives linked checkpoint doors, and refreshes the console screen.</summary>
	private void Update() {
		FlushPendingIc10Commands();

		if (Time.unscaledTime < _nextRefreshAt) {
			return;
		}
		_nextRefreshAt = Time.unscaledTime + RefreshIntervalSeconds;

		ResolveLinked(out SecurityScanner scanner, out Door entry, out Door exit);
		UpdateIc10Cache(scanner);
		_doorTracker.SyncServer(HostConsole.IsAlive() && HostConsole.OnOff && HostConsole.Powered, scanner, entry, exit);

		if (IsScreenVisibleToPlayer() || (!IsNormalMode && ScreensBuilt && HostConsole.IsAlive() && HostConsole.ShowComputerScreen)) {
			_view.Render(BuildSnapshot(scanner, entry, exit));
		}
	}

	/// <inheritdoc />
	public override bool CanReadLogic(LogicType logicType) =>
		logicType is LogicType.Mode or LogicType.Setting or LogicType.Quantity or LogicType.Activate or LogicType.Open;

	/// <inheritdoc />
	public override bool CanWriteLogic(LogicType logicType) =>
		logicType is LogicType.Activate or LogicType.ClearMemory;

	/// <inheritdoc />
	public override double GetLogicValue(LogicType logicType) => logicType switch {
		LogicType.Mode => _cachedMode,
		LogicType.Setting => SecurityCheckpointRuntime.GetScannerSettingValue((SecurityScannerState)_cachedMode),
		LogicType.Quantity => _cachedContrabandCount,
		LogicType.Activate => _cachedActive,
		LogicType.Open => _cachedMode == (int)SecurityScannerState.Clear ? 1.0 : 0.0,
		_ => 0.0
	};

	/// <inheritdoc />
	public override bool SetLogicValue(LogicType logicType, double value) {
		if (logicType == LogicType.Activate) {
			if (value >= 0.5) {
				_pendingIc10Scan = true;
			}
			return true;
		}
		if (logicType == LogicType.ClearMemory) {
			if (value >= 0.5) {
				_pendingIc10Reset = true;
			}
			return true;
		}
		return false;
	}

	/// <summary>Requests a scan on the linked <see cref="SecurityScanner"/> from the walk-up button.</summary>
	private void TriggerScan() {
		ResolveLinked(out SecurityScanner scanner, out _, out _);
		if (scanner.IsAlive()) {
			scanner.RequestRemoteScan();
		}
		RefreshNow();
	}

	/// <summary>Links or unlinks a scanner or door row clicked in the Config device list.</summary>
	private void ToggleDeviceLink(long referenceId, bool isDoor) {
		SecurityCheckpointCircuitboard board = CheckpointBoard;
		if (board == null || referenceId <= 0L) {
			return;
		}
		ResolveLinked(out SecurityScanner scanner, out Door entry, out Door exit);
		long activeEntry = entry.IsAlive() ? entry.ReferenceId : 0L;
		long activeExit = exit.IsAlive() ? exit.ReferenceId : 0L;
		long activeScanner = scanner.IsAlive() ? scanner.ReferenceId : 0L;
		CheckpointDeviceListBuilder.ComputeToggledLinks(
			activeEntry, activeExit, activeScanner, referenceId, isDoor,
			out long nextEntry, out long nextExit, out long nextScanner);
		SecurityCheckpointNetwork.RequestSetLinks(board, nextEntry, nextExit, nextScanner);
		_view.InvalidateConfigList();
		RefreshNow();
	}

	/// <summary>Forwards queued main-thread IC10 scan and reset requests to the linked scanner.</summary>
	private void FlushPendingIc10Commands() {
		if (!_pendingIc10Scan && !_pendingIc10Reset) {
			return;
		}
		ResolveLinked(out SecurityScanner scanner, out _, out _);
		if (_pendingIc10Reset) {
			_pendingIc10Reset = false;
			scanner?.RequestRemoteReset();
		}
		if (_pendingIc10Scan) {
			_pendingIc10Scan = false;
			if (HostConsole.IsAlive() && HostConsole.OnOff && HostConsole.Powered) {
				scanner?.RequestRemoteScan();
			}
		}
	}

	/// <summary>Re-resolves linked devices, updates IC10 caches, and redraws the screen immediately.</summary>
	private void RefreshNow() {
		ResolveLinked(out SecurityScanner scanner, out Door entry, out Door exit);
		UpdateIc10Cache(scanner);
		if (!GameManager.IsBatchMode && ScreensBuilt) {
			_view.Render(BuildSnapshot(scanner, entry, exit));
		}
	}

	/// <summary>Returns the hosting Console's data <see cref="CableNetwork"/>, or <c>null</c>.</summary>
	private CableNetwork GetDataNetwork() =>
		HostConsole.IsAlive() ? HostConsole.DataCable?.CableNetwork : null;

	/// <summary>Resolves the linked scanner, Entry door, and Exit door on the hosting Console's data network.</summary>
	private void ResolveLinked(out SecurityScanner scanner, out Door entry, out Door exit) {
		SecurityCheckpointCircuitboard board = CheckpointBoard;
		CableNetwork net = GetDataNetwork();
		if (board == null || net == null) {
			scanner = null;
			entry = null;
			exit = null;
			return;
		}
		scanner = SecurityCheckpointRuntime.ResolveLinked<SecurityScanner>(net, board.ScannerId);
		entry = SecurityCheckpointRuntime.ResolveLinked<Door>(net, board.EntryDoorId);
		exit = SecurityCheckpointRuntime.ResolveLinked<Door>(net, board.ExitDoorId);
	}

	/// <summary>Updates volatile IC10 mirror fields from the linked <paramref name="scanner"/>.</summary>
	private void UpdateIc10Cache(SecurityScanner scanner) {
		if (!scanner.IsAlive()) {
			_cachedMode = 0;
			_cachedContrabandCount = 0;
			_cachedActive = 0;
			return;
		}
		_cachedMode = (int)scanner.ScanState;
		_cachedContrabandCount = scanner.LastDetectedItems.Length;
		_cachedActive = scanner.ScanState == SecurityScannerState.Scanning ? 1 : 0;
	}

	/// <summary>Assembles a render snapshot for both the Main and Config pages of the Checkpoint Console.</summary>
	private SecurityCheckpointDisplaySnapshot BuildSnapshot(SecurityScanner scanner, Door entry, Door exit) {
		bool configured = scanner.IsAlive();
		bool online = configured && scanner.OnOff && scanner.Powered;
		int linkedCount = (configured ? 1 : 0) + (entry.IsAlive() ? 1 : 0) + (exit.IsAlive() ? 1 : 0);
		CheckpointDeviceListBuilder.PopulateRows(
			GetDataNetwork(),
			CheckpointBoard,
			_deviceRows
		);
		return new SecurityCheckpointDisplaySnapshot(
			isConfigured: configured,
			isScannerOnline: online,
			state: configured ? scanner.ScanState : SecurityScannerState.Idle,
			scanProgress01: configured ? scanner.ScanProgress01 : 0f,
			contrabandCount: configured ? scanner.LastDetectedItems.Length : 0,
			linkedCount: linkedCount,
			devices: _deviceRows
		);
	}
}

/// <summary>
/// Builds sorted paired-device rows and resolves click-to-toggle role assignments
/// (Scanner, Entry Door, Exit Door) for the Checkpoint Console's Config screen.
/// </summary>
internal static class CheckpointDeviceListBuilder {
	/// <summary>Populates <paramref name="output"/> with all linkable scanners and doors on <paramref name="net"/>.</summary>
	public static void PopulateRows(CableNetwork net, SecurityCheckpointCircuitboard board, List<CheckpointDeviceRow> output) {
		output.Clear();
		if (board == null || net?.DataDeviceList == null) {
			return;
		}

		List<SecurityScanner> scanners = new();
		List<Door> doors = new();
		SecurityCheckpointRuntime.CollectNetworkDevices(net, scanners);
		SecurityCheckpointRuntime.CollectNetworkDevices(net, doors);
		scanners.Sort(CompareDevices);
		doors.Sort(CompareDevices);

		bool hasEntry = SecurityCheckpointRuntime.ResolveLinked<Door>(net, board.EntryDoorId).IsAlive();
		bool hasExit = SecurityCheckpointRuntime.ResolveLinked<Door>(net, board.ExitDoorId).IsAlive();

		for (int i = 0; i < scanners.Count; i++) {
			AddScannerRow(scanners[i], board.ScannerId, output);
		}
		for (int i = 0; i < doors.Count; i++) {
			AddDoorRow(doors[i], board.EntryDoorId, board.ExitDoorId, hasEntry, hasExit, output);
		}
	}

	/// <summary>Computes the updated link IDs when a device row is clicked in the Config list.</summary>
	public static void ComputeToggledLinks(
		long entryId,
		long exitId,
		long scannerId,
		long clickedId,
		bool isDoor,
		out long nextEntry,
		out long nextExit,
		out long nextScanner
	) {
		nextEntry = entryId;
		nextExit = exitId;
		nextScanner = scannerId;
		if (!isDoor) {
			nextScanner = clickedId == scannerId ? 0L : clickedId;
			return;
		}
		if (clickedId == entryId) {
			nextEntry = 0L;
		} else if (clickedId == exitId) {
			nextExit = 0L;
		} else if (entryId <= 0L) {
			nextEntry = clickedId;
		} else if (exitId <= 0L) {
			nextExit = clickedId;
		}
	}

	/// <summary>Appends a linkable <see cref="SecurityScanner"/> row to <paramref name="output"/>.</summary>
	private static void AddScannerRow(SecurityScanner scanner, long linkedScannerId, List<CheckpointDeviceRow> output) {
		bool isLinked = scanner.ReferenceId == linkedScannerId;
		output.Add(new CheckpointDeviceRow(
			referenceId: scanner.ReferenceId,
			label: SecurityCheckpointRuntime.FormatDeviceLabel(scanner),
			icon: scanner.Thumbnail,
			roleTag: isLinked ? "SCANNER" : "+ SCANNER",
			isLinked: isLinked,
			isDoor: false,
			isActionable: true
		));
	}

	/// <summary>Appends a linkable <see cref="Door"/> row with its current Entry/Exit assignment tag to <paramref name="output"/>.</summary>
	private static void AddDoorRow(Door door, long entryId, long exitId, bool hasEntry, bool hasExit, List<CheckpointDeviceRow> output) {
		long id = door.ReferenceId;
		bool isEntry = id == entryId;
		bool isExit = id == exitId;
		bool isLinked = isEntry || isExit;
		string tag = ResolveDoorTag(isEntry, isExit, hasEntry, hasExit);
		bool actionable = isLinked || !hasEntry || !hasExit;

		output.Add(new CheckpointDeviceRow(
			referenceId: id,
			label: SecurityCheckpointRuntime.FormatDeviceLabel(door),
			icon: door.Thumbnail,
			roleTag: tag,
			isLinked: isLinked,
			isDoor: true,
			isActionable: actionable
		));
	}

	/// <summary>Determines the right-aligned action tag shown for a door row.</summary>
	private static string ResolveDoorTag(bool isEntry, bool isExit, bool hasEntry, bool hasExit) {
		if (isEntry) return "ENTRY";
		if (isExit) return "EXIT";
		if (!hasEntry) return "+ ENTRY";
		if (!hasExit) return "+ EXIT";
		return string.Empty;
	}

	/// <summary>Sorts linkable devices alphabetically by display label with reference-ID tie-breaking.</summary>
	private static int CompareDevices(Device a, Device b) {
		int cmp = string.Compare(
			SecurityCheckpointRuntime.FormatDeviceLabel(a),
			SecurityCheckpointRuntime.FormatDeviceLabel(b),
			StringComparison.OrdinalIgnoreCase
		);
		return cmp != 0 ? cmp : a.ReferenceId.CompareTo(b.ReferenceId);
	}
}
