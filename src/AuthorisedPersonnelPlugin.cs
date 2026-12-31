// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using BepInEx;
using BepInEx.Logging;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Compat;
using AuthorisedPersonnel.Items;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Prefabs;
using AuthorisedPersonnel.Printer;
using AuthorisedPersonnel.Restraints;
using AuthorisedPersonnel.Structures;
using AuthorisedPersonnel.Trading;
using AuthorisedPersonnel.UI;
using HarmonyLib;
using LaunchPadBooster;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using StationeersMods.Interface;

namespace AuthorisedPersonnel;

/// <summary>
/// BepInEx and StationeersLaunchPad entry point for AuthorisedPersonnel.
/// </summary>
[StationeersMod(PluginGuid, PluginName, PluginVersion)]
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class AuthorisedPersonnelPlugin : BaseUnityPlugin {
	/// <summary>Unique plugin identifier.</summary>
	public const string PluginGuid = ThisAssembly.ModInfo.AssemblyGuid;

	/// <summary>Human-readable plugin assembly name.</summary>
	public const string PluginName = ThisAssembly.ModInfo.AssemblyName;

	/// <summary>Numeric plugin version derived from git tags.</summary>
	public const string PluginVersion = ThisAssembly.ModInfo.Version;

	/// <summary>Full <c>git describe</c> version string.</summary>
	public const string PluginVersionGit = ThisAssembly.ModInfo.VersionGit;

	/// <summary>Local-time ISO-8601 build timestamp.</summary>
	public static readonly string PluginBuildTime = ThingLifetime.FormatLocalBuildTime(ThisAssembly.ModInfo.BuiltTime);

	/// <summary>Shared BepInEx log source for AuthorisedPersonnel.</summary>
	internal static ManualLogSource Log { get; private set; }

	/// <summary>LaunchPadBooster mod handle for save-data registration and networking.</summary>
	internal static Mod BoosterMod { get; private set; }

	/// <summary>Harmony instance owning AuthorisedPersonnel's patches.</summary>
	internal static Harmony HarmonyInstance { get; private set; }

	/// <summary>Central lifecycle hook manager for prefab, world, and shutdown events.</summary>
	internal static ModLifecycle Lifecycle { get; } = new();

	/// <summary>Binds configuration, registers save-data types and networking, and installs lifecycle and Harmony patches.</summary>
	private void Awake() {
		Log = Logger;

		try {
			AuthorisedPersonnelConfig.Bind(Config);
			Log.LogInfo(
				$"Awake (Guid: {PluginGuid}, Version: {PluginVersionGit}, BuildTime: {PluginBuildTime})"
			);

			BoosterMod = new Mod(PluginGuid, PluginVersion);
			BoosterMod.AddSaveDataType<AccessCardMkIISaveData>();
			BoosterMod.AddSaveDataType<CrackingCartridgeSaveData>();
			BoosterMod.AddSaveDataType<TaserSaveData>();
			BoosterMod.AddSaveDataType<TaserCartridgeSaveData>();
			BoosterMod.AddSaveDataType<PistolMagazineSaveData>();
			BoosterMod.AddSaveDataType<SecurityScannerSaveData>();
			AuthorisedPersonnelSubsystems.RegisterExtraSaveDataAndNetworking(BoosterMod);
			AuthorisedPersonnelNetwork.Register(BoosterMod);

			Lifecycle.Clear();
			Lifecycle.OnPrefabsLoaded(OnPrefabsLoaded);
			Lifecycle.OnBeforeStationpediaInitialize(AuthorisedPersonnelSubsystems.RegisterStationpedia);
			Lifecycle.OnClearWorld(OnClearWorld);
			Lifecycle.OnClearPrefabs(OnClearPrefabs);
			Lifecycle.OnShutdown(OnShutdown);
			AuthorisedPersonnelSubsystems.RegisterLifecycleAndCommands(Lifecycle);

			HarmonyInstance = new Harmony(PluginGuid);
			HarmonyInstance.PatchAll();
			SecurityTraderRegistry.RegisterPatches(HarmonyInstance, Lifecycle);
			AuthorisedPersonnelSubsystems.PatchRelays(HarmonyInstance, Lifecycle);
			Lifecycle.Patch(HarmonyInstance, ex => Log?.LogError($"Error during lifecycle callback: {ex}"));
		} catch (Exception ex) {
			Log.LogError($"Error during Awake: {ex}");
		}
	}

	/// <summary>Flushes queued off-thread IC10 syncs and advances server-side restraint timers each frame.</summary>
	private void Update() {
		if (!enabled) {
			return;
		}
		SecurityPrinterLogicPatches.FlushPendingSyncs();
		AccessCardCracker.FlushPendingSyncs();
		HandcuffManager.TickServer();
		AuthorisedPersonnelSubsystems.TickClient();
	}

	/// <summary>Probes optional mod integrations and registers custom prefabs, traders, and Stationpedia guides.</summary>
	private static void OnPrefabsLoaded() {
		// Probe and attach optional mod compat once all plugin assemblies are loaded.
		DelightfulDiegeticsCompat.TryPatch(HarmonyInstance);
		ModularConsolesCompat.TryPatch(HarmonyInstance);
		AuthorisedPersonnelSubsystems.RegisterClaimPrefabsAndCompat();
		AuthorisedPersonnelPrefabs.Register();
		SecurityTraderRegistry.RegisterAll();
		AuthorisedPersonnelSubsystems.RegisterStationpedia();
	}

	/// <summary>Resets prefab caches and UI asset lookups when Stationeers clears prefabs.</summary>
	private static void OnClearPrefabs() {
		AuthorisedPersonnelPrefabs.Reset();
		SecurityTraderRegistry.ResetPrefabs();
		AuthorisedPersonnelSubsystems.ResetPrefabs();
	}

	/// <summary>Clears all per-world session state, modals, drivers, and registries on world unload.</summary>
	private static void OnClearWorld() {
		AuthorisedPersonnelConfig.ClearSyncedServerPolicy();
		DeviceLockRegistry.Reset();
		SecurityPrinterConfigStore.Reset();
		SecurityPrinterLogicPatches.Reset();
		AccessCardCracker.ResetPendingSyncs();
		DeviceLockModal.Reset();
		SecurityPrinterConfigModal.Reset();
		AccessBarcodeGenerator.Reset();
		CircuitboardScreenHost.ClearSessionState();
		SecurityTraderRegistry.ClearSessionState();
		HandcuffManager.Reset();
		SecurityBatonSwingDriver.Reset();
		AuthorisedPersonnelSubsystems.ClearSessionState();
	}

	/// <summary>Tears down all session state, prefab caches, compat hooks, and shared kit resources.</summary>
	private static void OnShutdown() {
		OnClearWorld();
		AuthorisedPersonnelPrefabs.Reset();
		SecurityTraderRegistry.Reset();
		DelightfulDiegeticsCompat.Reset();
		ModularConsolesCompat.Reset();
		AuthorisedPersonnelSubsystems.Shutdown();
	}

	/// <summary>Runs shutdown callbacks and unpatches all Harmony hooks when the plugin is unloaded.</summary>
	private void OnDestroy() {
		Logger?.LogInfo($"OnDestroy (Version: {PluginVersionGit})");
		Lifecycle.RunShutdown(ex => Logger?.LogError($"Error during OnDestroy: {ex}"));
		Lifecycle.Clear();
		HarmonyInstance?.UnpatchSelf();
		HarmonyInstance = null;
	}
}

/// <summary>
/// Coordinates secondary subsystem registration, world resets, and shared PrefabKit/UiKit teardown
/// to keep <see cref="AuthorisedPersonnelPlugin"/> focused and low-coupling.
/// </summary>
internal static class AuthorisedPersonnelSubsystems {
	/// <summary>Registers checkpoint and area-claim save-data types, claim network messages, and the admin console command.</summary>
	public static void RegisterExtraSaveDataAndNetworking(Mod mod) {
		mod.AddSaveDataType<SecurityCheckpointLogicChipSaveData>();
		mod.AddSaveDataType<SecurityCheckpointCircuitboardSaveData>();
		mod.AddSaveDataType<ClaimFlagSaveData>();
		mod.AddSaveDataType<ClaimMotherboardSaveData>();
		mod.Networking.RegisterMessage<BatonStrikeRequestMessage>();
		AreaClaimNetwork.RegisterMessages(mod);
	}

	/// <summary>Registers recipe hooks, colour sync hooks, and console commands on <paramref name="lifecycle"/>.</summary>
	public static void RegisterLifecycleAndCommands(ModLifecycle lifecycle) {
		lifecycle.OnGenerateRecipeList(AuthorisedPersonnelRecipePatches.HandleGenerateRecipeList);
		lifecycle.OnCustomColorChanged(SignageClaimFlagCompat.OnFlagColorChanged);
		lifecycle.RegisterConsoleCommand("claim", new ClaimConsoleCommand());
	}

	/// <summary>Installs lifecycle patches for the geostationary ODA Relay satellite contact.</summary>
	public static void PatchRelays(Harmony harmony, ModLifecycle lifecycle) => OdaRelaySatellite.RegisterLifecycle(harmony, lifecycle);

	/// <summary>Registers area-claim prefabs and optional Signage banner integration.</summary>
	public static void RegisterClaimPrefabsAndCompat() {
		ClaimPrefabs.Register();
		SignageClaimFlagCompat.TryRegister();
	}

	/// <summary>Registers AuthorisedPersonnel's Stationpedia reference guides.</summary>
	public static void RegisterStationpedia() => AuthorisedPersonnelStationpedia.Register();

	/// <summary>Advances client-side placement guides and visual helpers each frame.</summary>
	public static void TickClient() => ClaimFlagPlacementGuide.Tick();

	/// <summary>Clears checkpoint, claim, relay, modal, and weapon animation driver state on world unload.</summary>
	public static void ClearSessionState() {
		AudioMixerHelper.Reset();
		SecurityCheckpointRegistry.Clear();
		AreaClaimRegistry.Clear();
		AreaClaimNetwork.Reset();
		OdaRelaySatellite.ClearSessionState();
		ClaimFlagModal.Reset();
		ClaimFlagPlacementGuide.Reset();
		PistolRecoilDriver.Reset();
		PistolCasingEjector.Reset();
	}

	/// <summary>Resets shared UiKit/ScreenKit hosts and cached prefab/swatch assets on prefab clear.</summary>
	public static void ResetPrefabs() {
		ClaimPrefabs.Reset();
		PrefabClothingHelper.Reset();
		SwatchPaletteSampler.Reset();
		UiKit.ResetSession();
		ScreenKit.ResetSession();
	}

	/// <summary>Releases all shared PrefabKit, UiKit, ScreenKit, and Signage static hooks on plugin shutdown.</summary>
	public static void Shutdown() {
		SecurityBatonAudio.Shutdown();
		AudioMixerHelper.Reset();
		PrefabLocalization.Reset();
		PrefabStationpedia.Reset();
		StandaloneCircuitboardHelper.Shutdown();
		ScreenKit.Shutdown();
		UiKit.Shutdown();
		SignageClaimFlagCompat.Reset();
	}
}
