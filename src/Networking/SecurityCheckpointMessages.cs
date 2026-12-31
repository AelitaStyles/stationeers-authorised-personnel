// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Restraints;
using AuthorisedPersonnel.Structures;
using AuthorisedPersonnel.UI;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using ConsoleDevice = Assets.Scripts.Objects.Electrical.Console;

namespace AuthorisedPersonnel.Networking;

/// <summary>
/// Bidirectional sync message for <see cref="SecurityCheckpointCircuitboard"/> linked device IDs.
/// Clients send proposed link changes to the server for validation; the server broadcasts accepted
/// links to all connected clients.
/// </summary>
public sealed class SecurityCheckpointLinksMessage : INetworkMessage {
	/// <summary>Reference ID of the <see cref="SecurityCheckpointCircuitboard"/>.</summary>
	public long BoardId { get; set; }

	/// <summary>Linked Entry <see cref="Door"/> reference ID.</summary>
	public long EntryDoorId { get; set; }

	/// <summary>Linked Exit <see cref="Door"/> reference ID.</summary>
	public long ExitDoorId { get; set; }

	/// <summary>Linked <see cref="SecurityScanner"/> reference ID.</summary>
	public long ScannerId { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(BoardId);
		writer.WriteInt64(EntryDoorId);
		writer.WriteInt64(ExitDoorId);
		writer.WriteInt64(ScannerId);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		BoardId = reader.ReadInt64();
		EntryDoorId = reader.ReadInt64();
		ExitDoorId = reader.ReadInt64();
		ScannerId = reader.ReadInt64();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (BoardId <= 0L || !ThingLifetime.TryFindAlive(BoardId, out SecurityCheckpointCircuitboard board)) {
			return;
		}

		SecurityCheckpointNetwork.SanitiseLinks(EntryDoorId, ExitDoorId, ScannerId, out long entryId, out long exitId, out long scannerId);
		if (NetworkManager.IsServer) {
			ApplyOnServer(clientId, board, entryId, exitId, scannerId);
			return;
		}

		board.ApplyLinks(entryId, exitId, scannerId);
	}

	/// <summary>Validates sender reach, console authorisation, and data-network membership before applying and broadcasting links.</summary>
	private void ApplyOnServer(long clientId, SecurityCheckpointCircuitboard board, long entryId, long exitId, long scannerId) {
		ConsoleDevice console = board.ParentComputer as ConsoleDevice;
		if (!console.IsAlive()
			|| !SecurityScannerNetwork.TryGetValidSender(clientId, out Human sender)
			|| !SecurityScannerNetwork.CanSenderOperateConsole(sender, console)) {
			return;
		}

		CableNetwork net = console.DataCable?.CableNetwork;
		long validEntry = SecurityCheckpointRuntime.ResolveLinked<Door>(net, entryId) != null ? entryId : 0L;
		long validExit = SecurityCheckpointRuntime.ResolveLinked<Door>(net, exitId) != null ? exitId : 0L;
		long validScanner = SecurityCheckpointRuntime.ResolveLinked<SecurityScanner>(net, scannerId) != null ? scannerId : 0L;
		SecurityCheckpointNetwork.SanitiseLinks(validEntry, validExit, validScanner, out validEntry, out validExit, out validScanner);

		board.ApplyLinks(validEntry, validExit, validScanner);
		EntryDoorId = validEntry;
		ExitDoorId = validExit;
		ScannerId = validScanner;
		this.BroadcastToClients();
	}
}

/// <summary>Client-to-server request for a Security officer to override and open a checkpoint Exit door.</summary>
public sealed class SecurityCheckpointOverrideMessage : INetworkMessage {
	/// <summary>Reference ID of the checkpoint Exit <see cref="Door"/>.</summary>
	public long DoorId { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) => writer.WriteInt64(DoorId);

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) => DoorId = reader.ReadInt64();

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || DoorId <= 0L) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(DoorId, out Door door)
			|| !HeldItemValidation.TryValidateSenderInRange(clientId, door.Position, SecurityScannerNetwork.MaxConsoleInteractDistanceMeters, out Human sender)
			|| HandcuffManager.IsCuffed(sender)) {
			return;
		}
		SecurityCheckpointRegistry.TriggerExitOverrideServer(door, sender);
	}
}

/// <summary>Networking helper for <see cref="SecurityCheckpointCircuitboard"/> link updates and exit overrides.</summary>
internal static class SecurityCheckpointNetwork {
	/// <summary>Sanitises link IDs, ensuring negative values become <c>0</c> and Entry/Exit doors never alias.</summary>
	public static void SanitiseLinks(long entryId, long exitId, long scannerId, out long sanitisedEntry, out long sanitisedExit, out long sanitisedScanner) {
		sanitisedEntry = entryId > 0L ? entryId : 0L;
		sanitisedExit = exitId > 0L && exitId != sanitisedEntry ? exitId : 0L;
		sanitisedScanner = scannerId > 0L ? scannerId : 0L;
	}

	/// <summary>
	/// Applies updated checkpoint device links locally on the host (and broadcasts to all clients),
	/// or sends a link update request from a multiplayer client to the host.
	/// </summary>
	public static void RequestSetLinks(SecurityCheckpointCircuitboard board, long entryId, long exitId, long scannerId) {
		if (!board.IsAlive()) {
			return;
		}

		SanitiseLinks(entryId, exitId, scannerId, out long sanitisedEntry, out long sanitisedExit, out long sanitisedScanner);

		if (GameManager.RunSimulation) {
			board.ApplyLinks(sanitisedEntry, sanitisedExit, sanitisedScanner);
		} else if (!NetworkManager.IsClient) {
			return;
		}

		new SecurityCheckpointLinksMessage {
			BoardId = board.ReferenceId,
			EntryDoorId = sanitisedEntry,
			ExitDoorId = sanitisedExit,
			ScannerId = sanitisedScanner
		}.SendToPeers();
	}

	/// <summary>
	/// Requests a temporary Security Override to open a checkpoint's Exit door from the outside.
	/// Returns <c>null</c> on success or <c>"DENIED"</c> when <paramref name="actor"/> lacks clearance.
	/// </summary>
	public static string RequestExitOverride(Door exitDoor, Human actor) {
		if (!exitDoor.IsAlive() || !SecurityCheckpointRegistry.CanSecurityOverrideExit(exitDoor, actor)) {
			return "DENIED";
		}
		if (GameManager.RunSimulation) {
			SecurityCheckpointRegistry.TriggerExitOverrideServer(exitDoor, actor);
			return null;
		}
		if (NetworkManager.IsClient) {
			new SecurityCheckpointOverrideMessage { DoorId = exitDoor.ReferenceId }.SendToHost();
			return null;
		}
		return "DENIED";
	}
}
