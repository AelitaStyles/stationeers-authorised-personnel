// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Localization2;
using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Structures;

/// <summary>
/// Save data for <see cref="SecurityCheckpointLogicChip"/>.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;SecurityCheckpointLogicChipSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(SecurityCheckpointLogicChipSaveData))]
public class SecurityCheckpointLogicChipSaveData : LogicBaseSaveData {
	/// <summary>Linked Entry <see cref="Door"/> reference ID.</summary>
	[XmlElement]
	public long EntryDoorId { get; set; }

	/// <summary>Linked Exit <see cref="Door"/> reference ID.</summary>
	[XmlElement]
	public long ExitDoorId { get; set; }

	/// <summary>Linked <see cref="SecurityScanner"/> reference ID.</summary>
	[XmlElement]
	public long ScannerId { get; set; }
}

/// <summary>
/// Headless wall-mounted Security Checkpoint controller built via <see cref="LogicUnitPrefabBuilder"/>.
/// Links an Entry Door, Exit Door, and <see cref="SecurityScanner"/> via screw terminals and only
/// permits IC10 or Remote Security Monitor control (ideal for manned checkpoints).
/// </summary>
public class SecurityCheckpointLogicChip : LogicUnitBase, ISecurityCheckpointController {
	private const ushort LinksNetworkFlag = 1024;
	private const float SyncIntervalSeconds = 0.15f;

	private readonly CheckpointDoorTracker _doorTracker = new();
	private long _entryDoorId;
	private long _exitDoorId;
	private long _scannerId;
	private float _nextSyncAt;

	private volatile bool _pendingScan;
	private volatile bool _pendingReset;
	private volatile int _cachedMode;
	private volatile int _cachedContrabandCount;
	private volatile int _cachedActive;

	/// <summary>Linked Entry <see cref="Door"/> reference ID.</summary>
	public long EntryDoorId => _entryDoorId;

	/// <summary>Linked Exit <see cref="Door"/> reference ID.</summary>
	public long ExitDoorId => _exitDoorId;

	/// <summary>Linked <see cref="SecurityScanner"/> reference ID.</summary>
	public long ScannerId => _scannerId;

	/// <inheritdoc />
	bool ISecurityCheckpointController.IsControllerAlive => this.IsAlive();

	/// <inheritdoc />
	bool ISecurityCheckpointController.IsControllerPowered => OnOff && Powered;

	/// <inheritdoc />
	long ISecurityCheckpointController.LinkedEntryDoorId => _entryDoorId;

	/// <inheritdoc />
	long ISecurityCheckpointController.LinkedExitDoorId => _exitDoorId;

	/// <inheritdoc />
	SecurityScanner ISecurityCheckpointController.ResolveLinkedScanner() =>
		ResolveLinkedDevice<SecurityScanner>(_scannerId);

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
		SecurityCheckpointRuntime.RegisterController(this);
	}

	/// <inheritdoc />
	public override void OnDestroy() {
		SecurityCheckpointRuntime.UnregisterController(this);
		_doorTracker.ReleaseServer();
		base.OnDestroy();
	}

	/// <summary>Resolves linked devices on the data network and drives door states on the simulation host.</summary>
	protected virtual void Update() {
		if (!GameManager.RunSimulation || Time.unscaledTime < _nextSyncAt) {
			return;
		}
		_nextSyncAt = Time.unscaledTime + SyncIntervalSeconds;

		SecurityScanner scanner = ResolveLinkedDevice<SecurityScanner>(_scannerId);
		Door entry = ResolveLinkedDevice<Door>(_entryDoorId);
		Door exit = ResolveLinkedDevice<Door>(_exitDoorId);

		FlushIc10Commands(scanner);
		UpdateIc10Cache(scanner);
		_doorTracker.SyncServer(OnOff && Powered, scanner, entry, exit);
	}

	/// <inheritdoc />
	public override DelayedActionInstance InteractWith(Interactable interactable, Interaction interaction, bool doAction = true) {
		if (interactable != null) {
			DelayedActionInstance screwResult = TryHandleScrew(interactable, interaction, doAction);
			if (screwResult != null) {
				return screwResult;
			}
		}
		return base.InteractWith(interactable, interaction, doAction);
	}

	/// <inheritdoc />
	public override bool CanLogicRead(LogicType logicType) =>
		logicType is LogicType.Mode or LogicType.Setting or LogicType.Activate or LogicType.Quantity or LogicType.Open
		|| base.CanLogicRead(logicType);

	/// <inheritdoc />
	public override bool CanLogicWrite(LogicType logicType) =>
		logicType is LogicType.Activate or LogicType.ClearMemory || base.CanLogicWrite(logicType);

	/// <inheritdoc />
	public override double GetLogicValue(LogicType logicType) => logicType switch {
		LogicType.Mode => _cachedMode,
		LogicType.Activate => _cachedActive,
		LogicType.Quantity => _cachedContrabandCount,
		LogicType.Open => _cachedMode == (int)SecurityScannerState.Clear ? 1.0 : 0.0,
		LogicType.Setting => SecurityCheckpointRuntime.GetScannerSettingValue((SecurityScannerState)_cachedMode),
		_ => base.GetLogicValue(logicType)
	};

	/// <inheritdoc />
	public override void SetLogicValue(LogicType logicType, double value) {
		if (logicType == LogicType.Activate) {
			if (value >= 0.5) {
				_pendingScan = true;
			}
			return;
		}
		if (logicType == LogicType.ClearMemory) {
			if (value >= 0.5) {
				_pendingReset = true;
			}
			return;
		}
		base.SetLogicValue(logicType, value);
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText() ?? new StringBuilder();
		Door entry = ResolveLinkedDevice<Door>(_entryDoorId);
		Door exit = ResolveLinkedDevice<Door>(_exitDoorId);
		SecurityScanner scanner = ResolveLinkedDevice<SecurityScanner>(_scannerId);
		sb.AppendLine($"Entry: {SecurityCheckpointRuntime.FormatDeviceLabel(entry)}");
		sb.AppendLine($"Exit: {SecurityCheckpointRuntime.FormatDeviceLabel(exit)}");
		sb.AppendLine($"Scanner: {SecurityCheckpointRuntime.FormatDeviceLabel(scanner)}");
		return sb;
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData data = new SecurityCheckpointLogicChipSaveData();
		InitialiseSaveData(ref data);
		return data;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is SecurityCheckpointLogicChipSaveData chipData) {
			chipData.EntryDoorId = _entryDoorId;
			chipData.ExitDoorId = _exitDoorId;
			chipData.ScannerId = _scannerId;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData savedData) {
		base.DeserializeSave(savedData);
		if (savedData is SecurityCheckpointLogicChipSaveData chipData) {
			_entryDoorId = chipData.EntryDoorId;
			_exitDoorId = chipData.ExitDoorId;
			_scannerId = chipData.ScannerId;
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		WriteLinks(writer);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		ReadLinks(reader);
	}

	/// <inheritdoc />
	public override void BuildUpdate(RocketBinaryWriter writer, ushort networkUpdateType) {
		base.BuildUpdate(writer, networkUpdateType);
		if (Thing.IsNetworkUpdateRequired(LinksNetworkFlag, networkUpdateType)) {
			WriteLinks(writer);
		}
	}

	/// <inheritdoc />
	public override void ProcessUpdate(RocketBinaryReader reader, ushort networkUpdateType) {
		base.ProcessUpdate(reader, networkUpdateType);
		if (Thing.IsNetworkUpdateRequired(LinksNetworkFlag, networkUpdateType)) {
			ReadLinks(reader);
		}
	}

	/// <summary>Cycles the Entry Door, Exit Door, or Security Scanner screw assignment when clicked with a screwdriver.</summary>
	private DelayedActionInstance TryHandleScrew(Interactable interactable, Interaction interaction, bool doAction) {
		switch (interactable.Action) {
			case InteractableType.Button1:
				return LogicScrewHelper.HandleDeviceScrew(
					this, interactable, interaction, doAction,
					ResolveLinkedDevice<Door>(_entryDoorId),
					door => _entryDoorId = door != null ? door.ReferenceId : 0L,
					filter: d => d.ReferenceId != _exitDoorId,
					onAssigned: MarkLinksDirty
				);
			case InteractableType.Button2:
				return LogicScrewHelper.HandleDeviceScrew(
					this, interactable, interaction, doAction,
					ResolveLinkedDevice<Door>(_exitDoorId),
					door => _exitDoorId = door != null ? door.ReferenceId : 0L,
					filter: d => d.ReferenceId != _entryDoorId,
					onAssigned: MarkLinksDirty
				);
			case InteractableType.Button3:
				return LogicScrewHelper.HandleDeviceScrew(
					this, interactable, interaction, doAction,
					ResolveLinkedDevice<SecurityScanner>(_scannerId),
					scanner => _scannerId = scanner != null ? scanner.ReferenceId : 0L,
					onAssigned: MarkLinksDirty
				);
			default:
				return null;
		}
	}

	/// <summary>Resolves a linked device across either the input/data or output cable networks.</summary>
	private T ResolveLinkedDevice<T>(long referenceId) where T : Device {
		CableNetwork primary = InputNetwork1 ?? DataCableNetwork;
		return SecurityCheckpointRuntime.ResolveLinked<T>(primary, referenceId)
			?? SecurityCheckpointRuntime.ResolveLinked<T>(OutputNetwork1, referenceId);
	}

	/// <summary>Flags the chip's linked device IDs for network replication to clients.</summary>
	private void MarkLinksDirty() => NetworkUpdateFlags |= LinksNetworkFlag;

	/// <summary>Forwards queued IC10 scan and reset requests to the linked scanner on the main thread.</summary>
	private void FlushIc10Commands(SecurityScanner scanner) {
		if (_pendingReset) {
			_pendingReset = false;
			scanner?.RequestRemoteReset();
		}
		if (_pendingScan) {
			_pendingScan = false;
			if (OnOff && Powered) {
				scanner?.RequestRemoteScan();
			}
		}
	}

	/// <summary>Refreshes thread-safe volatile IC10 read mirrors from the linked <paramref name="scanner"/>.</summary>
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

	/// <summary>Serialises the three linked device IDs for join sync and network updates.</summary>
	private void WriteLinks(RocketBinaryWriter writer) {
		writer.WriteInt64(_entryDoorId);
		writer.WriteInt64(_exitDoorId);
		writer.WriteInt64(_scannerId);
	}

	/// <summary>Deserialises the three linked device IDs from join sync or network updates.</summary>
	private void ReadLinks(RocketBinaryReader reader) {
		_entryDoorId = reader.ReadInt64();
		_exitDoorId = reader.ReadInt64();
		_scannerId = reader.ReadInt64();
	}
}
