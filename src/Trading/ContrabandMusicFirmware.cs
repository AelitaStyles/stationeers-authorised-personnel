// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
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
/// Gates vanilla music machines and sound cartridges behind <c>ItemContrabandFirmwareDisk</c>
/// on Electronics Printers. When Cozy Living is installed, registers those recipes into
/// <c>CozyLiving.ContrabandFirmwareApi</c> so both mods share one disk and unlock state;
/// otherwise provides a standalone disk and unlock store using the same <c>CozyFirmware:</c> save key.
/// </summary>
internal static class ContrabandMusicFirmware {
	/// <summary>Canonical prefab name shared with Cozy Living for the reusable contraband firmware disk.</summary>
	public const string FirmwareDiskPrefabName = "ItemContrabandFirmwareDisk";

	private const string FirmwareStatePrefix = "CozyFirmware:";
	private const float FlashDurationSeconds = 4.5f;

	private static readonly string[] MusicPrefabs = {
		"ItemKitMusicMachines",
		"ItemSoundCartridgeBass",
		"ItemSoundCartridgeDrums",
		"ItemSoundCartridgeLeads",
		"ItemSoundCartridgeSynth"
	};

	private static readonly HashSet<string> MusicPrefabSet = new(MusicPrefabs, StringComparer.Ordinal);
	private static readonly FabricatorFirmwareTracker<ElectronicsPrinter> Tracker = new(FirmwareStatePrefix);

	private static bool _delegatedToCozyLiving;
	private static bool _prefabRegistered;

	/// <summary><c>true</c> when AuthorisedPersonnel should run its standalone firmware patches.</summary>
	public static bool IsStandaloneActive =>
		AuthorisedPersonnelConfig.RestrictMusicMachinesToContraband && !_delegatedToCozyLiving;

	/// <summary>Installs shared fabricator firmware-gating Harmony hooks for standalone Electronics Printers.</summary>
	public static void RegisterPatches(Harmony harmony, ModLifecycle lifecycle) =>
		ContrabandMusicPatchSetup.Register(harmony, lifecycle, Tracker);

	/// <summary>Registers gated music recipes with Cozy Living or sets up the standalone firmware disk.</summary>
	public static void Register() {
		if (!AuthorisedPersonnelConfig.RestrictMusicMachinesToContraband) {
			return;
		}
		if (CozyFirmwareBridge.TryRegisterAll(MusicPrefabs)) {
			_delegatedToCozyLiving = true;
			return;
		}
		if (_prefabRegistered) {
			return;
		}

		DataDisk source = Prefab.Find<DataDisk>("ItemDataDisk");
		if (source == null) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("Could not find ItemDataDisk template for Contraband Firmware Disk.");
			return;
		}

		FirmwareDiskPrefabHelper.RegisterDisk(
			source,
			FirmwareDiskPrefabName,
			"Contraband Firmware Disk",
			"Unsanctioned firmware sold by unregistered vessels. Use on a powered Electronics Printer to unlock music machines and sound cartridges.\n"
				+ AuthorisedPersonnelStationpedia.ScannersAndTradersGuideLink,
			ColorType.Red
		);
		_prefabRegistered = true;
	}

	/// <summary>Returns <c>true</c> if <paramref name="thing"/> is a firmware-gated vanilla music recipe.</summary>
	public static bool IsGatedMusicRecipe(DynamicThing thing) =>
		thing != null && MusicPrefabSet.Contains(thing.PrefabName);

	/// <summary>Returns <c>true</c> if <paramref name="printerId"/> has contraband firmware installed.</summary>
	public static bool IsPrinterUnlocked(long printerId) => Tracker.IsUnlocked(printerId);

	/// <summary>Returns <c>true</c> if <paramref name="printerId"/> is currently mid-flash.</summary>
	public static bool IsPrinterFlashing(long printerId) => Tracker.IsFlashing(printerId);

	/// <summary>
	/// Requests a standalone contraband firmware flash on <paramref name="printer"/>: starts
	/// authoritatively on the simulation host (and broadcasts to clients), or sends a request from a client.
	/// </summary>
	public static void RequestFlash(ElectronicsPrinter printer) =>
		Tracker.RequestFlash(
			printer,
			static p => StartFlash(p, broadcast: NetworkManager.IsServer),
			static p => new ContrabandFirmwareUnlockMessage(p.ReferenceId).SendToHost()
		);

	/// <summary>Starts the 4.5s glitchy firmware flash on <paramref name="printer"/> (via Delightful Diegetics when loaded).</summary>
	public static void StartFlash(ElectronicsPrinter printer, bool broadcast) {
		Tracker.StartFlash(
			printer,
			FlashDurationSeconds,
			"UNVERIFIED FIRMWARE",
			verified: false,
			broadcast
				? () => new ContrabandFirmwareUnlockMessage(printer.ReferenceId).SendToPeers()
				: null
		);
	}

	/// <summary>Records a pending unlock received before the target Electronics Printer finished spawning.</summary>
	public static void SetPendingUnlock(long printerId) => Tracker.SetPendingUnlock(printerId);

	/// <summary>Serialises standalone firmware unlocks into the join prefix.</summary>
	public static void SerializeJoinSnapshot(RocketBinaryWriter writer) => Tracker.SerializeJoinSnapshot(writer);

	/// <summary>Deserialises standalone firmware unlocks from the join prefix.</summary>
	public static void DeserializeJoinSnapshot(RocketBinaryReader reader) => Tracker.DeserializeJoinSnapshot(reader);

	/// <summary>Clears per-world unlock state on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() => Tracker.ClearSessionState();

	/// <summary>Resets prefab registration flags on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabs() {
		_prefabRegistered = false;
		_delegatedToCozyLiving = false;
	}

	/// <summary>Resets prefab flags and disposes the assembly probe on shutdown.</summary>
	public static void Reset() {
		ClearSessionState();
		ResetPrefabs();
		CozyFirmwareBridge.Shutdown();
	}
}

internal static class ContrabandMusicPatchSetup {
	internal static void Register(Harmony harmony, ModLifecycle lifecycle, FabricatorFirmwareTracker<ElectronicsPrinter> tracker) {
		FabricatorFirmwarePatchRegistrar.Register(new FabricatorFirmwarePatchBinding<ElectronicsPrinter> {
			IsActive = static () => ContrabandMusicFirmware.IsStandaloneActive,
			Tracker = tracker,
			GetValidRecipes = static p => p._validDynamicThings,
			IsGatedRecipe = ContrabandMusicFirmware.IsGatedMusicRecipe,
			TryMatchDisk = TryMatchContrabandDisk,
			PowerPrompt = "No power",
			IsAuthorised = static (printer, disk) => !DeviceLockRegistry.HasMkIILock(printer) || DeviceLockRegistry.CanOperate(printer, disk.RootParent),
			OnRequestFlash = static (printer, _) => ContrabandMusicFirmware.RequestFlash(printer)
		}, harmony, lifecycle);
	}

	private static bool TryMatchContrabandDisk(DynamicThing disk, out string actionMessage, out bool verified) {
		verified = false;
		if (disk != null && string.Equals(disk.PrefabName, ContrabandMusicFirmware.FirmwareDiskPrefabName, StringComparison.Ordinal)) {
			actionMessage = "Flash Firmware";
			return true;
		}
		actionMessage = null;
		return false;
	}
}

/// <summary>Soft-dependency bridge to <c>CozyLiving.ContrabandFirmwareApi</c>.</summary>
internal static class CozyFirmwareBridge {
	private static readonly SoftTypeProbe ApiProbe = new("CozyLiving.ContrabandFirmwareApi");

	/// <summary>Registers all <paramref name="prefabs"/> with Cozy Living when loaded.</summary>
	public static bool TryRegisterAll(string[] prefabs) {
		Type apiType = ApiProbe.ResolvedType;
		MethodInfo registerMethod = apiType?.GetMethod(
			"RegisterGatedRecipe",
			BindingFlags.Public | BindingFlags.Static,
			null,
			new[] { typeof(string) },
			null
		);
		if (registerMethod == null) {
			return false;
		}

		for (int i = 0; i < prefabs.Length; i++) {
			registerMethod.Invoke(null, new object[] { prefabs[i] });
		}
		AuthorisedPersonnelPlugin.Log?.LogInfo("Merged contraband music recipes into CozyLiving.ContrabandFirmwareApi.");
		return true;
	}

	/// <summary>Disposes the assembly probe on plugin shutdown.</summary>
	public static void Shutdown() => ApiProbe.Dispose();
}

/// <summary>Multiplayer sync message for standalone contraband firmware unlocks.</summary>
public sealed class ContrabandFirmwareUnlockMessage : HeldDiskFabricatorFlashMessageBase<ElectronicsPrinter> {
	/// <inheritdoc />
	protected override bool IsFeatureEnabled => ContrabandMusicFirmware.IsStandaloneActive;

	/// <summary>Parameterless constructor required by LaunchPadBooster.</summary>
	public ContrabandFirmwareUnlockMessage() { }

	/// <summary>Creates a standalone contraband firmware unlock sync message.</summary>
	public ContrabandFirmwareUnlockMessage(long printerId) : base(printerId) { }

	/// <inheritdoc />
	protected override string GetRequiredDiskPrefab(bool verified) =>
		ContrabandMusicFirmware.FirmwareDiskPrefabName;

	/// <inheritdoc />
	protected override bool CanServerFlash(ElectronicsPrinter fabricator, Human sender) =>
		!HandcuffManager.IsCuffed(sender)
		&& (!DeviceLockRegistry.HasMkIILock(fabricator) || DeviceLockRegistry.CanOperate(fabricator, sender));

	/// <inheritdoc />
	protected override void OnPendingUnlock(long fabricatorId) =>
		ContrabandMusicFirmware.SetPendingUnlock(fabricatorId);

	/// <inheritdoc />
	protected override void OnStartFlash(ElectronicsPrinter fabricator, bool verified, bool broadcast) =>
		ContrabandMusicFirmware.StartFlash(fabricator, broadcast);
}
