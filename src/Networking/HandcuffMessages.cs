// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Items;
using AuthorisedPersonnel.Restraints;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using UnityEngine;

namespace AuthorisedPersonnel.Networking;

/// <summary>Client-to-server handcuff action types.</summary>
internal enum HandcuffActionKind : byte {
	/// <summary>Apply held handcuffs to another player.</summary>
	Cuff = 0,
	/// <summary>Debug self-cuff action.</summary>
	SelfCuff = 1,
	/// <summary>Toggle escort hold on a cuffed player.</summary>
	ToggleEscort = 2,
	/// <summary>Remove cuffs from another player.</summary>
	Uncuff = 3,
	/// <summary>Slip free from cuffs after the escape timer elapses.</summary>
	SlipFree = 4
}

/// <summary>Server-to-client state broadcast for a handcuffed <see cref="Human"/>.</summary>
public sealed class HandcuffStateMessage : INetworkMessage {
	/// <summary>Reference ID of the restrained human.</summary>
	public long TargetHumanId { get; set; }

	/// <summary><c>true</c> while restrained; <c>false</c> when released.</summary>
	public bool IsCuffed { get; set; }

	/// <summary>Reference ID of the escorting human, or <c>0</c>.</summary>
	public long EscortHumanId { get; set; }

	/// <summary>Remaining seconds until the restrained player can slip free.</summary>
	public float SecondsUntilEscape { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(TargetHumanId);
		writer.WriteBoolean(IsCuffed);
		writer.WriteInt64(EscortHumanId);
		writer.WriteSingle(SecondsUntilEscape);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		TargetHumanId = reader.ReadInt64();
		IsCuffed = reader.ReadBoolean();
		EscortHumanId = reader.ReadInt64();
		SecondsUntilEscape = reader.ReadSingle();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer) {
			HandcuffManager.ApplySyncedState(TargetHumanId, IsCuffed, EscortHumanId, SecondsUntilEscape);
		}
	}

	/// <summary>Broadcasts a restraint state update from the simulation host to all multiplayer clients.</summary>
	public static void Broadcast(long targetId, bool isCuffed, long escortId, float secondsUntilEscape) {
		new HandcuffStateMessage {
			TargetHumanId = targetId,
			IsCuffed = isCuffed,
			EscortHumanId = escortId,
			SecondsUntilEscape = secondsUntilEscape
		}.BroadcastToClients();
	}
}

/// <summary>Client-to-server request to cuff, escort, uncuff, or slip free.</summary>
public sealed class HandcuffActionMessage : INetworkMessage {
	/// <summary>Reference ID of the target human.</summary>
	public long TargetHumanId { get; set; }

	/// <summary>Reference ID of the held <see cref="Handcuffs"/> item when cuffing.</summary>
	public long CuffsItemId { get; set; }

	/// <summary>Action kind (<see cref="HandcuffActionKind"/>).</summary>
	public byte Action { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(TargetHumanId);
		writer.WriteInt64(CuffsItemId);
		writer.WriteByte(Action);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		TargetHumanId = reader.ReadInt64();
		CuffsItemId = reader.ReadInt64();
		Action = reader.ReadByte();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || TargetHumanId <= 0L) {
			return;
		}
		if (!HeldItemValidation.TryResolveAliveSender(clientId, out Human sender)
			|| !ThingLifetime.TryFindAlive(TargetHumanId, out Human target)
			|| target.IsDead) {
			return;
		}
		DispatchOnServer(sender, target);
	}

	/// <summary>Routes a validated client handcuff action request to the matching server handler.</summary>
	private void DispatchOnServer(Human sender, Human target) {
		switch ((HandcuffActionKind)Action) {
			case HandcuffActionKind.Cuff:
				TryCuffOnServer(sender, target, allowSelf: false);
				break;
			case HandcuffActionKind.SelfCuff:
				TrySelfCuffOnServer(sender, target);
				break;
			case HandcuffActionKind.ToggleEscort:
				HandcuffManager.ToggleEscortServer(target, sender);
				break;
			case HandcuffActionKind.Uncuff:
				TryUncuffOnServer(sender, target);
				break;
			case HandcuffActionKind.SlipFree:
				if (sender == target) {
					HandcuffManager.TrySlipFreeServer(target);
				}
				break;
		}
	}

	/// <summary>Executes debug self-cuffing on the server only when explicitly enabled in server config.</summary>
	private void TrySelfCuffOnServer(Human sender, Human target) {
		if (AuthorisedPersonnelConfig.DebugAllowSelfCuff && sender == target) {
			TryCuffOnServer(sender, target, allowSelf: true);
		}
	}

	/// <summary>Validates reach and unrestrained status before removing handcuffs from <paramref name="target"/>.</summary>
	private static void TryUncuffOnServer(Human sender, Human target) {
		if (sender != target && !HandcuffManager.IsCuffed(sender)
			&& Vector3.Distance(sender.Position, target.Position) <= HandcuffManager.MaxApplyDistanceMeters + 0.6f) {
			HandcuffManager.UncuffServer(target);
		}
	}

	/// <summary>Validates range, area-claim rules, and active hand possession of <see cref="Handcuffs"/> before restraining <paramref name="target"/>.</summary>
	private void TryCuffOnServer(Human sender, Human target, bool allowSelf) {
		if ((!allowSelf && sender == target) || HandcuffManager.IsCuffed(sender)) {
			return;
		}
		if (!allowSelf && Vector3.Distance(sender.Position, target.Position) > HandcuffManager.MaxApplyDistanceMeters + 0.6f) {
			return;
		}
		if (!allowSelf && (!AreaClaimRegistry.CanUseWeaponAt(target.Position, sender) || !AreaClaimRegistry.CanUseWeaponAt(sender.Position, sender))) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(CuffsItemId, out Handcuffs cuffs)
			|| !HeldItemValidation.IsHeldInHand(sender, cuffs)) {
			return;
		}
		HandcuffManager.CuffServer(target, cuffs);
	}
}
