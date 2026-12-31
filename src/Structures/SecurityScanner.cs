// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using AuthorisedPersonnel.Api;
using AuthorisedPersonnel.Networking;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Structures;

/// <summary>
/// Save data for <see cref="SecurityScanner"/>.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;SecurityScannerSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(SecurityScannerSaveData))]
public class SecurityScannerSaveData : StructureSaveData {
	/// <summary>Persisted <see cref="SecurityScannerState"/>.</summary>
	[XmlElement]
	public byte ScannerState { get; set; }

	/// <summary>Persisted <see cref="ContrabandCategory"/> bitmask.</summary>
	[XmlElement]
	public int ContrabandMask { get; set; } = (int)ContrabandCategory.All;
}

/// <summary>
/// Vertical-track X-Ray Security Scanner that sweeps the cell directly in front of it,
/// inspects carried items for contraband, and exposes telemetry and IC10 logic.
/// Driven by a Security Checkpoint Console, Checkpoint Logic Chip, Remote Security Monitor, or IC10.
/// </summary>
public class SecurityScanner : Device {
	/// <summary>Duration in seconds of one full down-and-up scanner head sweep.</summary>
	public const float ScanDurationSeconds = 8.0f;

	private const float ExitCheckGraceSeconds = 0.8f;
	private const float IdlePowerWatts = 25f;
	private const float ScanPowerWatts = 1000f;

	private volatile byte _stateByte;
	private volatile float _scanProgress01;
	private volatile int _lastContrabandCount;
	private volatile int _contrabandMask = (int)ContrabandCategory.All;
	private volatile int _pendingFilterMask = -1;
	private volatile bool _pendingRemoteScan;
	private volatile bool _pendingRemoteReset;

	private string _lastSubjectName = string.Empty;
	private string[] _lastDetectedItems = Array.Empty<string>();
	private float _stateElapsed;
	private SecurityScannerVisuals _visuals;

	/// <summary>Current operating state of this scanner.</summary>
	public SecurityScannerState ScanState => (SecurityScannerState)_stateByte;

	/// <summary>Current scan sweep progress (<c>0..1</c>).</summary>
	public float ScanProgress01 => _scanProgress01;

	/// <summary>Display name of the most recently scanned subject, if any.</summary>
	public string LastSubjectName => _lastSubjectName;

	/// <summary>Contraband item names detected on the most recent scan.</summary>
	public string[] LastDetectedItems => _lastDetectedItems;

	/// <summary>Active contraband categories screened by this scanner.</summary>
	public ContrabandCategory EnabledCategories => (ContrabandCategory)_contrabandMask;

	/// <summary>Active 6-bit contraband category bitmask (<c>0..63</c>).</summary>
	public int ContrabandMask => _contrabandMask;

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
		if (InteractOnOff != null) {
			InteractOnOff.State = 1;
		}
	}

	/// <inheritdoc />
	public override void OnDestroy() {
		_visuals?.Dispose();
		_visuals = null;
		base.OnDestroy();
	}

	/// <summary>Allows placing this scanner track on the same grid face as a <see cref="Assets.Scripts.Objects.Structures.Wall"/> while blocking other structures.</summary>
	public override CanConstructInfo CanConstructCell(Cell cell, Vector3 position) =>
		SecurityScannerEvaluator.CanConstructCell(cell, position);

	/// <inheritdoc />
	public override float GetUsedPower(CableNetwork cableNetwork) {
		if (PowerCable == null || PowerCable.CableNetwork != cableNetwork || !OnOff || !IsStructureCompleted) {
			return 0f;
		}
		return ScanState == SecurityScannerState.Scanning ? ScanPowerWatts : IdlePowerWatts;
	}

	/// <summary>Requests a remote scan start (from a checkpoint controller, monitor console, or IC10).</summary>
	public void RequestRemoteScan() {
		if (!OnOff || !Powered || ScanState != SecurityScannerState.Idle) {
			return;
		}
		if (GameManager.RunSimulation) {
			_pendingRemoteScan = true;
		} else if (NetworkManager.IsClient) {
			SecurityScannerNetwork.SendCommand(this, startScan: true);
		}
	}

	/// <summary>Requests a remote reset to Idle (from a checkpoint controller, monitor console, or IC10).</summary>
	public void RequestRemoteReset() {
		if (ScanState == SecurityScannerState.Idle) {
			return;
		}
		if (GameManager.RunSimulation) {
			_pendingRemoteReset = true;
		} else if (NetworkManager.IsClient) {
			SecurityScannerNetwork.SendCommand(this, startScan: false);
		}
	}

	/// <summary>Updates scan state machine on host and smooth head/audio visuals on clients.</summary>
	protected virtual void Update() {
		float dt = Time.deltaTime;
		if (GameManager.RunSimulation) {
			FlushRemoteCommands();
			TickSimulation(dt);
		} else if (ScanState == SecurityScannerState.Scanning) {
			_scanProgress01 = Mathf.Clamp01(_scanProgress01 + dt / ScanDurationSeconds);
		}

		if (!GameManager.IsBatchMode) {
			_visuals ??= new SecurityScannerVisuals(transform);
			_visuals.Update(ScanState, OnOff && Powered, _scanProgress01);
		}
	}

	/// <summary>Requests updating this scanner's active <see cref="ContrabandCategory"/> bitmask.</summary>
	public void RequestSetFilter(ContrabandCategory categories) {
		ContrabandCategory sanitised = ContrabandApi.SanitiseMask((int)categories);
		if (GameManager.RunSimulation) {
			SetFilterServer(sanitised);
		} else if (NetworkManager.IsClient) {
			SecurityScannerNetwork.SendSetFilter(this, sanitised);
		}
	}

	/// <summary>Requests updating this scanner's active contraband filter from a raw integer bitmask.</summary>
	public void RequestSetFilterMask(int rawMask) =>
		RequestSetFilter(ContrabandApi.SanitiseMask(rawMask));

	/// <summary>Authoritatively updates this scanner's contraband filter on the simulation host and broadcasts to clients.</summary>
	internal void SetFilterServer(ContrabandCategory categories) {
		int next = (int)ContrabandApi.SanitiseMask((int)categories);
		if (next == _contrabandMask) {
			return;
		}
		_contrabandMask = next;
		SecurityScannerNetwork.BroadcastFilter(this, (ContrabandCategory)next);
	}

	/// <summary>Applies a host-broadcast contraband filter mask on multiplayer clients.</summary>
	internal void ApplySyncedFilter(ContrabandCategory categories) {
		_contrabandMask = (int)ContrabandApi.SanitiseMask((int)categories);
	}

	/// <summary>Applies a host-broadcast state, detection list, and filter mask on multiplayer clients.</summary>
	internal void ApplySyncedState(SecurityScannerState state, float scanProgress, string subjectName, string[] detectedItems, int contrabandMask) {
		SecurityScannerState sanitised = SanitiseState((byte)state);
		bool changed = (byte)sanitised != _stateByte;
		_stateByte = (byte)sanitised;
		_scanProgress01 = Mathf.Clamp01(scanProgress);
		_lastSubjectName = subjectName ?? string.Empty;
		_lastDetectedItems = detectedItems ?? Array.Empty<string>();
		_lastContrabandCount = _lastDetectedItems.Length;
		_contrabandMask = (int)ContrabandApi.SanitiseMask(contrabandMask);
		if (changed) {
			SecurityScannerVisuals.PlayStateCue(sanitised, Position);
		}
	}

	/// <inheritdoc />
	public override bool CanLogicRead(LogicType logicType) =>
		logicType is LogicType.Mode or LogicType.Setting or LogicType.Activate or LogicType.Quantity or LogicType.Open or LogicType.Ratio
		|| base.CanLogicRead(logicType);

	/// <inheritdoc />
	public override bool CanLogicWrite(LogicType logicType) =>
		logicType is LogicType.Activate or LogicType.ClearMemory or LogicType.Ratio || base.CanLogicWrite(logicType);

	/// <inheritdoc />
	public override double GetLogicValue(LogicType logicType) {
		switch (logicType) {
			case LogicType.Mode:
				return _stateByte;
			case LogicType.Activate:
				return ScanState == SecurityScannerState.Scanning ? 1.0 : 0.0;
			case LogicType.Quantity:
				return _lastContrabandCount;
			case LogicType.Open:
				return ScanState == SecurityScannerState.Clear ? 1.0 : 0.0;
			case LogicType.Setting:
				return SecurityCheckpointRuntime.GetScannerSettingValue(ScanState);
			case LogicType.Ratio:
				return _contrabandMask;
			default:
				return base.GetLogicValue(logicType);
		}
	}

	/// <inheritdoc />
	public override void SetLogicValue(LogicType logicType, double value) {
		if (logicType == LogicType.Activate) {
			if (value >= 0.5) {
				_pendingRemoteScan = true;
			}
			return;
		}
		if (logicType == LogicType.ClearMemory) {
			if (value >= 0.5) {
				_pendingRemoteReset = true;
			}
			return;
		}
		if (logicType == LogicType.Ratio) {
			_pendingFilterMask = (int)ContrabandApi.SanitiseMask(LogicValueHelper.ClampToInt(value, 0, 63));
			return;
		}
		base.SetLogicValue(logicType, value);
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText() ?? new StringBuilder();
		sb.AppendLine($"Status: {ScanState}");
		if (_lastContrabandCount > 0) {
			sb.AppendLine($"Contraband: {_lastContrabandCount}");
		}
		return sb;
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData data = new SecurityScannerSaveData();
		InitialiseSaveData(ref data);
		return data;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is SecurityScannerSaveData scannerData) {
			scannerData.ScannerState = _stateByte;
			scannerData.ContrabandMask = _contrabandMask;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData savedData) {
		base.DeserializeSave(savedData);
		if (savedData is SecurityScannerSaveData scannerData) {
			SecurityScannerState loaded = SanitiseState(scannerData.ScannerState);
			_stateByte = (byte)(loaded == SecurityScannerState.Scanning ? SecurityScannerState.Idle : loaded);
			_contrabandMask = (int)ContrabandApi.SanitiseMask(scannerData.ContrabandMask);
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteByte(_stateByte);
		writer.WriteSingle(_scanProgress01);
		writer.WriteString(_lastSubjectName ?? string.Empty);
		SecurityScannerNetwork.WriteDetectedItems(writer, _lastDetectedItems);
		writer.WriteInt32(_contrabandMask);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		_stateByte = (byte)SanitiseState(reader.ReadByte());
		_scanProgress01 = Mathf.Clamp01(reader.ReadSingle());
		_lastSubjectName = reader.ReadString() ?? string.Empty;
		_lastDetectedItems = SecurityScannerNetwork.ReadDetectedItems(reader);
		_lastContrabandCount = _lastDetectedItems.Length;
		_contrabandMask = (int)ContrabandApi.SanitiseMask(reader.ReadInt32());
	}

	/// <summary>Applies queued main-thread IC10 or remote scan, reset, and filter commands.</summary>
	private void FlushRemoteCommands() {
		int pendingMask = _pendingFilterMask;
		if (pendingMask >= 0) {
			_pendingFilterMask = -1;
			SetFilterServer((ContrabandCategory)pendingMask);
		}
		if (_pendingRemoteReset) {
			_pendingRemoteReset = false;
			if (ScanState != SecurityScannerState.Idle) {
				SetStateServer(SecurityScannerState.Idle, _lastSubjectName, Array.Empty<string>());
			}
		}
		if (_pendingRemoteScan) {
			_pendingRemoteScan = false;
			if (OnOff && Powered && ScanState == SecurityScannerState.Idle) {
				StartScanServer();
			}
		}
	}

	/// <summary>Begins an authoritative 8-second sweep from Idle.</summary>
	private void StartScanServer() =>
		SetStateServer(SecurityScannerState.Scanning, string.Empty, Array.Empty<string>());

	/// <summary>Advances the authoritative scan sweep timer and resets to Idle once the subject leaves the zone.</summary>
	private void TickSimulation(float dt) {
		if (!OnOff || !Powered) {
			if (ScanState != SecurityScannerState.Idle) {
				SetStateServer(SecurityScannerState.Idle, string.Empty, Array.Empty<string>());
			}
			return;
		}

		_stateElapsed += dt;
		if (ScanState == SecurityScannerState.Scanning) {
			_scanProgress01 = Mathf.Clamp01(_stateElapsed / ScanDurationSeconds);
			if (_stateElapsed >= ScanDurationSeconds) {
				EvaluateScanResult();
			}
		} else if (ScanState is SecurityScannerState.Clear or SecurityScannerState.Contraband
			&& _stateElapsed >= ExitCheckGraceSeconds
			&& !IsAnyHumanInScanZone()) {
			SetStateServer(SecurityScannerState.Idle, _lastSubjectName, _lastDetectedItems);
		}
	}

	/// <summary>Evaluates all humans in the scan zone at sweep completion and transitions to Clear, Contraband, or Idle.</summary>
	private void EvaluateScanResult() {
		string subject = SecurityScannerEvaluator.Evaluate(this, out string[] detected);
		if (string.IsNullOrEmpty(subject)) {
			// Do not mark Clear or unlock a linked exit door when no subject was in the scan zone.
			SetStateServer(SecurityScannerState.Idle, string.Empty, Array.Empty<string>());
			return;
		}
		SecurityScannerState next = detected.Length > 0 ? SecurityScannerState.Contraband : SecurityScannerState.Clear;
		SetStateServer(next, subject, detected);
	}

	/// <summary>Returns whether any alive <see cref="Assets.Scripts.Objects.Entities.Human"/> is standing in the scan cell directly in front of this track.</summary>
	internal bool IsAnyHumanInScanZone() => SecurityScannerEvaluator.IsAnyHumanInScanZone(this);

	/// <summary>Returns whether <paramref name="worldPos"/> lies inside the 1x1x1 cell directly in front of this scanner track.</summary>
	internal bool IsPointInScanZone(Vector3 worldPos) {
		Vector3 local = transform.InverseTransformPoint(worldPos);
		return local.x >= -0.95f && local.x <= 0.95f
			&& local.y >= -1.05f && local.y <= 1.05f
			&& local.z >= -1.95f && local.z <= -0.20f;
	}

	/// <summary>Clamps raw persisted or synced state bytes into valid <see cref="SecurityScannerState"/> values.</summary>
	private static SecurityScannerState SanitiseState(byte raw) =>
		raw <= (byte)SecurityScannerState.Contraband ? (SecurityScannerState)raw : SecurityScannerState.Idle;

	/// <summary>Commits a state transition on the host, plays audio cues, and broadcasts to multiplayer clients.</summary>
	private void SetStateServer(SecurityScannerState next, string subjectName, string[] detectedItems) {
		_stateByte = (byte)next;
		_stateElapsed = 0f;
		_scanProgress01 = 0f;
		_lastSubjectName = subjectName ?? string.Empty;
		_lastDetectedItems = detectedItems ?? Array.Empty<string>();
		_lastContrabandCount = _lastDetectedItems.Length;
		SecurityScannerVisuals.PlayStateCue(next, Position);
		SecurityScannerNetwork.BroadcastState(this, next, _scanProgress01, _lastSubjectName, _lastDetectedItems, _contrabandMask);
	}
}
