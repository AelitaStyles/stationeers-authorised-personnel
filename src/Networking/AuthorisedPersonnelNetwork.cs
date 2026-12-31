// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Items;
using AuthorisedPersonnel.Printer;
using AuthorisedPersonnel.Restraints;
using AuthorisedPersonnel.Trading;
using LaunchPadBooster;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace AuthorisedPersonnel.Networking;

/// <summary>
/// Multiplayer networking facade for AuthorisedPersonnel via <see cref="LaunchPadBooster"/>.
/// </summary>
internal static class AuthorisedPersonnelNetwork {
	/// <summary>Registers required networking, Major.Minor validation, join validation/sync, and custom messages.</summary>
	public static void Register(Mod mod) => AuthorisedPersonnelNetworkRegistrar.Register(mod);

	/// <summary>
	/// Requests or applies a dual-code <see cref="DeviceAccessRule"/> on <paramref name="target"/>.
	/// On server/singleplayer, validates admin permission against <paramref name="actor"/> and broadcasts.
	/// On multiplayer client, sends a request to the host for authoritative validation.
	/// </summary>
	public static bool RequestSetDeviceRule(Thing target, Human actor, DeviceAccessRule rule) {
		if (!DeviceLockRegistry.SupportsMkIIRule(target)) {
			return false;
		}

		if (GameManager.RunSimulation) {
			if (actor.IsAlive() && !DeviceLockRegistry.CanAdminister(target, actor)) {
				return false;
			}
			DeviceLockRegistry.SetRuleInternal(target.ReferenceId, rule);
		} else if (!NetworkManager.IsClient) {
			return false;
		}

		new SetDeviceRuleMessage {
			ThingId = target.ReferenceId,
			AdminMask = rule.AdminMask.Pattern,
			UserMask = rule.UserMask.Pattern
		}.SendToPeers();
		return true;
	}

	/// <summary>Requests or applies a <see cref="SecurityPrinterCardConfig"/> on a Security Printer.</summary>
	public static void RequestSetPrinterConfig(SecurityPrinter printer, SecurityPrinterCardConfig config, Human actor = null) {
		if (!printer.IsAlive()) {
			return;
		}

		if (!config.Code.IsValid) {
			config.Code = SecurityPrinterCardConfig.Default.Code;
		}
		config.ExpiryDay = Math.Max(0, config.ExpiryDay);

		if (GameManager.RunSimulation) {
			if (actor.IsAlive() && DeviceLockRegistry.HasMkIILock(printer) && !DeviceLockRegistry.CanOperate(printer, actor)) {
				return;
			}
			SecurityPrinterConfigStore.SetInternal(printer.ReferenceId, config);
		} else if (!NetworkManager.IsClient) {
			return;
		}
		new SetPrinterConfigMessage {
			PrinterId = printer.ReferenceId,
			Code = config.Code.Value,
			ExpiryDay = config.ExpiryDay,
			AutoIncrement = config.AutoIncrementBadge
		}.SendToPeers();
	}

	/// <summary>Broadcasts a Security Printer's current configuration from server to all clients.</summary>
	public static void BroadcastPrinterConfig(long printerId, SecurityPrinterCardConfig config) {
		if (printerId <= 0) {
			return;
		}
		new SetPrinterConfigMessage {
			PrinterId = printerId,
			Code = config.Code.IsValid ? config.Code.Value : SecurityPrinterCardConfig.Default.Code.Value,
			ExpiryDay = Math.Max(0, config.ExpiryDay),
			AutoIncrement = config.AutoIncrementBadge
		}.BroadcastToClients();
	}

	/// <summary>Broadcasts updated MkII card metadata from server to all clients.</summary>
	public static void BroadcastCardData(AccessCardMkII card) {
		if (!card.IsAlive()) {
			return;
		}
		new SyncCardDataMessage {
			CardId = card.ReferenceId,
			Code = card.CardCode.Value,
			ExpiryDay = card.ExpiryDay
		}.BroadcastToClients();
	}

	/// <summary>Broadcasts updated Cracking Cartridge cloned memory from server to all clients.</summary>
	public static void BroadcastCartridgeMemory(CrackingCartridge cartridge) {
		if (!cartridge.IsAlive()) {
			return;
		}
		new SyncCartridgeMemoryMessage {
			CartridgeId = cartridge.ReferenceId,
			ClonedCodeValue = cartridge.ClonedCode.IsValid ? cartridge.ClonedCode.Value : -1
		}.BroadcastToClients();
	}

	/// <summary>Sends a Cracking Cartridge clone/write action to the host (or executes locally).</summary>
	public static void RequestCrackingAction(CrackingCartridge cartridge, CrackingActionKind action) {
		if (!cartridge.IsAlive()) {
			return;
		}

		if (GameManager.RunSimulation) {
			cartridge.ExecuteActionAuthoritative(action);
			return;
		}

		if (NetworkManager.IsClient) {
			new CrackingActionMessage {
				CartridgeId = cartridge.ReferenceId,
				Action = (byte)action
			}.SendToHost();
		}
	}

	/// <summary>Sends an edge-triggered probe target update from a multiplayer client to the host.</summary>
	public static void SendProbeTarget(long cartridgeId, long targetThingId) {
		if (!NetworkManager.IsClient || GameManager.RunSimulation || cartridgeId <= 0) {
			return;
		}
		new SetProbeTargetMessage {
			CartridgeId = cartridgeId,
			TargetThingId = targetThingId > 0 ? targetThingId : 0
		}.SendToHost();
	}
}

/// <summary>Registers LaunchPadBooster networking serializers, validators, messages, and RPCs.</summary>
internal static class AuthorisedPersonnelNetworkRegistrar {
	public static void Register(Mod mod) {
		mod.Networking.Required = true;
		mod.Networking.VersionValidator = VersionValidators.SameMinor(mod);
		mod.Networking.JoinValidator = new AuthorisedPersonnelJoinValidator();
		mod.Networking.JoinPrefixSerializer = new AuthorisedPersonnelJoinPrefixSerializer();
		mod.Networking.JoinSuffixSerializer = new AuthorisedPersonnelJoinSuffixSerializer();
		mod.Networking.RegisterMessage<SetDeviceRuleMessage>();
		mod.Networking.RegisterMessage<SetPrinterConfigMessage>();
		mod.Networking.RegisterMessage<SyncCardDataMessage>();
		mod.Networking.RegisterMessage<SyncCartridgeMemoryMessage>();
		mod.Networking.RegisterMessage<CrackingActionMessage>();
		mod.Networking.RegisterMessage<SetProbeTargetMessage>();
		mod.Networking.RegisterMessage<TaserFireRequestMessage>();
		mod.Networking.RegisterMessage<TaserFireBroadcastMessage>();
		mod.Networking.RegisterMessage<PistolFireRequestMessage>();
		mod.Networking.RegisterMessage<PistolFireBroadcastMessage>();
		mod.Networking.RegisterMessage<SecurityScannerStateMessage>();
		mod.Networking.RegisterMessage<SecurityScannerCommandMessage>();
		mod.Networking.RegisterMessage<SecurityScannerFilterMessage>();
		mod.Networking.RegisterMessage<SecurityCheckpointLinksMessage>();
		mod.Networking.RegisterMessage<SecurityCheckpointOverrideMessage>();
		mod.Networking.RegisterMessage<ContrabandFirmwareUnlockMessage>();
		mod.Networking.RegisterMessage<AutolatheFirmwareFlashMessage>();
		mod.Networking.RegisterMessage<HandcuffStateMessage>();
		mod.Networking.RegisterMessage<HandcuffActionMessage>();
		mod.Networking.RegisterMessage<HandcuffFriskProgressMessage>();
		mod.Networking.RegisterRPC<HandcuffFriskRequestRpc>();
		mod.Networking.RegisterRPC<HandcuffFriskItemActionRpc>();
	}
}

/// <summary>
/// Validates prefab-gating firmware progression config flags during the multiplayer handshake so
/// mismatched clients receive a clear native rejection prompt before loading the world.
/// </summary>
internal sealed class AuthorisedPersonnelJoinValidator : IJoinValidator {
	/// <inheritdoc />
	public void SerializeJoinValidate(RocketBinaryWriter writer) {
		writer.WriteBoolean(AuthorisedPersonnelConfig.RestrictSecurityPrinterToFirmware);
		writer.WriteBoolean(AuthorisedPersonnelConfig.RestrictMusicMachinesToContraband);
	}

	/// <inheritdoc />
	public bool ProcessJoinValidate(RocketBinaryReader reader, out string error) {
		bool clientPrinter = reader.ReadBoolean();
		bool clientMusic = reader.ReadBoolean();
		bool hostPrinter = AuthorisedPersonnelConfig.RestrictSecurityPrinterToFirmware;
		bool hostMusic = AuthorisedPersonnelConfig.RestrictMusicMachinesToContraband;

		if (clientPrinter != hostPrinter || clientMusic != hostMusic) {
			error = "Authorised Personnel config mismatch: "
				+ $"RestrictSecurityPrinterToFirmware (host: {hostPrinter}, yours: {clientPrinter}), "
				+ $"RestrictMusicMachinesToContraband (host: {hostMusic}, yours: {clientMusic}). "
				+ "Update your config and restart to match the server.";
			return false;
		}
		error = null;
		return true;
	}
}

/// <summary>Syncs host-authoritative policy overrides before world <see cref="Thing"/>s spawn.</summary>
internal sealed class AuthorisedPersonnelJoinPrefixSerializer : IJoinPrefixSerializer {
	/// <inheritdoc />
	public void SerializeJoinPrefix(RocketBinaryWriter writer) =>
		AuthorisedPersonnelConfig.SerializeServerPolicy(writer);

	/// <inheritdoc />
	public void DeserializeJoinPrefix(RocketBinaryReader reader) =>
		AuthorisedPersonnelConfig.DeserializeServerPolicy(reader);
}

/// <summary>Syncs per-Thing device locks, printer configs, firmware states, and handcuffs after world <see cref="Thing"/>s spawn.</summary>
internal sealed class AuthorisedPersonnelJoinSuffixSerializer : IJoinSuffixSerializer {
	/// <inheritdoc />
	public void SerializeJoinSuffix(RocketBinaryWriter writer) {
		DeviceLockRegistry.Store.SerializeJoinSnapshot(writer);
		SecurityPrinterConfigStore.Store.SerializeJoinSnapshot(writer);
		ContrabandMusicFirmware.SerializeJoinSnapshot(writer);
		AutolatheSecurityFirmware.SerializeJoinSnapshot(writer);
		HandcuffManager.SerializeJoinSnapshot(writer);
	}

	/// <inheritdoc />
	public void DeserializeJoinSuffix(RocketBinaryReader reader) {
		DeviceLockRegistry.Store.DeserializeJoinSnapshot(reader);
		SecurityPrinterConfigStore.Store.DeserializeJoinSnapshot(reader);
		ContrabandMusicFirmware.DeserializeJoinSnapshot(reader);
		AutolatheSecurityFirmware.DeserializeJoinSnapshot(reader);
		HandcuffManager.DeserializeJoinSnapshot(reader);
	}
}
