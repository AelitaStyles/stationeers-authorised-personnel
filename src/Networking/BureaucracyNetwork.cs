// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Bureaucracy.Access;
using Bureaucracy.Items;
using Bureaucracy.Printer;
using LaunchPadBooster;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace Bureaucracy.Networking;

/// <summary>
/// Multiplayer networking facade for Bureaucracy via <see cref="LaunchPadBooster"/>.
/// </summary>
internal static class BureaucracyNetwork {
	/// <summary>Registers required networking, Major.Minor validation, join-prefix sync, and custom messages.</summary>
	public static void Register(Mod mod) {
		mod.Networking.Required = true;
		mod.Networking.VersionValidator = VersionValidators.SameMinor(mod);
		mod.Networking.JoinPrefixSerializer = new BureaucracyJoinPrefixSerializer();
		mod.Networking.RegisterMessage<SetDeviceRuleMessage>();
		mod.Networking.RegisterMessage<SetPrinterConfigMessage>();
		mod.Networking.RegisterMessage<SyncCardDataMessage>();
		mod.Networking.RegisterMessage<SyncCartridgeMemoryMessage>();
		mod.Networking.RegisterMessage<CrackingActionMessage>();
	}

	/// <summary>
	/// Requests or applies a dual-code <see cref="DeviceAccessRule"/> on <paramref name="target"/>.
	/// On server/singleplayer, validates admin permission against <paramref name="actor"/> and broadcasts.
	/// On multiplayer client, sends a request to the host for authoritative validation.
	/// </summary>
	public static bool RequestSetDeviceRule(Thing target, Human actor, DeviceAccessRule rule) {
		if (!target.IsAlive() || !target.HasAccessState) {
			return false;
		}

		if (GameManager.RunSimulation) {
			if (actor.IsAlive() && !DeviceLockRegistry.CanAdminister(target, actor)) {
				return false;
			}
			DeviceLockRegistry.SetRuleInternal(target.ReferenceId, rule);
			new SetDeviceRuleMessage {
				ThingId = target.ReferenceId,
				AdminMask = rule.AdminMask.Pattern,
				UserMask = rule.UserMask.Pattern
			}.SendToPeers();
			return true;
		}

		if (NetworkManager.IsClient) {
			new SetDeviceRuleMessage {
				ThingId = target.ReferenceId,
				AdminMask = rule.AdminMask.Pattern,
				UserMask = rule.UserMask.Pattern
			}.SendToPeers();
			return true;
		}

		return false;
	}

	/// <summary>Requests or applies a <see cref="SecurityPrinterCardConfig"/> on a Security Printer.</summary>
	public static void RequestSetPrinterConfig(SecurityPrinter printer, SecurityPrinterCardConfig config, Human actor = null) {
		if (!printer.IsAlive()) {
			return;
		}

		config.ExpiryDay = Math.Max(0, config.ExpiryDay);

		if (GameManager.RunSimulation) {
			if (actor.IsAlive() && DeviceLockRegistry.HasMkIILock(printer) && !DeviceLockRegistry.CanOperate(printer, actor)) {
				return;
			}
			SecurityPrinterConfigStore.SetInternal(printer.ReferenceId, config);
		}
		new SetPrinterConfigMessage {
			PrinterId = printer.ReferenceId,
			Code = config.Code.Value,
			ExpiryDay = config.ExpiryDay,
			AutoIncrement = config.AutoIncrementBadge
		}.SendToPeers();
	}

	/// <summary>Broadcasts updated MkII card metadata from server to all clients.</summary>
	public static void BroadcastCardData(AccessCardMkII card) {
		if (!NetworkManager.IsServer || !card.IsAlive()) {
			return;
		}
		new SyncCardDataMessage {
			CardId = card.ReferenceId,
			Code = card.CardCode.Value,
			ExpiryDay = card.ExpiryDay
		}.SendAll(-1);
	}

	/// <summary>Broadcasts updated Cracking Cartridge cloned memory from server to all clients.</summary>
	public static void BroadcastCartridgeMemory(CrackingCartridge cartridge) {
		if (!NetworkManager.IsServer || !cartridge.IsAlive()) {
			return;
		}
		new SyncCartridgeMemoryMessage {
			CartridgeId = cartridge.ReferenceId,
			ClonedCodeValue = cartridge.ClonedCode.IsValid ? cartridge.ClonedCode.Value : -1
		}.SendAll(-1);
	}

	/// <summary>Sends a Cracking Cartridge clone/write action to the host (or executes locally).</summary>
	public static void RequestCrackingAction(CrackingCartridge cartridge, CrackingActionKind action, int codeOverride = -1) {
		if (!cartridge.IsAlive()) {
			return;
		}

		if (GameManager.RunSimulation) {
			cartridge.ExecuteActionAuthoritative(action, codeOverride);
			return;
		}

		if (NetworkManager.IsClient) {
			new CrackingActionMessage {
				CartridgeId = cartridge.ReferenceId,
				Action = (byte)action,
				CodeOverride = codeOverride
			}.SendToHost();
		}
	}

	/// <summary>Syncs all active device locks and Security Printer configs to joining clients.</summary>
	private sealed class BureaucracyJoinPrefixSerializer : IJoinPrefixSerializer {
		/// <inheritdoc />
		public void SerializeJoinPrefix(RocketBinaryWriter writer) {
			List<KeyValuePair<long, DeviceAccessRule>> locks = DeviceLockRegistry.Snapshot();
			writer.WriteInt32(locks.Count);
			foreach (KeyValuePair<long, DeviceAccessRule> kvp in locks) {
				writer.WriteInt64(kvp.Key);
				writer.WriteString(kvp.Value.AdminMask.Pattern ?? string.Empty);
				writer.WriteString(kvp.Value.UserMask.Pattern ?? string.Empty);
			}

			List<KeyValuePair<long, SecurityPrinterCardConfig>> printers = SecurityPrinterConfigStore.Snapshot();
			writer.WriteInt32(printers.Count);
			foreach (KeyValuePair<long, SecurityPrinterCardConfig> kvp in printers) {
				writer.WriteInt64(kvp.Key);
				writer.WriteInt32(kvp.Value.Code.Value);
				writer.WriteInt32(kvp.Value.ExpiryDay);
				writer.WriteBoolean(kvp.Value.AutoIncrementBadge);
			}
		}

		/// <inheritdoc />
		public void DeserializeJoinPrefix(RocketBinaryReader reader) {
			DeviceLockRegistry.Reset();
			SecurityPrinterConfigStore.Reset();

			int lockCount = reader.ReadInt32();
			for (int i = 0; i < lockCount; i++) {
				long id = reader.ReadInt64();
				string adminStr = reader.ReadString();
				string userStr = reader.ReadString();
				AccessMask.TryParse(adminStr, out AccessMask admin);
				AccessMask.TryParse(userStr, out AccessMask user);
				DeviceLockRegistry.SetRuleInternal(id, new DeviceAccessRule(admin, user));
			}

			int printerCount = reader.ReadInt32();
			for (int i = 0; i < printerCount; i++) {
				long id = reader.ReadInt64();
				int code = reader.ReadInt32();
				int expiry = reader.ReadInt32();
				bool autoInc = reader.ReadBoolean();
				SecurityPrinterConfigStore.SetInternal(id, new SecurityPrinterCardConfig {
					Code = new AccessCode(code),
					ExpiryDay = expiry,
					AutoIncrementBadge = autoInc
				});
			}
		}
	}
}

/// <summary>Network message for setting or clearing a device's dual-code MkII lock.</summary>
public sealed class SetDeviceRuleMessage : INetworkMessage {
	/// <summary>Reference ID of the locked device.</summary>
	public long ThingId;
	/// <summary>Admin wildcard mask pattern.</summary>
	public string AdminMask = string.Empty;
	/// <summary>User wildcard mask pattern.</summary>
	public string UserMask = string.Empty;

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
	public void Process(long hostId) {
		if (ThingId <= 0) {
			return;
		}
		if (!AccessMask.TryParse(AdminMask, out AccessMask admin) || !AccessMask.TryParse(UserMask, out AccessMask user)) {
			return;
		}

		DeviceAccessRule rule = new(admin, user);

		if (NetworkManager.IsServer) {
			Thing target = Thing.Find(ThingId);
			Human sender = Client.Find(hostId)?.RegisteredHuman;
			if (!target.IsAlive() || !target.HasAccessState || !sender.IsAlive()) {
				return;
			}
			if (!DeviceLockRegistry.CanAdminister(target, sender)) {
				return;
			}
			DeviceLockRegistry.SetRuleInternal(ThingId, rule);
			this.SendAll(-1);
			return;
		}

		DeviceLockRegistry.SetRuleInternal(ThingId, rule);
	}
}

/// <summary>Network message for syncing Security Printer MkII card settings.</summary>
public sealed class SetPrinterConfigMessage : INetworkMessage {
	/// <summary>Reference ID of the Security Printer.</summary>
	public long PrinterId;
	/// <summary>Six-digit MkII access code to stamp on printed cards.</summary>
	public int Code;
	/// <summary>Optional in-game expiry day (<c>0</c> = permanent).</summary>
	public int ExpiryDay;
	/// <summary>Whether to auto-increment the badge number after each print.</summary>
	public bool AutoIncrement;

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
	public void Process(long hostId) {
		if (PrinterId <= 0) {
			return;
		}

		SecurityPrinterCardConfig config = new() {
			Code = new AccessCode(Code),
			ExpiryDay = Math.Max(0, ExpiryDay),
			AutoIncrementBadge = AutoIncrement
		};

		if (NetworkManager.IsServer) {
			Thing target = Thing.Find(PrinterId);
			Human sender = Client.Find(hostId)?.RegisteredHuman;
			if (target is not SecurityPrinter || !target.IsAlive() || !sender.IsAlive()) {
				return;
			}
			if (DeviceLockRegistry.HasMkIILock(target) && !DeviceLockRegistry.CanOperate(target, sender)) {
				return;
			}
			SecurityPrinterConfigStore.SetInternal(PrinterId, config);
			this.SendAll(-1);
			return;
		}

		SecurityPrinterConfigStore.SetInternal(PrinterId, config);
	}
}

/// <summary>Server-to-client sync message for updated MkII Access Card code and expiry.</summary>
public sealed class SyncCardDataMessage : INetworkMessage {
	/// <summary>Reference ID of the MkII Access Card.</summary>
	public long CardId;
	/// <summary>Packed six-digit MkII code value.</summary>
	public int Code;
	/// <summary>Optional in-game expiry day (<c>0</c> = permanent).</summary>
	public int ExpiryDay;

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
	public void Process(long hostId) {
		if (NetworkManager.IsServer || CardId <= 0) {
			return;
		}
		if (Thing.Find(CardId) is AccessCardMkII card && card.IsAlive()) {
			card.ApplySyncedData(new AccessCode(Code), ExpiryDay);
		}
	}
}

/// <summary>Server-to-client sync message for a <see cref="CrackingCartridge"/>'s cloned code memory.</summary>
public sealed class SyncCartridgeMemoryMessage : INetworkMessage {
	/// <summary>Reference ID of the Cracking Cartridge.</summary>
	public long CartridgeId;
	/// <summary>Packed cloned six-digit code, or <c>-1</c> if empty.</summary>
	public int ClonedCodeValue = -1;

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
	public void Process(long hostId) {
		if (NetworkManager.IsServer || CartridgeId <= 0) {
			return;
		}
		if (Thing.Find(CartridgeId) is CrackingCartridge cartridge && cartridge.IsAlive()) {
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
	public long CartridgeId;
	/// <summary>Encoded <see cref="CrackingActionKind"/> byte.</summary>
	public byte Action;
	/// <summary>Optional cracked code discovered client-side (<c>-1</c> to use server memory).</summary>
	public int CodeOverride = -1;

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(CartridgeId);
		writer.WriteByte(Action);
		writer.WriteInt32(CodeOverride);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		CartridgeId = reader.ReadInt64();
		Action = reader.ReadByte();
		CodeOverride = reader.ReadInt32();
	}

	/// <inheritdoc />
	public void Process(long hostId) {
		if (!NetworkManager.IsServer || CartridgeId <= 0) {
			return;
		}
		if (Thing.Find(CartridgeId) is not CrackingCartridge cartridge || !cartridge.IsAlive()) {
			return;
		}
		Human sender = Client.Find(hostId)?.RegisteredHuman;
		if (!sender.IsAlive() || cartridge.Tablet?.RootParentHuman != sender) {
			return;
		}
		cartridge.ExecuteActionAuthoritative((CrackingActionKind)Action, CodeOverride);
	}
}
