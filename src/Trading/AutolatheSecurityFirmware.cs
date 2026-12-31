// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Prefabs;
using AuthorisedPersonnel.Restraints;
using HarmonyLib;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using Stationeers.TradeKit;

namespace AuthorisedPersonnel.Trading;

/// <summary>
/// Manages per-Autolathe Security Printer firmware unlock state, flashing sequences (clean
/// verified upload vs glitchy bootleg upload on Delightful Diegetics), save persistence, and MP sync.
/// </summary>
internal static class AutolatheSecurityFirmware {
	/// <summary>Prefab name of the Security Printer kit gated on locked Autolathes.</summary>
	public const string SecurityPrinterKitPrefabName = "ItemKitSecurityPrinter";

	/// <summary>Prefab name of the legitimate CHAC Security firmware disk.</summary>
	public const string VerifiedDiskPrefabName = "ItemSecurityPrinterFirmwareDisk";

	/// <summary>Prefab name of the contraband smuggler bootleg firmware disk.</summary>
	public const string BootlegDiskPrefabName = "ItemBootlegSecurityPrinterFirmwareDisk";

	private const string StatePrefix = "AuthorisedPersonnel.AutolatheSecFirmware:";
	private const float FlashDurationSeconds = 4.0f;

	private static readonly FabricatorFirmwareTracker<Autolathe> Tracker = new(StatePrefix);
	private static bool _prefabsRegistered;

	/// <summary><c>true</c> when Security Printer Autolathe gating is enabled in config.</summary>
	public static bool IsActive => AuthorisedPersonnelConfig.RestrictSecurityPrinterToFirmware;

	/// <summary>Installs shared fabricator firmware-gating Harmony hooks for Autolathes.</summary>
	public static void RegisterPatches(Harmony harmony, ModLifecycle lifecycle) =>
		AutolatheFirmwarePatchSetup.Register(harmony, lifecycle, Tracker);

	/// <summary>Registers both firmware disk prefabs when enabled.</summary>
	public static void Register() {
		if (!IsActive || _prefabsRegistered) {
			return;
		}
		DataDisk source = Prefab.Find<DataDisk>("ItemDataDisk");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find ItemDataDisk template for Security Printer Firmware disks.");
			return;
		}

		FirmwareDiskPrefabHelper.RegisterDisk(
			source,
			VerifiedDiskPrefabName,
			"Security Printer Firmware Disk",
			"Signed CHAC firmware for licensed outposts. Use on a powered Autolathe to unlock Kit (Security Printer).\n"
				+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink,
			ColorType.White
		);
		FirmwareDiskPrefabHelper.RegisterDisk(
			source,
			BootlegDiskPrefabName,
			"Bootleg Security Printer Firmware",
			"Cracked copy of CHAC's Autolathe firmware sold by unregistered vessels. Unlocks Kit (Security Printer) without a licence.\n"
				+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink,
			ColorType.Red
		);
		_prefabsRegistered = true;
	}

	/// <summary>Returns <c>true</c> if <paramref name="thing"/> is <c>ItemKitSecurityPrinter</c>.</summary>
	public static bool IsSecurityPrinterKit(DynamicThing thing) =>
		thing != null && string.Equals(thing.PrefabName, SecurityPrinterKitPrefabName, StringComparison.Ordinal);

	/// <summary>Returns <c>true</c> if <paramref name="autolatheId"/> has Security Printer firmware installed.</summary>
	public static bool IsUnlocked(long autolatheId) => Tracker.IsUnlocked(autolatheId);

	/// <summary>Returns <c>true</c> if <paramref name="autolatheId"/> is currently mid-flash.</summary>
	public static bool IsFlashing(long autolatheId) => Tracker.IsFlashing(autolatheId);

	/// <summary>
	/// Requests a firmware flash on <paramref name="autolathe"/>: starts authoritatively on the
	/// simulation host (and broadcasts to clients), or sends a validation request from a client.
	/// </summary>
	public static void RequestFlash(Autolathe autolathe, bool verified) =>
		Tracker.RequestFlash(
			autolathe,
			a => StartFlash(a, verified, broadcast: NetworkManager.IsServer),
			a => new AutolatheFirmwareFlashMessage(a.ReferenceId, verified).SendToHost()
		);

	/// <summary>Starts the firmware flash sequence on <paramref name="autolathe"/>.</summary>
	public static void StartFlash(Autolathe autolathe, bool verified, bool broadcast) {
		string title = verified ? "VERIFIED FIRMWARE" : "UNVERIFIED FIRMWARE";
		Tracker.StartFlash(
			autolathe,
			FlashDurationSeconds,
			title,
			verified,
			broadcast
				? () => new AutolatheFirmwareFlashMessage(autolathe.ReferenceId, verified).SendToPeers()
				: null
		);
	}

	/// <summary>Records a pending unlock received before the target Autolathe finished spawning.</summary>
	public static void SetPendingUnlock(long autolatheId) => Tracker.SetPendingUnlock(autolatheId);

	/// <summary>Serialises unlocked Autolathe IDs into the join prefix.</summary>
	public static void SerializeJoinSnapshot(RocketBinaryWriter writer) => Tracker.SerializeJoinSnapshot(writer);

	/// <summary>Deserialises unlocked Autolathe IDs from the join prefix.</summary>
	public static void DeserializeJoinSnapshot(RocketBinaryReader reader) => Tracker.DeserializeJoinSnapshot(reader);

	/// <summary>Clears per-world unlock and flashing state on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() => Tracker.ClearSessionState();

	/// <summary>Resets prefab registration flags on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabs() => _prefabsRegistered = false;

	/// <summary>Resets prefab state and disposes reflection probes on shutdown.</summary>
	public static void Reset() {
		ClearSessionState();
		ResetPrefabs();
		DiegeticFirmwareUploadBridge.Shutdown();
	}
}

internal static class AutolatheFirmwarePatchSetup {
	internal static void Register(Harmony harmony, ModLifecycle lifecycle, FabricatorFirmwareTracker<Autolathe> tracker) {
		FabricatorFirmwarePatchRegistrar.Register(new FabricatorFirmwarePatchBinding<Autolathe> {
			IsActive = static () => AutolatheSecurityFirmware.IsActive,
			Tracker = tracker,
			GetValidRecipes = static a => a._validDynamicThings,
			IsGatedRecipe = AutolatheSecurityFirmware.IsSecurityPrinterKit,
			TryMatchDisk = TryMatchSecurityDisk,
			PowerPrompt = "No power",
			IsAuthorised = static (autolathe, disk) => !DeviceLockRegistry.HasMkIILock(autolathe) || DeviceLockRegistry.CanOperate(autolathe, disk.RootParent),
			OnRequestFlash = AutolatheSecurityFirmware.RequestFlash
		}, harmony, lifecycle);
	}

	private static bool TryMatchSecurityDisk(DynamicThing disk, out string actionMessage, out bool verified) {
		string prefab = disk?.PrefabName;
		if (string.Equals(prefab, AutolatheSecurityFirmware.VerifiedDiskPrefabName, StringComparison.Ordinal)) {
			actionMessage = "Install Firmware";
			verified = true;
			return true;
		}
		if (string.Equals(prefab, AutolatheSecurityFirmware.BootlegDiskPrefabName, StringComparison.Ordinal)) {
			actionMessage = "Flash Firmware";
			verified = false;
			return true;
		}
		actionMessage = null;
		verified = false;
		return false;
	}
}

/// <summary>Multiplayer sync message for Autolathe Security Printer firmware flashes.</summary>
public sealed class AutolatheFirmwareFlashMessage : HeldDiskFabricatorFlashMessageBase<Autolathe> {
	/// <inheritdoc />
	protected override bool IncludeVerifiedFlag => true;

	/// <inheritdoc />
	protected override bool IsFeatureEnabled => AutolatheSecurityFirmware.IsActive;

	/// <summary>Parameterless constructor required by LaunchPadBooster.</summary>
	public AutolatheFirmwareFlashMessage() { }

	/// <summary>Creates an Autolathe firmware flash sync message.</summary>
	public AutolatheFirmwareFlashMessage(long autolatheId, bool verified) : base(autolatheId, verified) { }

	/// <inheritdoc />
	protected override string GetRequiredDiskPrefab(bool verified) =>
		verified
			? AutolatheSecurityFirmware.VerifiedDiskPrefabName
			: AutolatheSecurityFirmware.BootlegDiskPrefabName;

	/// <inheritdoc />
	protected override bool CanServerFlash(Autolathe fabricator, Human sender) =>
		!HandcuffManager.IsCuffed(sender)
		&& (!DeviceLockRegistry.HasMkIILock(fabricator) || DeviceLockRegistry.CanOperate(fabricator, sender));

	/// <inheritdoc />
	protected override void OnPendingUnlock(long fabricatorId) =>
		AutolatheSecurityFirmware.SetPendingUnlock(fabricatorId);

	/// <inheritdoc />
	protected override void OnStartFlash(Autolathe fabricator, bool verified, bool broadcast) =>
		AutolatheSecurityFirmware.StartFlash(fabricator, verified, broadcast);
}
