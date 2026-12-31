// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Networking;
using AuthorisedPersonnel.Claims;
using BepInEx.Configuration;
using Stationeers.ModKit;

namespace AuthorisedPersonnel;

/// <summary>Snapshot of host-authoritative policy settings synced to joining multiplayer clients.</summary>
internal sealed class SyncedServerPolicy {
	/// <summary>Host-synced explosives restriction toggle.</summary>
	public bool RestrictExplosivesToSecurity;

	/// <summary>Host-synced contraband music firmware toggle.</summary>
	public bool RestrictMusicMachinesToContraband;

	/// <summary>Host-synced Security Printer Autolathe firmware toggle.</summary>
	public bool RestrictSecurityPrinterToFirmware;

	/// <summary>Host-synced claim grace period in seconds.</summary>
	public float ClaimGracePeriodSeconds;

	/// <summary>Host-synced maximum distance between adjacent Claim Flags in metres.</summary>
	public float ClaimMaxFlagSpacingMeters;

	/// <summary>Host-synced multiplier applied to area claim power draw (<c>0</c> = free).</summary>
	public float ClaimPowerMultiplier;

	/// <summary>Host-synced server-uptime inactivity expiry in days.</summary>
	public float ClaimInactivityExpiryDays;

	/// <summary>Host-synced portable gas canister policy.</summary>
	public ClaimPortableCanisterPolicy ClaimPortableCanisterPolicy;

	/// <summary>Host-synced preparation delay after accepting a contest challenge (seconds).</summary>
	public float ClaimContestPrepSeconds;

	/// <summary>Host-synced minimum live contest duration before ceasefire can be requested (seconds).</summary>
	public float ClaimContestMinDurationSeconds;

	/// <summary>Host-synced ceasefire wind-down delay after requesting ceasefire (seconds).</summary>
	public float ClaimContestCeasefireDelaySeconds;
}

/// <summary>
/// BepInEx configuration entries and multiplayer host-synced policy overrides for AuthorisedPersonnel.
/// </summary>
internal static class AuthorisedPersonnelConfig {
	private static ConfigEntry<bool> _restrictExplosivesToSecurity;
	private static ConfigEntry<bool> _restrictMusicMachinesToContraband;
	private static ConfigEntry<bool> _restrictSecurityPrinterToFirmware;
	private static ConfigEntry<float> _claimGracePeriodSeconds;
	private static ConfigEntry<float> _claimMaxFlagSpacingMeters;
	private static ConfigEntry<float> _claimPowerMultiplier;
	private static ConfigEntry<float> _claimInactivityExpiryDays;
	private static ConfigEntry<ClaimPortableCanisterPolicy> _claimPortableCanisterPolicy;
	private static ConfigEntry<float> _claimContestPrepSeconds;
	private static ConfigEntry<float> _claimContestMinDurationSeconds;
	private static ConfigEntry<float> _claimContestCeasefireDelaySeconds;
	private static ConfigEntry<bool> _debugAllowSelfCuff;
	private static volatile SyncedServerPolicy _syncedPolicy;

	/// <summary>Optional runtime override for <see cref="DebugAllowSelfCuff"/> (for solo testing).</summary>
	public static bool? DebugAllowSelfCuffOverride { get; set; }

	/// <summary>When <c>true</c>, allows using Handcuffs on yourself for solo testing (and shortens slip-out timer).</summary>
	public static bool DebugAllowSelfCuff =>
		DebugAllowSelfCuffOverride ?? ConfigHelper.Read(_debugAllowSelfCuff, fallback: false);

	/// <summary>
	/// When <c>true</c>, removes explosives from the Tool Manufactory so they are only obtainable
	/// via the Security Printer and CHAC Security / Unregistered Vessel traders.
	/// </summary>
	public static bool RestrictExplosivesToSecurity =>
		_syncedPolicy?.RestrictExplosivesToSecurity ?? ConfigHelper.Read(_restrictExplosivesToSecurity, fallback: true);

	/// <summary>
	/// When <c>true</c>, gates vanilla music machines and sound cartridges behind the
	/// Contraband Firmware Disk on Electronics Printers and stocks them on the Unregistered Vessel.
	/// </summary>
	public static bool RestrictMusicMachinesToContraband =>
		_syncedPolicy?.RestrictMusicMachinesToContraband ?? ConfigHelper.Read(_restrictMusicMachinesToContraband, fallback: true);

	/// <summary>
	/// When <c>true</c>, hides <c>ItemKitSecurityPrinter</c> on locked Autolathes until flashed
	/// with a Security Printer Firmware disk (verified or bootleg) and stocks the printer and disks on traders.
	/// </summary>
	public static bool RestrictSecurityPrinterToFirmware =>
		_syncedPolicy?.RestrictSecurityPrinterToFirmware ?? ConfigHelper.Read(_restrictSecurityPrinterToFirmware, fallback: true);

	/// <summary>Grace period in seconds after power or ODA Relay loss before an active area claim lapses.</summary>
	public static float ClaimGracePeriodSeconds =>
		Math.Max(0f, _syncedPolicy?.ClaimGracePeriodSeconds ?? ConfigHelper.Read(_claimGracePeriodSeconds, fallback: 600f));

	/// <summary>Maximum distance in metres between consecutive perimeter Claim Flags.</summary>
	public static float ClaimMaxFlagSpacingMeters =>
		Math.Max(4f, _syncedPolicy?.ClaimMaxFlagSpacingMeters ?? ConfigHelper.Read(_claimMaxFlagSpacingMeters, fallback: 30f));

	/// <summary>Multiplier applied to area claim electrical power draw (<c>0</c> disables upkeep power).</summary>
	public static float ClaimPowerMultiplier =>
		Math.Max(0f, _syncedPolicy?.ClaimPowerMultiplier ?? ConfigHelper.Read(_claimPowerMultiplier, fallback: 1f));

	/// <summary>Server-uptime days without claim member activity before an active claim turns Derelict (<c>0</c> = disabled).</summary>
	public static float ClaimInactivityExpiryDays =>
		Math.Max(0f, _syncedPolicy?.ClaimInactivityExpiryDays ?? ConfigHelper.Read(_claimInactivityExpiryDays, fallback: 14f));

	/// <summary>Policy controlling portable gas canister bursts inside peaceful claims.</summary>
	public static ClaimPortableCanisterPolicy ClaimPortableCanisterPolicy =>
		_syncedPolicy?.ClaimPortableCanisterPolicy ?? ConfigHelper.Read(_claimPortableCanisterPolicy, fallback: ClaimPortableCanisterPolicy.BlockImportedOutsider);

	/// <summary>Warmup seconds after accepting a contest challenge before protections drop (<c>0</c> = immediate).</summary>
	public static float ClaimContestPrepSeconds =>
		Math.Max(0f, _syncedPolicy?.ClaimContestPrepSeconds ?? ConfigHelper.Read(_claimContestPrepSeconds, fallback: 120f));

	/// <summary>Minimum live contest seconds before either side may request a ceasefire (<c>0</c> = none).</summary>
	public static float ClaimContestMinDurationSeconds =>
		Math.Max(0f, _syncedPolicy?.ClaimContestMinDurationSeconds ?? ConfigHelper.Read(_claimContestMinDurationSeconds, fallback: 300f));

	/// <summary>Wind-down seconds after requesting a ceasefire before protections restore (<c>0</c> = immediate).</summary>
	public static float ClaimContestCeasefireDelaySeconds =>
		Math.Max(0f, _syncedPolicy?.ClaimContestCeasefireDelaySeconds ?? ConfigHelper.Read(_claimContestCeasefireDelaySeconds, fallback: 120f));

	/// <summary>Writes the host's active gameplay and claim policy settings into the multiplayer join prefix.</summary>
	public static void SerializeServerPolicy(RocketBinaryWriter writer) {
		writer.WriteBoolean(RestrictExplosivesToSecurity);
		writer.WriteBoolean(RestrictMusicMachinesToContraband);
		writer.WriteBoolean(RestrictSecurityPrinterToFirmware);
		writer.WriteSingle(ClaimGracePeriodSeconds);
		writer.WriteSingle(ClaimMaxFlagSpacingMeters);
		writer.WriteSingle(ClaimPowerMultiplier);
		writer.WriteSingle(ClaimInactivityExpiryDays);
		writer.WriteByte((byte)ClaimPortableCanisterPolicy);
		writer.WriteSingle(ClaimContestPrepSeconds);
		writer.WriteSingle(ClaimContestMinDurationSeconds);
		writer.WriteSingle(ClaimContestCeasefireDelaySeconds);
	}

	/// <summary>Reads the host's policy settings on a joining multiplayer client so UI and gating match the server.</summary>
	public static void DeserializeServerPolicy(RocketBinaryReader reader) {
		bool explosives = reader.ReadBoolean();
		bool music = reader.ReadBoolean();
		bool printer = reader.ReadBoolean();
		float grace = Math.Max(0f, reader.ReadSingle());
		float maxSpacing = Math.Max(4f, reader.ReadSingle());
		float powerMultiplier = Math.Max(0f, reader.ReadSingle());
		float expiryDays = Math.Max(0f, reader.ReadSingle());
		byte rawCanisterPolicy = reader.ReadByte();
		ClaimPortableCanisterPolicy canisterPolicy = rawCanisterPolicy <= (byte)ClaimPortableCanisterPolicy.AllowAll
			? (ClaimPortableCanisterPolicy)rawCanisterPolicy
			: ClaimPortableCanisterPolicy.BlockImportedOutsider;
		float contestPrep = Math.Max(0f, reader.ReadSingle());
		float contestMinDuration = Math.Max(0f, reader.ReadSingle());
		float ceasefireDelay = Math.Max(0f, reader.ReadSingle());

		_syncedPolicy = new SyncedServerPolicy {
			RestrictExplosivesToSecurity = explosives,
			RestrictMusicMachinesToContraband = music,
			RestrictSecurityPrinterToFirmware = printer,
			ClaimGracePeriodSeconds = grace,
			ClaimMaxFlagSpacingMeters = maxSpacing,
			ClaimPowerMultiplier = powerMultiplier,
			ClaimInactivityExpiryDays = expiryDays,
			ClaimPortableCanisterPolicy = canisterPolicy,
			ClaimContestPrepSeconds = contestPrep,
			ClaimContestMinDurationSeconds = contestMinDuration,
			ClaimContestCeasefireDelaySeconds = ceasefireDelay
		};
	}

	/// <summary>Clears any multiplayer host-synced policy overrides when leaving a world.</summary>
	public static void ClearSyncedServerPolicy() => _syncedPolicy = null;

	/// <summary>Binds all configuration entries to <paramref name="config"/> during plugin startup.</summary>
	public static void Bind(ConfigFile config) {
		if (config == null) {
			return;
		}

		_restrictExplosivesToSecurity = config.Bind(
			"Progression",
			"RestrictExplosivesToSecurity",
			true,
			"Move Mining Charge, Demolition Charge, and Remote Detonator from Tool Manufactory to Security Printer and traders."
		);

		_restrictMusicMachinesToContraband = config.Bind(
			"Progression",
			"RestrictMusicMachinesToContraband",
			true,
			"Hide vanilla music machines and sound cartridges on Electronics Printers until unlocked with a Contraband Firmware Disk."
		);

		_restrictSecurityPrinterToFirmware = config.Bind(
			"Progression",
			"RestrictSecurityPrinterToFirmware",
			true,
			"Hide Kit (Security Printer) on Autolathes until unlocked with a Verified or Bootleg firmware disk; stock printer and disks on traders."
		);

		_claimGracePeriodSeconds = config.Bind(
			"Claims",
			"GracePeriodSeconds",
			600f,
			"Seconds a claim stays active after losing power or ODA Relay lock."
		);

		_claimMaxFlagSpacingMeters = config.Bind(
			"Claims",
			"MaxFlagSpacingMeters",
			30f,
			"Max metres between adjacent Claim Flags."
		);

		_claimPowerMultiplier = config.Bind(
			"Claims",
			"PowerMultiplier",
			1f,
			"Claim power draw multiplier (0 disables upkeep)."
		);

		_claimInactivityExpiryDays = config.Bind(
			"Claims",
			"InactivityExpiryDays",
			14f,
			"Server-uptime days without member activity before a claim turns Derelict (0 disables)."
		);

		_claimPortableCanisterPolicy = config.Bind(
			"Claims",
			"PortableCanisterPolicy",
			ClaimPortableCanisterPolicy.BlockImportedOutsider,
			"Portable gas canister bursts in peaceful claims: BlockImportedOutsider, BlockAllOutsider, or AllowAll."
		);

		_claimContestPrepSeconds = config.Bind(
			"Claims",
			"ContestPrepSeconds",
			120f,
			"Seconds of preparation after accepting a contest challenge before protection drops (0 disables)."
		);

		_claimContestMinDurationSeconds = config.Bind(
			"Claims",
			"ContestMinDurationSeconds",
			300f,
			"Minimum seconds a live contest must run before either side may request a ceasefire (0 disables)."
		);

		_claimContestCeasefireDelaySeconds = config.Bind(
			"Claims",
			"ContestCeasefireDelaySeconds",
			120f,
			"Seconds after requesting a ceasefire before protection restores (0 disables)."
		);

		_debugAllowSelfCuff = config.Bind(
			"Debug",
			"AllowSelfCuff",
			false,
			"Allow cuffing yourself for solo testing (shortens slip-out timer to 15 s)."
		);
	}
}
