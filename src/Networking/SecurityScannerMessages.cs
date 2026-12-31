// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Pipes;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Api;
using AuthorisedPersonnel.Restraints;
using AuthorisedPersonnel.Structures;
using AuthorisedPersonnel.UI;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using ConsoleDevice = Assets.Scripts.Objects.Electrical.Console;

namespace AuthorisedPersonnel.Networking;

/// <summary>Client-to-server remote command (start scan / reset) for <see cref="SecurityScanner"/>.</summary>
public sealed class SecurityScannerCommandMessage : INetworkMessage {
	/// <summary>Reference ID of the target scanner.</summary>
	public long ScannerId { get; set; }

	/// <summary>When <c>true</c>, requests starting a scan; when <c>false</c>, requests resetting to Idle.</summary>
	public bool StartScan { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(ScannerId);
		writer.WriteBoolean(StartScan);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		ScannerId = reader.ReadInt64();
		StartScan = reader.ReadBoolean();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || ScannerId <= 0L) {
			return;
		}
		if (!SecurityScannerNetwork.TryGetValidSender(clientId, out Human sender)) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(ScannerId, out SecurityScanner scanner)) {
			return;
		}
		if (!SecurityScannerCommandAuth.CanCommand(sender, scanner, StartScan)) {
			return;
		}

		if (StartScan) {
			scanner.RequestRemoteScan();
		} else {
			scanner.RequestRemoteReset();
		}
	}
}

/// <summary>Server-to-client state &amp; detection list sync message for <see cref="SecurityScanner"/>.</summary>
public sealed class SecurityScannerStateMessage : INetworkMessage {
	/// <summary>Reference ID of the scanner structure.</summary>
	public long ScannerId { get; set; }

	/// <summary>Current <see cref="SecurityScannerState"/> byte.</summary>
	public byte State { get; set; }

	/// <summary>Scan sweep progress (<c>0..1</c>).</summary>
	public float ScanProgress { get; set; }

	/// <summary>Name of the most recently scanned subject.</summary>
	public string SubjectName { get; set; } = string.Empty;

	/// <summary>Detected contraband item display names.</summary>
	public string[] DetectedItems { get; set; } = Array.Empty<string>();

	/// <summary>Active 6-bit contraband category bitmask.</summary>
	public int ContrabandMask { get; set; } = (int)ContrabandCategory.All;

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(ScannerId);
		writer.WriteByte(State);
		writer.WriteSingle(ScanProgress);
		writer.WriteString(SubjectName ?? string.Empty);
		SecurityScannerNetwork.WriteDetectedItems(writer, DetectedItems);
		writer.WriteInt32(ContrabandMask);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		ScannerId = reader.ReadInt64();
		State = reader.ReadByte();
		ScanProgress = reader.ReadSingle();
		SubjectName = reader.ReadString() ?? string.Empty;
		DetectedItems = SecurityScannerNetwork.ReadDetectedItems(reader);
		ContrabandMask = reader.ReadInt32();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (GameManager.RunSimulation || ScannerId <= 0) {
			return;
		}
		if (ThingLifetime.TryFindAlive(ScannerId, out SecurityScanner scanner)) {
			scanner.ApplySyncedState((SecurityScannerState)State, ScanProgress, SubjectName, DetectedItems, ContrabandMask);
		}
	}
}

/// <summary>
/// Bidirectional contraband-filter bitmask message for <see cref="SecurityScanner"/>.
/// Clients send proposed filter changes to the host for Admin/console validation; the host broadcasts accepted masks to all clients.
/// </summary>
public sealed class SecurityScannerFilterMessage : INetworkMessage {
	/// <summary>Reference ID of the target scanner.</summary>
	public long ScannerId { get; set; }

	/// <summary>6-bit <see cref="ContrabandCategory"/> bitmask.</summary>
	public int ContrabandMask { get; set; } = (int)ContrabandCategory.All;

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(ScannerId);
		writer.WriteInt32(ContrabandMask);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		ScannerId = reader.ReadInt64();
		ContrabandMask = reader.ReadInt32();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (ScannerId <= 0L || !ThingLifetime.TryFindAlive(ScannerId, out SecurityScanner scanner)) {
			return;
		}

		ContrabandCategory sanitised = ContrabandApi.SanitiseMask(ContrabandMask);
		if (NetworkManager.IsServer) {
			if (!SecurityScannerNetwork.TryGetValidSender(clientId, out Human sender)
				|| !SecurityScannerCommandAuth.CanConfigure(sender, scanner)) {
				return;
			}
			scanner.SetFilterServer(sanitised);
			return;
		}

		scanner.ApplySyncedFilter(sanitised);
	}
}

/// <summary>Server-side console and checkpoint door authority checks for <see cref="SecurityScanner"/> network messages.</summary>
internal static class SecurityScannerCommandAuth {
	/// <summary>
	/// Returns whether <paramref name="sender"/> is within reach of a powered, operable Security Monitor,
	/// linked Security Checkpoint Console, or linked checkpoint door on <paramref name="scanner"/>'s data network.
	/// </summary>
	public static bool CanCommand(Human sender, SecurityScanner scanner, bool startScan) {
		if (startScan && SecurityCheckpointRegistry.IsSenderNearLinkedDoor(scanner, sender.Position, SecurityScannerNetwork.MaxConsoleInteractDistanceMeters)) {
			return true;
		}
		List<Device> devices = scanner.DataCable?.CableNetwork?.DataDeviceList;
		if (devices == null) {
			return false;
		}
		for (int i = 0; i < devices.Count; i++) {
			if (devices[i] is ConsoleDevice console && IsAuthorisedScannerConsole(sender, console, scanner.ReferenceId, startScan)) {
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Returns whether <paramref name="sender"/> is within reach of a powered Security Monitor
	/// on <paramref name="scanner"/>'s data network and has Admin rights on that Monitor board.
	/// </summary>
	public static bool CanConfigure(Human sender, SecurityScanner scanner) {
		List<Device> devices = scanner.DataCable?.CableNetwork?.DataDeviceList;
		if (devices == null) {
			return false;
		}
		for (int i = 0; i < devices.Count; i++) {
			if (devices[i] is ConsoleDevice console
				&& SecurityScannerNetwork.CanSenderOperateConsole(sender, console)
				&& CircuitboardScreenHost.TryGetForMotherboard(console.CurrentMotherboard, out SecurityScannerCircuitboardHost _)
				&& DeviceLockRegistry.CanAdminister(console.CurrentMotherboard, sender)) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="console"/> is an operable Monitor or linked Checkpoint Console for <paramref name="scannerId"/>.</summary>
	private static bool IsAuthorisedScannerConsole(Human sender, ConsoleDevice console, long scannerId, bool startScan) {
		if (!SecurityScannerNetwork.CanSenderOperateConsole(sender, console)) {
			return false;
		}
		if (CircuitboardScreenHost.TryGetForMotherboard(console.CurrentMotherboard, out SecurityScannerCircuitboardHost _)) {
			return true;
		}
		return startScan
			&& console.CurrentMotherboard is SecurityCheckpointCircuitboard cpBoard
			&& cpBoard.ScannerId == scannerId;
	}
}

/// <summary>Networking helper for <see cref="SecurityScanner"/> commands and state broadcasts.</summary>
internal static class SecurityScannerNetwork {
	private const int MaxSyncedDetectedItems = 24;
	internal const float MaxConsoleInteractDistanceMeters = 6.5f;

	/// <summary>Resolves an alive, unrestrained sender <see cref="Human"/> for a server-side message.</summary>
	public static bool TryGetValidSender(long clientId, out Human sender) =>
		HeldItemValidation.TryResolveAliveSender(clientId, out sender) && !HandcuffManager.IsCuffed(sender);

	/// <summary>Returns whether <paramref name="sender"/> can interact with <paramref name="console"/> (powered, in reach, and MkII-authorised).</summary>
	public static bool CanSenderOperateConsole(Human sender, ConsoleDevice console) {
		if (!console.IsAlive() || !console.OnOff || !console.Powered) {
			return false;
		}
		if (Vector3.Distance(sender.Position, console.Position) > MaxConsoleInteractDistanceMeters) {
			return false;
		}
		return !DeviceLockRegistry.HasMkIILock(console) || DeviceLockRegistry.CanOperate(console, sender);
	}

	/// <summary>Writes up to <see cref="MaxSyncedDetectedItems"/> detected contraband names into <paramref name="writer"/>.</summary>
	public static void WriteDetectedItems(RocketBinaryWriter writer, string[] items) =>
		BinaryIoHelper.WriteStringArray(writer, items, MaxSyncedDetectedItems);

	/// <summary>Reads detected contraband names from <paramref name="reader"/>, capping retained entries to <see cref="MaxSyncedDetectedItems"/>.</summary>
	public static string[] ReadDetectedItems(RocketBinaryReader reader) =>
		BinaryIoHelper.ReadStringArray(reader, MaxSyncedDetectedItems);

	/// <summary>Sends a client remote command (scan or reset) to the simulation host.</summary>
	public static void SendCommand(SecurityScanner scanner, bool startScan) {
		if (!NetworkManager.IsClient || !scanner.IsAlive()) {
			return;
		}
		new SecurityScannerCommandMessage {
			ScannerId = scanner.ReferenceId,
			StartScan = startScan
		}.SendToHost();
	}

	/// <summary>Sends a client contraband-filter update request to the simulation host.</summary>
	public static void SendSetFilter(SecurityScanner scanner, ContrabandCategory categories) {
		if (!NetworkManager.IsClient || !scanner.IsAlive()) {
			return;
		}
		new SecurityScannerFilterMessage {
			ScannerId = scanner.ReferenceId,
			ContrabandMask = (int)ContrabandApi.SanitiseMask((int)categories)
		}.SendToHost();
	}

	/// <summary>Broadcasts an accepted contraband-filter bitmask from the simulation host to all clients.</summary>
	public static void BroadcastFilter(SecurityScanner scanner, ContrabandCategory categories) {
		if (!scanner.IsAlive()) {
			return;
		}
		new SecurityScannerFilterMessage {
			ScannerId = scanner.ReferenceId,
			ContrabandMask = (int)ContrabandApi.SanitiseMask((int)categories)
		}.BroadcastToClients();
	}

	/// <summary>Broadcasts a scanner state change, detection list, and filter mask to all multiplayer clients.</summary>
	public static void BroadcastState(
		SecurityScanner scanner,
		SecurityScannerState state,
		float scanProgress,
		string subjectName,
		string[] detectedItems,
		int contrabandMask
	) {
		if (!scanner.IsAlive()) {
			return;
		}
		new SecurityScannerStateMessage {
			ScannerId = scanner.ReferenceId,
			State = (byte)state,
			ScanProgress = scanProgress,
			SubjectName = subjectName ?? string.Empty,
			DetectedItems = detectedItems ?? Array.Empty<string>(),
			ContrabandMask = (int)ContrabandApi.SanitiseMask(contrabandMask)
		}.BroadcastToClients();
	}
}
