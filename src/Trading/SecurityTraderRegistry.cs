// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using AuthorisedPersonnel.Items;
using AuthorisedPersonnel.Prefabs;
using HarmonyLib;
using Stationeers.ModKit;
using Stationeers.TradeKit;
using Trading;

namespace AuthorisedPersonnel.Trading;

/// <summary>
/// Registers <c>CHAC Security</c> (licensed security supplier) and merges AuthorisedPersonnel's
/// black-market stock into the shared <c>Unregistered Vessel</c> contraband smuggler via
/// <see cref="TraderRegistrationHelper.EnsureRegisteredOrMerge"/>.
/// </summary>
internal static class SecurityTraderRegistry {
	/// <summary>Unique <see cref="TraderData.Id"/> for CHAC Security (preserved as <c>FrontierSecurityCo</c> for save compatibility).</summary>
	public const string FrontierSecurityTraderId = "FrontierSecurityCo";

	private static readonly string[] SmallPadSlots = { "BasicTrader" };
	private static readonly string[] ChacSecurityNames = { "CHAC Security" };
	private static readonly string[] SmugglerNames = { "Unregistered Vessel" };

	private static readonly string[] FrontierBuyIds = {
		"AlloyIngots",
		"Ingots",
		"ShipFoodPackage"
	};

	private static readonly string[] SmugglerBuyIds = {
		"BoxOfChocolates",
		"Cake",
		"BirthdayCake",
		"ShipFoodPackage"
	};

	/// <summary>Installs the Security Licence purchase gate and fabricator firmware patches.</summary>
	public static void RegisterPatches(Harmony harmony, ModLifecycle lifecycle) {
		TraderPurchaseGate.Register(new TraderPurchaseGateRule {
			TraderId = FrontierSecurityTraderId,
			ErrorLocalizationKey = "SecurityLicenseRequired",
			ErrorLabel = "SECURITY LICENCE REQUIRED",
			RequiresGate = static prefab => !string.Equals(prefab, SecurityLicencePrefabs.SecurityLicenceName, StringComparison.Ordinal),
			HasClearance = SecurityLicence.HasValidLicense
		}, harmony, lifecycle);

		AutolatheSecurityFirmware.RegisterPatches(harmony, lifecycle);
		ContrabandMusicFirmware.RegisterPatches(harmony, lifecycle);
	}

	/// <summary>Registers firmware disks, CHAC Security, and the shared Unregistered Vessel smuggler.</summary>
	public static void RegisterAll() {
		TraderPurchaseGate.EnsureAllLocalizations();
		ContrabandMusicFirmware.Register();
		AutolatheSecurityFirmware.Register();
		EnsureRegistered();
	}

	/// <summary>Resets firmware disk prefab registration flags on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabs() {
		ContrabandMusicFirmware.ResetPrefabs();
		AutolatheSecurityFirmware.ResetPrefabs();
	}

	/// <summary>Clears per-world firmware unlock and flashing state on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() {
		ContrabandMusicFirmware.ClearSessionState();
		AutolatheSecurityFirmware.ClearSessionState();
	}

	/// <summary>Resets firmware state and disposes reflection probes on plugin shutdown.</summary>
	public static void Reset() {
		ContrabandMusicFirmware.Reset();
		AutolatheSecurityFirmware.Reset();
	}

	/// <summary>Registers CHAC Security and registers or merges the Unregistered Vessel smuggler.</summary>
	public static void EnsureRegistered() {
		RegisterChacSecurity();
		RegisterOrMergeSmuggler();
	}

	/// <summary>Builds and registers the CHAC Security licensed supplier trader.</summary>
	private static void RegisterChacSecurity() {
		List<SellData> sells = new() {
			TraderRegistrationHelper.CreateSell(SecurityLicencePrefabs.SecurityLicenceName, value: 15000f, minStock: 1, maxStockExclusive: 2, chance: 1f),
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.SecurityBatonName, value: 350f, minStock: 1, maxStockExclusive: 4, chance: 1f),
			TraderRegistrationHelper.CreateSell(HandcuffsPrefabs.HandcuffsName, value: 200f, minStock: 1, maxStockExclusive: 4, chance: 1f),
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.TaserName, value: 1100f, minStock: 1, maxStockExclusive: 3, chance: 1f),
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.TaserCartridgeName, value: 250f, minStock: 2, maxStockExclusive: 6, chance: 1f),
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.SecurityPistolName, value: 1800f, minStock: 1, maxStockExclusive: 3, chance: 1f),
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.PistolMagazineName, value: 300f, minStock: 2, maxStockExclusive: 7, chance: 1f),
			TraderRegistrationHelper.CreateSell(SecurityScannerPrefabs.KitSecurityScannerName, value: 1800f, minStock: 1, maxStockExclusive: 3, chance: 0.85f),
			TraderRegistrationHelper.CreateSell(SecurityScannerPrefabs.CircuitboardSecurityScannerName, value: 450f, minStock: 1, maxStockExclusive: 3, chance: 0.90f),
			TraderRegistrationHelper.CreateSell(SecurityCheckpointPrefabs.CircuitboardSecurityCheckpointName, value: 450f, minStock: 1, maxStockExclusive: 3, chance: 0.90f),
			TraderRegistrationHelper.CreateSell(SecurityCheckpointPrefabs.KitSecurityCheckpointChipName, value: 500f, minStock: 1, maxStockExclusive: 3, chance: 0.85f),
			TraderRegistrationHelper.CreateSell(MarineEquipmentPrefabs.SecurityHelmetName, value: 900f, minStock: 1, maxStockExclusive: 3, chance: 0.85f),
			TraderRegistrationHelper.CreateSell(MarineEquipmentPrefabs.SecurityArmorName, value: 1400f, minStock: 1, maxStockExclusive: 3, chance: 0.85f),
			TraderRegistrationHelper.CreateSell(MarineEquipmentPrefabs.MarineHelmetBlackName, value: 900f, minStock: 1, maxStockExclusive: 3, chance: 0.75f),
			TraderRegistrationHelper.CreateSell(MarineEquipmentPrefabs.MarineArmorBlackName, value: 1400f, minStock: 1, maxStockExclusive: 3, chance: 0.75f)
		};

		if (AuthorisedPersonnelConfig.RestrictExplosivesToSecurity) {
			sells.Add(TraderRegistrationHelper.CreateSell("ItemMiningCharge", value: 450f, minStock: 1, maxStockExclusive: 5, chance: 0.90f));
			sells.Add(TraderRegistrationHelper.CreateSell("ItemExplosive", value: 850f, minStock: 1, maxStockExclusive: 4, chance: 0.80f));
			sells.Add(TraderRegistrationHelper.CreateSell("ItemRemoteDetonator", value: 600f, minStock: 1, maxStockExclusive: 3, chance: 0.85f));
		}

		if (AuthorisedPersonnelConfig.RestrictSecurityPrinterToFirmware) {
			sells.Add(TraderRegistrationHelper.CreateSell(AutolatheSecurityFirmware.SecurityPrinterKitPrefabName, value: 1600f, minStock: 1, maxStockExclusive: 3, chance: 0.90f));
			sells.Add(TraderRegistrationHelper.CreateSell(AutolatheSecurityFirmware.VerifiedDiskPrefabName, value: 2800f, minStock: 1, maxStockExclusive: 2, chance: 0.85f));
		}

		TraderRegistrationHelper.EnsureRegistered(new TraderRegistrationOptions {
			TraderId = FrontierSecurityTraderId,
			SlotTypes = SmallPadSlots,
			Names = ChacSecurityNames,
			Sells = sells,
			VanillaBuyIds = FrontierBuyIds,
			LogInfo = static msg => AuthorisedPersonnelPlugin.Log?.LogInfo(msg),
			LogError = static msg => AuthorisedPersonnelPlugin.Log?.LogError(msg)
		});
	}

	/// <summary>Builds and registers or merges black-market stock into the shared Unregistered Vessel trader.</summary>
	private static void RegisterOrMergeSmuggler() {
		List<SellData> sells = new() {
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.SecurityBatonName, value: 650f, minStock: 1, maxStockExclusive: 3, chance: 0.70f),
			TraderRegistrationHelper.CreateSell(HandcuffsPrefabs.HandcuffsName, value: 380f, minStock: 1, maxStockExclusive: 3, chance: 0.65f),
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.TaserName, value: 2100f, minStock: 1, maxStockExclusive: 2, chance: 0.65f),
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.TaserCartridgeName, value: 480f, minStock: 1, maxStockExclusive: 4, chance: 0.75f),
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.SecurityPistolName, value: 3400f, minStock: 1, maxStockExclusive: 2, chance: 0.60f),
			TraderRegistrationHelper.CreateSell(SecurityWeaponPrefabs.PistolMagazineName, value: 550f, minStock: 1, maxStockExclusive: 4, chance: 0.75f),
			TraderRegistrationHelper.CreateSell(SecurityScannerPrefabs.KitSecurityScannerName, value: 3200f, minStock: 1, maxStockExclusive: 2, chance: 0.35f),
			TraderRegistrationHelper.CreateSell(SecurityScannerPrefabs.CircuitboardSecurityScannerName, value: 850f, minStock: 1, maxStockExclusive: 2, chance: 0.45f),
			TraderRegistrationHelper.CreateSell(SecurityCheckpointPrefabs.CircuitboardSecurityCheckpointName, value: 850f, minStock: 1, maxStockExclusive: 2, chance: 0.45f),
			TraderRegistrationHelper.CreateSell(SecurityCheckpointPrefabs.KitSecurityCheckpointChipName, value: 900f, minStock: 1, maxStockExclusive: 2, chance: 0.40f),
			TraderRegistrationHelper.CreateSell(MarineEquipmentPrefabs.SecurityHelmetName, value: 1700f, minStock: 1, maxStockExclusive: 2, chance: 0.45f),
			TraderRegistrationHelper.CreateSell(MarineEquipmentPrefabs.SecurityArmorName, value: 2600f, minStock: 1, maxStockExclusive: 2, chance: 0.45f),
			TraderRegistrationHelper.CreateSell(AuthorisedPersonnelPrefabs.AccessCardCrackerName, value: 1600f, minStock: 1, maxStockExclusive: 3, chance: 0.70f),
			TraderRegistrationHelper.CreateSell(AuthorisedPersonnelPrefabs.CartridgeCrackingName, value: 2800f, minStock: 1, maxStockExclusive: 2, chance: 0.55f)
		};

		if (AuthorisedPersonnelConfig.RestrictExplosivesToSecurity) {
			sells.Add(TraderRegistrationHelper.CreateSell("ItemMiningCharge", value: 850f, minStock: 1, maxStockExclusive: 3, chance: 0.65f));
			sells.Add(TraderRegistrationHelper.CreateSell("ItemExplosive", value: 1600f, minStock: 1, maxStockExclusive: 3, chance: 0.50f));
			sells.Add(TraderRegistrationHelper.CreateSell("ItemRemoteDetonator", value: 1100f, minStock: 1, maxStockExclusive: 2, chance: 0.55f));
		}

		if (AuthorisedPersonnelConfig.RestrictMusicMachinesToContraband) {
			sells.Add(TraderRegistrationHelper.CreateSell("ItemKitMusicMachines", value: 1100f, minStock: 1, maxStockExclusive: 3, chance: 0.75f));
			sells.Add(TraderRegistrationHelper.CreateSell("ItemSoundCartridgeBass", value: 320f, minStock: 1, maxStockExclusive: 3, chance: 0.70f));
			sells.Add(TraderRegistrationHelper.CreateSell("ItemSoundCartridgeDrums", value: 320f, minStock: 1, maxStockExclusive: 3, chance: 0.70f));
			sells.Add(TraderRegistrationHelper.CreateSell("ItemSoundCartridgeLeads", value: 320f, minStock: 1, maxStockExclusive: 3, chance: 0.70f));
			sells.Add(TraderRegistrationHelper.CreateSell("ItemSoundCartridgeSynth", value: 320f, minStock: 1, maxStockExclusive: 3, chance: 0.70f));
			// CozyLiving stocks ItemContrabandFirmwareDisk itself when merged; only add it here when standalone.
			if (ContrabandMusicFirmware.IsStandaloneActive) {
				sells.Add(TraderRegistrationHelper.CreateSell(ContrabandMusicFirmware.FirmwareDiskPrefabName, value: 4200f, minStock: 1, maxStockExclusive: 2, chance: 0.30f));
			}
		}

		if (AuthorisedPersonnelConfig.RestrictSecurityPrinterToFirmware) {
			sells.Add(TraderRegistrationHelper.CreateSell(AutolatheSecurityFirmware.SecurityPrinterKitPrefabName, value: 3200f, minStock: 1, maxStockExclusive: 2, chance: 0.45f));
			sells.Add(TraderRegistrationHelper.CreateSell(AutolatheSecurityFirmware.BootlegDiskPrefabName, value: 4800f, minStock: 1, maxStockExclusive: 2, chance: 0.35f));
		}

		TraderRegistrationHelper.EnsureRegisteredOrMerge(new TraderRegistrationOptions {
			TraderId = TraderRegistrationHelper.SharedSmugglerTraderId,
			SlotTypes = SmallPadSlots,
			Names = SmugglerNames,
			Sells = sells,
			VanillaBuyIds = SmugglerBuyIds,
			LogInfo = static msg => AuthorisedPersonnelPlugin.Log?.LogInfo(msg),
			LogError = static msg => AuthorisedPersonnelPlugin.Log?.LogError(msg)
		});
	}
}
