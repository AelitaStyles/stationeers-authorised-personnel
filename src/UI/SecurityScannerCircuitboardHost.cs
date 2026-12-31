// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Structures;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using ConsoleDevice = Assets.Scripts.Objects.Electrical.Console;

namespace AuthorisedPersonnel.UI;

/// <summary>
/// <see cref="ManagedCircuitboardHost"/> for <c>Circuitboard (Security Scanner)</c>.
/// Discovers connected <see cref="SecurityScanner"/> structures on the hosting Console's data
/// network, renders live telemetry and contraband detections, and forwards Console IC10 logic.
/// </summary>
public sealed class SecurityScannerCircuitboardHost : ManagedCircuitboardHost {
	private const float RefreshIntervalSeconds = 0.15f;

	private readonly SecurityScannerBoardView _view = new();
	private readonly List<SecurityScanner> _scanners = new();
	private SecurityScannerAccessSubView _accessSubView;

	private long _selectedScannerId;
	private float _nextRefreshAt;

	// Thread-safe IC10 mirrors updated on the main thread.
	private volatile int _cachedMode;
	private volatile int _cachedContrabandCount;
	private volatile int _cachedScannerCount;
	private volatile int _cachedActive;
	private volatile int _cachedFilterMask = 63;
	private volatile int _pendingIc10FilterMask = -1;
	private volatile bool _pendingIc10Scan;
	private volatile bool _pendingIc10Reset;

	/// <inheritdoc />
	protected override ScreenStyle MainScreenStyle => ScreenStyle.Terminal;

	/// <inheritdoc />
	protected override void BuildMainScreen(RectTransform viewport) {
		_view.Build(viewport, SelectPreviousScanner, SelectNextScanner, TriggerRemoteScan, TriggerRemoteReset);
	}

	/// <summary>Returns whether <paramref name="human"/> carries a valid MkII card matching this board's Security mask.</summary>
	public bool IsSecurityExempt(Human human) => DeviceLockRegistry.IsSecurityExempt(Board, human);

	/// <summary>
	/// Returns whether any powered Console hosting a <see cref="SecurityScannerCircuitboardHost"/>
	/// on <paramref name="network"/> exempts <paramref name="human"/> via its Security mask.
	/// </summary>
	public static bool IsSecurityExemptOnNetwork(CableNetwork network, Human human) {
		List<Device> devices = network?.DataDeviceList;
		if (devices == null || !human.IsAlive()) {
			return false;
		}
		for (int i = 0; i < devices.Count; i++) {
			if (IsConsoleExempting(devices[i], human)) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="device"/> is a powered Console whose Monitor board exempts <paramref name="human"/>.</summary>
	private static bool IsConsoleExempting(Device device, Human human) =>
		device is ConsoleDevice console
		&& console.IsAlive()
		&& console.OnOff
		&& console.Powered
		&& TryGetForMotherboard(console.CurrentMotherboard, out SecurityScannerCircuitboardHost host)
		&& host.IsSecurityExempt(human);

	/// <inheritdoc />
	protected override void BuildConfigScreen(RectTransform viewport) {
		_accessSubView = new SecurityScannerAccessSubView(
			viewport,
			() => Board,
			() => RefreshNetworkScanners(out _),
			SelectPreviousScanner,
			SelectNextScanner
		);
	}

	/// <inheritdoc />
	protected override void OnViewportSizeChanged(Vector2 virtualSize) {
		_view.ApplyViewportSize(virtualSize);
	}

	/// <inheritdoc />
	protected override void OnConfigViewportSizeChanged(Vector2 virtualSize) {
		_accessSubView?.ApplyLayout(IsConfigWide);
	}

	/// <inheritdoc />
	protected override void OnBoardReady() {
		RefreshNow();
	}

	/// <inheritdoc />
	protected override void OnModeChanged(bool isNormal) {
		if (!isNormal) {
			RefreshNetworkScanners(out int index);
			_accessSubView?.ApplyLayout(IsConfigWide);
			_accessSubView?.Open(index, _scanners.Count);
		} else {
			_accessSubView?.BlurInputs();
			RefreshNow();
		}
	}

	/// <inheritdoc />
	protected override void OnDestroy() {
		_accessSubView?.BlurInputs();
		base.OnDestroy();
	}

	/// <summary>Polls connected scanners, flushes IC10 commands, and refreshes the live screen when visible.</summary>
	private void Update() {
		FlushPendingIc10Commands();

		if (Time.unscaledTime < _nextRefreshAt) {
			return;
		}
		_nextRefreshAt = Time.unscaledTime + RefreshIntervalSeconds;

		SecurityScanner current = RefreshNetworkScanners(out int index);
		UpdateIc10Cache(current);

		if (IsScreenVisibleToPlayer()) {
			_view.Render(BuildSnapshot(current, index, _scanners.Count));
		} else if (!IsNormalMode && ScreensBuilt && HostConsole.IsAlive() && HostConsole.ShowComputerScreen) {
			_accessSubView?.RefreshFilter(index, _scanners.Count);
		}
	}

	/// <inheritdoc />
	public override bool CanReadLogic(LogicType logicType) =>
		logicType is LogicType.Mode or LogicType.Setting or LogicType.Quantity or LogicType.Activate or LogicType.Ratio;

	/// <inheritdoc />
	public override bool CanWriteLogic(LogicType logicType) =>
		logicType is LogicType.Activate or LogicType.ClearMemory or LogicType.Ratio;

	/// <inheritdoc />
	public override double GetLogicValue(LogicType logicType) => logicType switch {
		LogicType.Mode => _cachedMode,
		LogicType.Setting => _cachedContrabandCount,
		LogicType.Quantity => _cachedScannerCount,
		LogicType.Activate => _cachedActive,
		LogicType.Ratio => _cachedFilterMask,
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
		if (logicType == LogicType.Ratio) {
			_pendingIc10FilterMask = LogicValueHelper.ClampToInt(value, 0, 63);
			return true;
		}
		return false;
	}

	/// <summary>Applies queued main-thread IC10 filter, reset, and scan commands to the selected scanner.</summary>
	private void FlushPendingIc10Commands() {
		if (!_pendingIc10Scan && !_pendingIc10Reset && _pendingIc10FilterMask < 0) {
			return;
		}
		SecurityScanner target = RefreshNetworkScanners(out _);
		int pendingMask = _pendingIc10FilterMask;
		if (pendingMask >= 0) {
			_pendingIc10FilterMask = -1;
			target?.RequestSetFilterMask(pendingMask);
		}
		if (_pendingIc10Reset) {
			_pendingIc10Reset = false;
			target?.RequestRemoteReset();
		}
		if (_pendingIc10Scan) {
			_pendingIc10Scan = false;
			if (HostConsole.IsAlive() && HostConsole.OnOff && HostConsole.Powered) {
				target?.RequestRemoteScan();
			}
		}
	}

	/// <summary>Steps selection to the previous scanner on the data network.</summary>
	private void SelectPreviousScanner() => StepSelection(-1);

	/// <summary>Steps selection to the next scanner on the data network.</summary>
	private void SelectNextScanner() => StepSelection(1);

	/// <summary>Advances the selected scanner index by <paramref name="delta"/> with wrap-around.</summary>
	private void StepSelection(int delta) {
		RefreshNetworkScanners(out int index);
		if (_scanners.Count <= 1) {
			return;
		}
		int next = (index + delta + _scanners.Count) % _scanners.Count;
		_selectedScannerId = _scanners[next].ReferenceId;
		RefreshNow();
	}

	/// <summary>Requests starting a scan on the currently selected scanner.</summary>
	private void TriggerRemoteScan() {
		SecurityScanner target = RefreshNetworkScanners(out _);
		target?.RequestRemoteScan();
		RefreshNow();
	}

	/// <summary>Requests resetting the currently selected scanner back to Idle.</summary>
	private void TriggerRemoteReset() {
		SecurityScanner target = RefreshNetworkScanners(out _);
		target?.RequestRemoteReset();
		RefreshNow();
	}

	/// <summary>Re-discovers network scanners, refreshes IC10 caches, and redraws active console views.</summary>
	private void RefreshNow() {
		SecurityScanner current = RefreshNetworkScanners(out int index);
		UpdateIc10Cache(current);
		if (!GameManager.IsBatchMode && ScreensBuilt) {
			_view.Render(BuildSnapshot(current, index, _scanners.Count));
			if (!IsNormalMode) {
				_accessSubView?.RefreshFilter(index, _scanners.Count);
			}
		}
	}

	/// <summary>Populates all live <see cref="SecurityScanner"/> devices on the console's data network and returns the selected one.</summary>
	private SecurityScanner RefreshNetworkScanners(out int selectedIndex) {
		_scanners.Clear();
		selectedIndex = -1;

		List<Device> devices = HostConsole.IsAlive() ? HostConsole.DataCable?.CableNetwork?.DataDeviceList : null;
		if (devices == null) {
			return null;
		}

		for (int i = 0; i < devices.Count; i++) {
			if (devices[i] is SecurityScanner scanner && scanner.IsAlive()) {
				_scanners.Add(scanner);
			}
		}
		if (_scanners.Count == 0) {
			return null;
		}

		selectedIndex = ResolveSelectedIndex();
		_selectedScannerId = _scanners[selectedIndex].ReferenceId;
		return _scanners[selectedIndex];
	}

	/// <summary>Finds the list index of <c>_selectedScannerId</c>, defaulting to <c>0</c> if no longer connected.</summary>
	private int ResolveSelectedIndex() {
		for (int i = 0; i < _scanners.Count; i++) {
			if (_scanners[i].ReferenceId == _selectedScannerId) {
				return i;
			}
		}
		return 0;
	}

	/// <summary>Copies the selected scanner's telemetry into volatile IC10 mirror fields.</summary>
	private void UpdateIc10Cache(SecurityScanner current) {
		_cachedScannerCount = _scanners.Count;
		if (current == null) {
			_cachedMode = 0;
			_cachedContrabandCount = 0;
			_cachedActive = 0;
			_cachedFilterMask = 0;
			return;
		}
		_cachedMode = (int)current.ScanState;
		_cachedContrabandCount = current.LastDetectedItems.Length;
		_cachedActive = current.ScanState == SecurityScannerState.Scanning ? 1 : 0;
		_cachedFilterMask = current.ContrabandMask;
	}

	/// <summary>Assembles a display snapshot for <see cref="SecurityScannerBoardView"/> from <paramref name="scanner"/>.</summary>
	private static SecurityScannerDisplaySnapshot BuildSnapshot(SecurityScanner scanner, int index, int count) {
		if (scanner == null) {
			return new SecurityScannerDisplaySnapshot(false, false, string.Empty, 0, 0, SecurityScannerState.Idle, 0f, string.Empty, Array.Empty<string>());
		}

		string title = !string.IsNullOrEmpty(scanner.CustomName) ? scanner.CustomName : scanner.DisplayName;
		return new SecurityScannerDisplaySnapshot(
			hasScanner: true,
			isOnline: scanner.OnOff && scanner.Powered,
			scannerTitle: title,
			scannerIndex: index,
			scannerCount: count,
			state: scanner.ScanState,
			scanProgress01: scanner.ScanProgress01,
			subjectName: scanner.LastSubjectName,
			detectedItems: scanner.LastDetectedItems
		);
	}
}
