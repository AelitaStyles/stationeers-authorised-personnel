// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Items;
using AuthorisedPersonnel.Printer;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using UnityEngine;

namespace AuthorisedPersonnel.Networking;

/// <summary>Network message for setting or clearing a device's dual-code MkII lock.</summary>
public sealed class SetDeviceRuleMessage : INetworkMessage {
	/// <summary>Reference ID of the locked device.</summary>
	public long ThingId { get; set; }

	/// <summary>Admin wildcard mask pattern.</summary>
	public string AdminMask { get; set; } = string.Empty;

	/// <summary>User wildcard mask pattern.</summary>
	public string UserMask { get; set; } = string.Empty;

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(ThingId);
		writer.WriteString(AdminMask ?? string.Empty);
		writer.WriteString(UserMask ?? string.Empty);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		ThingId = reader.ReadInt64();
		AdminMask = reader.ReadString() ?? string.Empty;
		UserMask = reader.ReadString() ?? string.Empty;
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (ThingId <= 0) {
			return;
		}
		if (!AccessMask.TryParse(AdminMask, out AccessMask admin) || !AccessMask.TryParse(UserMask, out AccessMask user)) {
			return;
		}

		DeviceAccessRule rule = new(admin, user);
		if (NetworkManager.IsServer) {
			ProcessOnServer(clientId, admin, user, rule);
			return;
		}

		DeviceLockRegistry.SetRuleInternal(ThingId, rule);
	}

	/// <summary>Validates sender reach and Admin clearance before applying and broadcasting a device MkII rule.</summary>
	private void ProcessOnServer(long clientId, AccessMask admin, AccessMask user, DeviceAccessRule rule) {
		if (!ThingLifetime.TryFindAlive(ThingId, out Thing target)
			|| !DeviceLockRegistry.SupportsMkIIRule(target)
			|| !SecurityScannerNetwork.TryGetValidSender(clientId, out Human sender)) {
			return;
		}
		Vector3 targetPos = target is Circuitboard cb && cb.ParentComputer?.AsThing() is Thing host && host.IsAlive()
			? host.Position
			: target.Position;
		if (Vector3.Distance(sender.Position, targetPos) > SecurityScannerNetwork.MaxConsoleInteractDistanceMeters) {
			return;
		}
		if (!DeviceLockRegistry.CanAdminister(target, sender)) {
			return;
		}

		DeviceLockRegistry.SetRuleInternal(ThingId, rule);
		AdminMask = admin.Pattern ?? string.Empty;
		UserMask = user.Pattern ?? string.Empty;
		this.SendToPeers();
	}
}

/// <summary>Network message for syncing Security Printer MkII card settings.</summary>
public sealed class SetPrinterConfigMessage : INetworkMessage {
	/// <summary>Reference ID of the Security Printer.</summary>
	public long PrinterId { get; set; }

	/// <summary>Six-digit MkII access code to stamp on printed cards.</summary>
	public int Code { get; set; }

	/// <summary>Optional in-game expiry day (<c>0</c> = permanent).</summary>
	public int ExpiryDay { get; set; }

	/// <summary>Whether to auto-increment the badge number after each print.</summary>
	public bool AutoIncrement { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(PrinterId);
		writer.WriteInt32(Code);
		writer.WriteInt32(ExpiryDay);
		writer.WriteBoolean(AutoIncrement);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		PrinterId = reader.ReadInt64();
		Code = reader.ReadInt32();
		ExpiryDay = reader.ReadInt32();
		AutoIncrement = reader.ReadBoolean();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (PrinterId <= 0) {
			return;
		}

		AccessCode parsedCode = new(Code);
		SecurityPrinterCardConfig config = new() {
			Code = parsedCode.IsValid ? parsedCode : SecurityPrinterCardConfig.Default.Code,
			ExpiryDay = Math.Max(0, ExpiryDay),
			AutoIncrementBadge = AutoIncrement
		};

		if (NetworkManager.IsServer) {
			if (!ThingLifetime.TryFindAlive(PrinterId, out SecurityPrinter target)
				|| !SecurityScannerNetwork.TryGetValidSender(clientId, out Human sender)
				|| Vector3.Distance(sender.Position, target.Position) > SecurityScannerNetwork.MaxConsoleInteractDistanceMeters) {
				return;
			}
			if (DeviceLockRegistry.HasMkIILock(target) && !DeviceLockRegistry.CanOperate(target, sender)) {
				return;
			}
			SecurityPrinterConfigStore.SetInternal(PrinterId, config);
			Code = config.Code.Value;
			ExpiryDay = config.ExpiryDay;
			this.SendToPeers();
			return;
		}

		SecurityPrinterConfigStore.SetInternal(PrinterId, config);
	}
}

/// <summary>Server-to-client sync message for updated MkII Access Card code and expiry.</summary>
public sealed class SyncCardDataMessage : INetworkMessage {
	/// <summary>Reference ID of the MkII Access Card.</summary>
	public long CardId { get; set; }

	/// <summary>Packed six-digit MkII code value.</summary>
	public int Code { get; set; }

	/// <summary>Optional in-game expiry day (<c>0</c> = permanent).</summary>
	public int ExpiryDay { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(CardId);
		writer.WriteInt32(Code);
		writer.WriteInt32(ExpiryDay);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		CardId = reader.ReadInt64();
		Code = reader.ReadInt32();
		ExpiryDay = reader.ReadInt32();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (NetworkManager.IsServer || CardId <= 0) {
			return;
		}
		if (ThingLifetime.TryFindAlive(CardId, out AccessCardMkII card)) {
			card.ApplySyncedData(new AccessCode(Code), ExpiryDay);
		}
	}
}

/// <summary>Server-to-client sync message for a <see cref="CrackingCartridge"/>'s cloned code memory.</summary>
public sealed class SyncCartridgeMemoryMessage : INetworkMessage {
	/// <summary>Reference ID of the Cracking Cartridge.</summary>
	public long CartridgeId { get; set; }

	/// <summary>Packed cloned six-digit code, or <c>-1</c> if empty.</summary>
	public int ClonedCodeValue { get; set; } = -1;

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(CartridgeId);
		writer.WriteInt32(ClonedCodeValue);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		CartridgeId = reader.ReadInt64();
		ClonedCodeValue = reader.ReadInt32();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (NetworkManager.IsServer || CartridgeId <= 0) {
			return;
		}
		if (ThingLifetime.TryFindAlive(CartridgeId, out CrackingCartridge cartridge)) {
			cartridge.ApplySyncedMemory(ClonedCodeValue);
		}
	}
}

/// <summary>Cracking Cartridge action kind.</summary>
public enum CrackingActionKind : byte {
	/// <summary>Clone the MkII Access Card held in the player's other hand.</summary>
	CloneFromOtherHand = 1,

	/// <summary>Write the stored code onto a held Cracking Card.</summary>
	WriteToCrackingCard = 2,

	/// <summary>Clear the cartridge's stored code and match state.</summary>
	ClearMemory = 3
}

/// <summary>Client-to-server request to run a Cracking Cartridge clone/write action.</summary>
public sealed class CrackingActionMessage : INetworkMessage {
	/// <summary>Reference ID of the Cracking Cartridge.</summary>
	public long CartridgeId { get; set; }

	/// <summary>Encoded <see cref="CrackingActionKind"/> byte.</summary>
	public byte Action { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(CartridgeId);
		writer.WriteByte(Action);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		CartridgeId = reader.ReadInt64();
		Action = reader.ReadByte();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || CartridgeId <= 0) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(CartridgeId, out CrackingCartridge cartridge)) {
			return;
		}
		if (!SecurityScannerNetwork.TryGetValidSender(clientId, out Human sender)
			|| !cartridge.Tablet.IsAlive()
			|| cartridge.Tablet.RootParentHuman != sender) {
			return;
		}
		cartridge.ExecuteActionAuthoritative((CrackingActionKind)Action);
	}
}

/// <summary>
/// Edge-triggered client-to-server notification updating which MkII-locked device a player's
/// <see cref="CrackingCartridge"/> is currently aimed at, so the server-side IC10 chip can
/// evaluate matches authoritatively without per-attempt network traffic.
/// </summary>
public sealed class SetProbeTargetMessage : INetworkMessage {
	private const float MaxServerProbeDistance = 4.5f;

	/// <summary>Reference ID of the Cracking Cartridge.</summary>
	public long CartridgeId { get; set; }

	/// <summary>Reference ID of the aimed MkII-locked device, or <c>0</c> to clear.</summary>
	public long TargetThingId { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(CartridgeId);
		writer.WriteInt64(TargetThingId);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		CartridgeId = reader.ReadInt64();
		TargetThingId = reader.ReadInt64();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || CartridgeId <= 0) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(CartridgeId, out CrackingCartridge cartridge)) {
			return;
		}
		if (!SecurityScannerNetwork.TryGetValidSender(clientId, out Human sender) || !IsCartridgeHolder(sender, cartridge)) {
			return;
		}

		cartridge.SetAuthoritativeProbeTarget(ResolveValidatedTarget(sender, TargetThingId));
	}

	/// <summary>Returns <c>true</c> when <paramref name="sender"/> currently holds the tablet containing <paramref name="cartridge"/>.</summary>
	private static bool IsCartridgeHolder(Human sender, CrackingCartridge cartridge) =>
		sender.IsAlive() && cartridge.Tablet.IsAlive() && cartridge.Tablet.RootParentHuman == sender;

	/// <summary>Validates that <paramref name="targetId"/> is an in-range, MkII-locked, crackable device.</summary>
	private static long ResolveValidatedTarget(Human sender, long targetId) {
		if (targetId <= 0 || !ThingLifetime.TryFindAlive(targetId, out Thing target)) {
			return 0;
		}
		if (!target.HasAccessState || !DeviceLockRegistry.HasMkIILock(target) || !AreaClaimRegistry.CanCrackThing(target)) {
			return 0;
		}
		return Vector3.Distance(sender.Position, target.Position) <= MaxServerProbeDistance ? targetId : 0;
	}
}

/// <summary>Client-to-server request to apply a melee <see cref="SecurityBaton"/> swing hit against a target player.</summary>
public sealed class BatonStrikeRequestMessage : INetworkMessage {
	private const float StrikeReachPaddingMeters = 0.6f;

	/// <summary>Reference ID of the wielded <see cref="SecurityBaton"/>.</summary>
	public long BatonId { get; set; }

	/// <summary>Reference ID of the struck <see cref="Human"/>.</summary>
	public long TargetHumanId { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(BatonId);
		writer.WriteInt64(TargetHumanId);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		BatonId = reader.ReadInt64();
		TargetHumanId = reader.ReadInt64();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || BatonId <= 0L || TargetHumanId <= 0L) {
			return;
		}
		if (TryValidateStrike(clientId, out SecurityBaton baton, out Human target)) {
			baton.ExecuteStrike(target);
		}
	}

	/// <summary>Validates sender reach, held baton, cooldown, and area-claim weapon rules before executing a melee strike.</summary>
	private bool TryValidateStrike(long clientId, out SecurityBaton baton, out Human target) {
		baton = null;
		target = null;
		if (!SecurityScannerNetwork.TryGetValidSender(clientId, out Human sender)
			|| !ThingLifetime.TryFindAlive(BatonId, out baton)
			|| !ThingLifetime.TryFindAlive(TargetHumanId, out target)) {
			return false;
		}
		if (target == sender || target.IsDead || baton.IsOnCooldown || !IsHeldBySender(baton, sender)) {
			return false;
		}
		return Vector3.Distance(sender.Position, target.Position) <= SecurityBaton.SwingRangeMeters + StrikeReachPaddingMeters
			&& AreaClaimRegistry.CanUseWeaponAt(target.Position, sender)
			&& AreaClaimRegistry.CanUseWeaponAt(sender.Position, sender);
	}

	/// <summary>Returns <c>true</c> when <paramref name="baton"/> is actively held in either of <paramref name="sender"/>'s hands.</summary>
	private static bool IsHeldBySender(SecurityBaton baton, Human sender) =>
		HeldItemValidation.IsHeldInHand(sender, baton);
}

/// <summary>Networking helper for <see cref="SecurityBaton"/> melee swing strike requests.</summary>
internal static class BatonNetwork {
	/// <summary>Sends a client melee <see cref="SecurityBaton"/> swing strike request to the simulation host.</summary>
	public static void SendStrikeRequest(SecurityBaton baton, Human target) {
		if (!NetworkManager.IsClient || GameManager.RunSimulation || !baton.IsAlive() || !target.IsAlive()) {
			return;
		}
		new BatonStrikeRequestMessage {
			BatonId = baton.ReferenceId,
			TargetHumanId = target.ReferenceId
		}.SendToHost();
	}
}
