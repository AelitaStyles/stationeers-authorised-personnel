// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Networking;
using AuthorisedPersonnel.Items;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using UnityEngine;

namespace AuthorisedPersonnel.Networking;

/// <summary>Client-to-server request to fire a <see cref="SecurityPistol"/>.</summary>
public sealed class PistolFireRequestMessage : INetworkMessage {
	/// <summary>Reference ID of the pistol being fired.</summary>
	public long PistolId { get; set; }

	/// <summary>World-space muzzle origin.</summary>
	public Vector3 Origin { get; set; }

	/// <summary>Normalised world-space aim direction.</summary>
	public Vector3 Direction { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(PistolId);
		writer.WriteVector3(Origin);
		writer.WriteVector3(Direction);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		PistolId = reader.ReadInt64();
		Origin = reader.ReadVector3();
		Direction = reader.ReadVector3();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || PistolId <= 0) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(PistolId, out SecurityPistol pistol)) {
			return;
		}
		if (HeldItemValidation.TryValidateAim(clientId, pistol, Origin, Direction, pistol.MuzzleInWorld(), out Vector3 origin, out Vector3 dir)) {
			pistol.ExecuteFireServer(origin, dir);
		}
	}
}

/// <summary>Server-to-client broadcast of a <see cref="SecurityPistol"/> ballistic trace, impact kinds, and remaining rounds.</summary>
public sealed class PistolFireBroadcastMessage : INetworkMessage {
	/// <summary>Reference ID of the pistol that fired.</summary>
	public long PistolId { get; set; }

	/// <summary>Remaining rounds in the loaded magazine.</summary>
	public int RoundsRemaining { get; set; }

	/// <summary>Ordered world-space trajectory points (muzzle + each impact/bounce).</summary>
	public Vector3[] TracePoints { get; set; } = Array.Empty<Vector3>();

	/// <summary>Impact kind for each trajectory segment.</summary>
	public byte[] ImpactKinds { get; set; } = Array.Empty<byte>();

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(PistolId);
		writer.WriteInt32(RoundsRemaining);
		BinaryIoHelper.WriteBoundedList(writer, TracePoints, 16, static (w, p) => w.WriteVector3(p));
		BinaryIoHelper.WriteBoundedList(writer, ImpactKinds, 16, static (w, b) => w.WriteByte(b));
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		PistolId = reader.ReadInt64();
		RoundsRemaining = reader.ReadInt32();
		TracePoints = BinaryIoHelper.ReadBoundedList(reader, 16, static r => r.ReadVector3()).ToArray();
		ImpactKinds = BinaryIoHelper.ReadBoundedList(reader, 16, static r => r.ReadByte()).ToArray();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (GameManager.RunSimulation || PistolId <= 0) {
			return;
		}
		if (ThingLifetime.TryFindAlive(PistolId, out SecurityPistol pistol)) {
			pistol.ApplySyncedFire(TracePoints, ImpactKinds, RoundsRemaining);
		}
	}
}

/// <summary>Networking helper for <see cref="SecurityPistol"/> fire requests and ballistic broadcasts.</summary>
internal static class PistolNetwork {
	/// <summary>Sends a client fire request to the simulation host.</summary>
	public static void SendFireRequest(SecurityPistol pistol, Vector3 origin, Vector3 direction) {
		if (!NetworkManager.IsClient || !pistol.IsAlive()) {
			return;
		}
		new PistolFireRequestMessage {
			PistolId = pistol.ReferenceId,
			Origin = origin,
			Direction = direction
		}.SendToHost();
	}

	/// <summary>Broadcasts a pistol shot's ballistic trace and updated round count to all multiplayer clients.</summary>
	public static void BroadcastFireResult(SecurityPistol pistol, Vector3[] tracePoints, byte[] impactKinds, int roundsRemaining) {
		if (!pistol.IsAlive()) {
			return;
		}
		new PistolFireBroadcastMessage {
			PistolId = pistol.ReferenceId,
			RoundsRemaining = roundsRemaining,
			TracePoints = tracePoints ?? Array.Empty<Vector3>(),
			ImpactKinds = impactKinds ?? Array.Empty<byte>()
		}.BroadcastToClients();
	}
}
