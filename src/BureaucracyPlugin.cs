// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using BepInEx;
using BepInEx.Logging;
using Bureaucracy.Access;
using Bureaucracy.Compat;
using Bureaucracy.Items;
using Bureaucracy.Networking;
using Bureaucracy.Prefabs;
using Bureaucracy.Printer;
using Bureaucracy.UI;
using HarmonyLib;
using LaunchPadBooster;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using StationeersMods.Interface;

namespace Bureaucracy;

/// <summary>
/// BepInEx and StationeersLaunchPad entry point for Bureaucracy.
/// </summary>
[StationeersMod(PluginGuid, PluginName, PluginVersion)]
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class BureaucracyPlugin : BaseUnityPlugin {
	public const string PluginGuid = ThisAssembly.ModInfo.AssemblyGuid;
	public const string PluginName = ThisAssembly.ModInfo.AssemblyName;
	public const string PluginVersion = ThisAssembly.ModInfo.Version;
	public const string PluginVersionGit = ThisAssembly.ModInfo.VersionGit;
	public static readonly string PluginBuildTime =
		ThingLifetime.ParseBuildTime(ThisAssembly.ModInfo.BuiltTime)
			.ToLocalTime()
			.ToString("o", CultureInfo.InvariantCulture);

	internal static ManualLogSource Log { get; private set; }
	internal static Mod BoosterMod { get; private set; }
	internal static Harmony HarmonyInstance { get; private set; }
	internal static ModLifecycle Lifecycle { get; } = new();

	private void Awake() {
		Log = Logger;

		try {
			Log.LogInfo(
				$"Awake (Guid: {PluginGuid}, Version: {PluginVersionGit}, BuildTime: {PluginBuildTime})"
			);

			BoosterMod = new Mod(PluginGuid, PluginVersion);
			BoosterMod.AddSaveDataType<AccessCardMkIISaveData>();
			BoosterMod.AddSaveDataType<CrackingCartridgeSaveData>();
			BureaucracyNetwork.Register(BoosterMod);

			Lifecycle.Clear();
			Lifecycle.OnPrefabsLoaded(OnPrefabsLoaded);
			Lifecycle.OnClearWorld(OnClearWorld);
			Lifecycle.OnClearPrefabs(BureaucracyPrefabs.Reset);
			Lifecycle.OnShutdown(OnShutdown);

			HarmonyInstance = new Harmony(PluginGuid);
			HarmonyInstance.PatchAll();
			Lifecycle.Patch(HarmonyInstance, ex => Log?.LogError($"Error during lifecycle callback: {ex}"));
		} catch (Exception ex) {
			Log.LogError($"Error during Awake: {ex}");
		}
	}

	private static void OnPrefabsLoaded() {
		// Probe and attach optional mod compat once all plugin assemblies are loaded.
		DelightfulDiegeticsCompat.TryPatch(HarmonyInstance);
		ModularConsolesCompat.TryPatch(HarmonyInstance);
		BureaucracyPrefabs.Register();
	}

	private static void OnClearWorld() {
		DeviceLockRegistry.Reset();
		SecurityPrinterConfigStore.Reset();
		DeviceLockModal.Reset();
		SecurityPrinterConfigModal.Reset();
		AccessBarcodeGenerator.Reset();
	}

	private static void OnShutdown() {
		DeviceLockModal.Reset();
		SecurityPrinterConfigModal.Reset();
		AccessBarcodeGenerator.Reset();
		BureaucracyPrefabs.Reset();
		PrefabLocalization.Reset();
	}

	private void OnDestroy() {
		Log.LogInfo($"OnDestroy (Version: {PluginVersionGit})");
		Lifecycle.RunShutdown(ex => Log?.LogError($"Error during OnDestroy: {ex}"));
		Lifecycle.Clear();
		HarmonyInstance?.UnpatchSelf();
		HarmonyInstance = null;
	}
}
