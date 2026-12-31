// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using AuthorisedPersonnel.Items;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using UnityEngine;

namespace AuthorisedPersonnel.Networking;

/// <summary>Client-to-server request to fire a <see cref="Taser"/>.</summary>
public sealed class TaserFireRequestMessage : INetworkMessage {
	/// <summary>Reference ID of the taser being fired.</summary>
	public long TaserId { get; set; }

	/// <summary>World-space muzzle origin.</summary>
	public Vector3 Origin { get; set; }

	/// <summary>Normalised world-space aim direction.</summary>
	public Vector3 Direction { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(TaserId);
		writer.WriteVector3(Origin);
		writer.WriteVector3(Direction);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		TaserId = reader.ReadInt64();
		Origin = reader.ReadVector3();
		Direction = reader.ReadVector3();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || TaserId <= 0) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(TaserId, out Taser taser)) {
			return;
		}
		if (HeldItemValidation.TryValidateAim(clientId, taser, Origin, Direction, taser.MuzzleInWorld(), out Vector3 origin, out Vector3 dir)) {
			taser.ExecuteFireServer(origin, dir);
		}
	}
}

/// <summary>Server-to-client broadcast of a <see cref="Taser"/> discharge, electric arc endpoints, and updated state.</summary>
public sealed class TaserFireBroadcastMessage : INetworkMessage {
	/// <summary>Reference ID of the taser that discharged.</summary>
	public long TaserId { get; set; }

	/// <summary>World-space muzzle origin.</summary>
	public Vector3 Origin { get; set; }

	/// <summary>World-space probe impact point.</summary>
	public Vector3 HitPoint { get; set; }

	/// <summary>Remaining shots on the loaded cartridge.</summary>
	public int ShotsRemaining { get; set; }

	/// <summary>Updated capacitor charge fraction (<c>0..1</c>).</summary>
	public float CapacitorCharge { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(TaserId);
		writer.WriteVector3(Origin);
		writer.WriteVector3(HitPoint);
		writer.WriteInt32(ShotsRemaining);
		writer.WriteSingle(CapacitorCharge);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		TaserId = reader.ReadInt64();
		Origin = reader.ReadVector3();
		HitPoint = reader.ReadVector3();
		ShotsRemaining = reader.ReadInt32();
		CapacitorCharge = reader.ReadSingle();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (GameManager.RunSimulation || TaserId <= 0) {
			return;
		}
		if (ThingLifetime.TryFindAlive(TaserId, out Taser taser)) {
			taser.ApplySyncedFire(Origin, HitPoint, ShotsRemaining, CapacitorCharge);
		}
	}
}

/// <summary>Networking helper for <see cref="Taser"/> fire requests and discharge broadcasts.</summary>
internal static class TaserNetwork {
	/// <summary>Sends a client fire request to the simulation host.</summary>
	public static void SendFireRequest(Taser taser, Vector3 origin, Vector3 direction) {
		if (!NetworkManager.IsClient || !taser.IsAlive()) {
			return;
		}
		new TaserFireRequestMessage {
			TaserId = taser.ReferenceId,
			Origin = origin,
			Direction = direction
		}.SendToHost();
	}

	/// <summary>Broadcasts a taser discharge and updated probe/capacitor state to all multiplayer clients.</summary>
	public static void BroadcastFireResult(Taser taser, Vector3 origin, Vector3 hitPoint, int shotsRemaining, float capacitorCharge) {
		if (!taser.IsAlive()) {
			return;
		}
		new TaserFireBroadcastMessage {
			TaserId = taser.ReferenceId,
			Origin = origin,
			HitPoint = hitPoint,
			ShotsRemaining = shotsRemaining,
			CapacitorCharge = capacitorCharge
		}.BroadcastToClients();
	}
}
