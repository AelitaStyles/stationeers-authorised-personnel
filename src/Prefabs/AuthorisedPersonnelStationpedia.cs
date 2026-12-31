// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Compat;
using AuthorisedPersonnel.Trading;
using Stationeers.PrefabKit;

namespace AuthorisedPersonnel.Prefabs;

/// <summary>
/// Registers AuthorisedPersonnel's in-game Stationpedia guides covering CHAC security gear
/// and MkII access control, contraband checkpoints and orbital traders, and ODA outpost claims.
/// </summary>
internal static class AuthorisedPersonnelStationpedia {
	/// <summary>Stationpedia page key for the Station Security &amp; Access Control guide.</summary>
	public const string AccessAndEquipmentKey = "AuthorisedPersonnelAccessAndEquipmentGuide";

	/// <summary>Stationpedia page title for the Station Security &amp; Access Control guide.</summary>
	public const string AccessAndEquipmentTitle = "Station Security & Access Control";

	/// <summary>Stationpedia link token pointing to the Station Security &amp; Access Control guide.</summary>
	public const string AccessAndEquipmentGuideLink = "{LINK:" + AccessAndEquipmentKey + ";" + AccessAndEquipmentTitle + "}";

	/// <summary>Stationpedia page key for the Security Scanners, Traders &amp; Firmware guide.</summary>
	public const string ScannersAndTradersKey = "AuthorisedPersonnelScannersAndTradersGuide";

	/// <summary>Stationpedia page title for the Security Scanners, Traders &amp; Firmware guide.</summary>
	public const string ScannersAndTradersTitle = "Security Scanners, Traders & Firmware";

	/// <summary>Stationpedia link token pointing to the Security Scanners, Traders &amp; Firmware guide.</summary>
	public const string ScannersAndTradersGuideLink = "{LINK:" + ScannersAndTradersKey + ";" + ScannersAndTradersTitle + "}";

	/// <summary>Stationpedia page key for the ODA Outpost Registry &amp; Claims guide.</summary>
	public const string AreaClaimsKey = "AuthorisedPersonnelAreaClaimsGuide";

	/// <summary>Stationpedia page title for the ODA Outpost Registry &amp; Claims guide.</summary>
	public const string AreaClaimsTitle = "ODA Outpost Registry & Claims";

	/// <summary>Stationpedia link token pointing to the ODA Outpost Registry &amp; Claims guide.</summary>
	public const string AreaClaimsGuideLink = "{LINK:" + AreaClaimsKey + ";" + AreaClaimsTitle + "}";

	private const string CozyRadioBoardPrefabName = "CircuitboardRadio";
	private const string CozyContrabandGuideKey = "CozyLivingContrabandGuidePage";

	/// <summary>Registers all three in-universe Stationpedia guides on non-headless clients.</summary>
	public static void Register() {
		if (GameManager.IsBatchMode) {
			return;
		}

		PrefabStationpedia.RegisterGuide(
			AccessAndEquipmentKey,
			AccessAndEquipmentTitle,
			BuildAccessAndEquipmentGuide,
			importantPage: true,
			sortPriority: 10
		);

		PrefabStationpedia.RegisterGuide(
			ScannersAndTradersKey,
			ScannersAndTradersTitle,
			BuildScannersAndTradersGuide,
			importantPage: true,
			sortPriority: 11
		);

		PrefabStationpedia.RegisterGuide(
			AreaClaimsKey,
			AreaClaimsTitle,
			BuildAreaClaimsGuide,
			importantPage: true,
			sortPriority: 12
		);
	}

	private static string BuildAccessAndEquipmentGuide() {
		StringBuilder sb = new();
		sb.AppendLine("As smuggling of unsanctioned gear spread between {LINK:Stationeers;Stationeers Program} outposts, the {LINK:ODA;ODA} partnered with {LINK:CHAC;CHAC} to sell law enforcement hardware to licensed personnel, encouraging outposts to run their own sheriffs' offices.");
		sb.AppendLine();
		sb.Append("CHAC's printable, parts-sharing hardware is cheap to arm an outpost with and just as common on the black market. See ")
			.Append(ScannersAndTradersGuideLink)
			.Append(" for supply and contraband screening, or ")
			.Append(AreaClaimsGuideLink)
			.AppendLine(" for ODA outpost registration.");
		sb.AppendLine();
		AppendAccessControlSection(sb);
		sb.AppendLine();
		AppendPrinterAndCrackingSection(sb);
		sb.AppendLine();
		AppendWeaponsAndRestraintsSection(sb);
		sb.AppendLine();
		AppendArmourSection(sb);
		return sb.ToString().TrimEnd();
	}

	private static void AppendAccessControlSection(StringBuilder sb) {
		sb.AppendLine("<b>MkII Access Cards & Wildcard Locks</b>");
		sb.Append("- ").Append(ThingLink(AuthorisedPersonnelPrefabs.AccessCardMkIIName, "Access Card (MkII)"))
			.AppendLine(": Stores a six-digit Issuer-Badge ID (00-0000) with an optional day expiry. Expired cards fail silently. Spray-painting changes appearance only; IC10 reads the ID on Setting and expiry day on Mode.");
		sb.AppendLine("- <b>Wildcard Locks:</b> Access-capable devices accept separate Admin and User six-character masks (such as 04-****, 04-12**, or 04-1201). Users operate the device; Admins edit or clear the lock. Devices without an MkII lock continue accepting standard colour cards.");
		if (DelightfulDiegeticsCompat.IsInstalled) {
			sb.Append("- Configure device locks using a tablet fitted with ")
				.Append(ThingLink("CartridgeAccessController", "Cartridge (Access Controller)"))
				.AppendLine(".");
		} else {
			sb.Append("- Configure device locks with ")
				.Append(ThingLink(AuthorisedPersonnelPrefabs.CartridgeAccessControllerMkIIName, "Cartridge (Access Controller MkII)"))
				.AppendLine(" in a Tablet.");
		}
	}

	private static void AppendPrinterAndCrackingSection(StringBuilder sb) {
		sb.AppendLine("<b>Security Printer</b>");
		sb.Append("- Shift+Interact on a ").Append(ThingLink("StructureSecurityPrinter", "Security Printer"));
		if (DelightfulDiegeticsCompat.IsInstalled) {
			sb.Append(" (or use its front card encoder strip)");
		}
		sb.AppendLine(" to set badge ID, expiry day, and auto-increment.");
		sb.Append("- Use an existing ").Append(ThingLink(AuthorisedPersonnelPrefabs.AccessCardMkIIName, "Access Card (MkII)"))
			.AppendLine(" on a powered printer to re-encode it without spending ingots. IC10 reads and writes Setting (ID) and Mode (expiry day).");
		sb.AppendLine();

		sb.AppendLine("<b>ID Cracking Hardware</b>");
		sb.Append("- Unsanctioned bypass kits pair an ").Append(ThingLink("ItemIntegratedCircuit10", "Integrated Circuit (IC10)"))
			.Append(" and ").Append(ThingLink(AuthorisedPersonnelPrefabs.CartridgeCrackingName, "Cartridge (ID Cracker)"))
			.Append(" inside an ").Append(ThingLink("ItemAdvancedTablet", "Advanced Tablet"))
			.Append(", with a ").Append(ThingLink(AuthorisedPersonnelPrefabs.AccessCardCrackerName, "Cracking Card"))
			.AppendLine(" held in the other hand.");
		sb.AppendLine("- Write candidate IDs to d4/d5 Setting. Read db Setting (0 none, 1 User, 2 Admin), Ratio (matched ID), and Mode (cloned ID).");
		sb.Append("- Scan while holding an ").Append(ThingLink(AuthorisedPersonnelPrefabs.AccessCardMkIIName, "Access Card (MkII)"))
			.Append(" to clone it into memory; scan with a ").Append(ThingLink(AuthorisedPersonnelPrefabs.AccessCardCrackerName, "Cracking Card"))
			.AppendLine(" to write the stored ID.");
	}

	private static void AppendWeaponsAndRestraintsSection(StringBuilder sb) {
		sb.AppendLine("<b>CHAC Weapons & Restraints</b>");
		sb.Append("- ").Append(ThingLink(SecurityWeaponPrefabs.SecurityBatonName, "Security Baton"))
			.AppendLine(": Unpowered CHAC baton (three hits to incapacitate). Fits in toolbelt slots.");
		sb.Append("- ").Append(ThingLink(SecurityWeaponPrefabs.TaserName, "Taser"))
			.Append(" / ").Append(ThingLink(SecurityWeaponPrefabs.TaserCartridgeName, "Taser Cartridge"))
			.AppendLine(": Battery-powered 12 m stun weapon with 5-shot cartridges, 2.5 s charge time, and rear LCD. Sparks ignite flammable gas, short in water, and drain Droid batteries.");
		sb.Append("- ").Append(ThingLink(SecurityWeaponPrefabs.SecurityPistolName, "Security Pistol"))
			.Append(" / ").Append(ThingLink(SecurityWeaponPrefabs.PistolMagazineName, "Pistol Magazine (18rd)"))
			.AppendLine(": Printable CHAC semi-auto pistol. Grazing metal hits ricochet; rounds damage glass, pipes, tanks, and suits, ignite flammable gas, and kick in low gravity.");
		sb.Append("- ").Append(ThingLink(HandcuffsPrefabs.HandcuffsName, "Handcuffs"))
			.AppendLine(": Hold primary to cuff (drops held items, locks inventory, blocks jump and jetpack, slows movement). Empty hand to escort or release; hold Right-Click to frisk (drops contraband to floor or held container and lists licences, cards, and tools; small stashed items can be missed on a pat-down but not by a Security Scanner); Shift+Interact to uncuff; hold Space after 1 to 5 minutes to slip free.");
	}

	private static void AppendArmourSection(StringBuilder sb) {
		sb.AppendLine("<b>Marine & Security Armour</b>");
		sb.Append("- ").Append(ThingLink("UniformMarine", "Marine Uniform"))
			.Append(", ").Append(ThingLink("ItemMarineHelmet", "Marine Helmet (Green)"))
			.Append(", ").Append(ThingLink(MarineEquipmentPrefabs.MarineHelmetBlackName, "Marine Helmet (Black)"))
			.Append(", ").Append(ThingLink(MarineEquipmentPrefabs.SecurityHelmetName, "Security Helmet"))
			.Append(", ").Append(ThingLink("ItemMarineBodyArmor", "Marine Armor (Green)"))
			.Append(", ").Append(ThingLink(MarineEquipmentPrefabs.MarineArmorBlackName, "Marine Armor (Black)"))
			.Append(", and ").Append(ThingLink(MarineEquipmentPrefabs.SecurityArmorName, "Security Armor"))
			.Append(" are fabricated on the ").Append(ThingLink("StructureSecurityPrinter", "Security Printer"))
			.AppendLine(".");
	}

	private static string BuildScannersAndTradersGuide() {
		StringBuilder sb = new();
		sb.Append("Buying law enforcement gear from {LINK:CHAC;CHAC} Security requires an {LINK:ODA;ODA} ")
			.Append(ThingLink(SecurityLicencePrefabs.SecurityLicenceName, "Security Licence"))
			.AppendLine(" and a pledge not to accept contraband. The ODA never built a way to enforce that clause, so licensed Stationeers promptly obtained official Security Printer firmware unlocks, dumped the images, and started selling bootleg copies through unregistered vessels.");
		sb.AppendLine();
		sb.Append("The ODA tried to close that gap with orbital outpost registration (see ")
			.Append(AreaClaimsGuideLink)
			.Append("). For weapons, MkII locks, and restraints, see ")
			.Append(AccessAndEquipmentGuideLink)
			.AppendLine(".");
		sb.AppendLine();
		AppendScannersSection(sb);
		sb.AppendLine();
		AppendTradersSection(sb);
		sb.AppendLine();
		AppendFabricatorControlsSection(sb);
		return sb.ToString().TrimEnd();
	}

	private static void AppendScannersSection(StringBuilder sb) {
		sb.AppendLine("<b>Security Scanners & Checkpoints</b>");
		sb.Append("- ").Append(ThingLink(SecurityScannerPrefabs.KitSecurityScannerName, "Kit (Security Scanner)"))
			.Append(" builds a ").Append(ThingLink(SecurityScannerPrefabs.ScannerName, "Security Scanner"))
			.AppendLine(" (25 W idle, 1000 W during an 8 s sweep) that screens every carried slot and container in the cell ahead.");
		sb.AppendLine("- <b>Categories (Ratio 0..63):</b> Firearms (1), Stun & Restraints (2), Explosives (4), Hacking & Firmware (8), Music & Media (16), Other (32). Configure per scanner on a Monitor console or via IC10.");
		sb.AppendLine("- <b>IC10 Logic:</b> Read Mode (0 Idle, 1 Scanning, 2 Clear, 3 Contraband), Setting (0/1/2), Quantity (count), Open (1 Clear), Activate, Ratio (filter mask). Write Activate to scan, ClearMemory to reset, Ratio to set the filter.");
		sb.Append("- Pair with ").Append(ThingLink(SecurityCheckpointPrefabs.CircuitboardSecurityCheckpointName, "Circuitboard (Security Scanner Control)"))
			.Append(" (walk-up Scan console) or ").Append(ThingLink(SecurityCheckpointPrefabs.KitSecurityCheckpointChipName, "Kit (Security Scanner Controller)"))
			.AppendLine(" (Split or Compact wall chips, linked with a Screwdriver) to interlock Entry and Exit doors.");
		sb.Append("- ").Append(ThingLink(SecurityScannerPrefabs.CircuitboardSecurityScannerName, "Circuitboard (Security Scanner Monitor)"))
			.AppendLine(": Remote scan and reset, contraband detection log, per-scanner filters, and MkII badge exemptions for station security.");
	}

	private static void AppendTradersSection(StringBuilder sb) {
		sb.AppendLine("<b>Orbital Traders</b>");
		sb.Append("- <b>CHAC Security</b> (small pad): Licensed {LINK:CHAC;CHAC} supplier operating under the {LINK:ODA;ODA} partnership. Buy and carry a ")
			.Append(ThingLink(SecurityLicencePrefabs.SecurityLicenceName, "Security Licence"))
			.Append(" (15,000 credits) to purchase security weapons, restraints, armour, scanners, and checkpoints");
		if (AuthorisedPersonnelConfig.RestrictExplosivesToSecurity && AuthorisedPersonnelConfig.RestrictSecurityPrinterToFirmware) {
			sb.Append(", plus restricted explosives and verified firmware");
		} else if (AuthorisedPersonnelConfig.RestrictExplosivesToSecurity) {
			sb.Append(", plus restricted explosives");
		} else if (AuthorisedPersonnelConfig.RestrictSecurityPrinterToFirmware) {
			sb.Append(", plus verified firmware");
		}
		sb.AppendLine(".");
		sb.Append("- <b>Unregistered Vessel</b> (small pad): Black-market freighter trading marked-up CHAC hardware, ID cracking rigs,");
		if (AuthorisedPersonnelConfig.RestrictMusicMachinesToContraband) {
			sb.Append(" unsanctioned music gear,");
		}
		if (AuthorisedPersonnelConfig.RestrictSecurityPrinterToFirmware) {
			sb.Append(" and bootleg firmware disks.");
		} else {
			sb.Append(" and contraband supplies.");
		}
		if (Prefab.Find<Thing>(CozyRadioBoardPrefabName) != null) {
			sb.Append(" Also carries frontier speakeasy hardware; see {LINK:")
				.Append(CozyContrabandGuideKey)
				.AppendLine(";Frontier Speakeasies & Contraband}.");
		} else {
			sb.AppendLine();
		}
	}

	private static void AppendFabricatorControlsSection(StringBuilder sb) {
		sb.AppendLine("<b>ODA Fabricator Controls</b>");
		if (AuthorisedPersonnelConfig.RestrictSecurityPrinterToFirmware) {
			sb.Append("- <b>Security Printer Firmware:</b> ")
				.Append(ThingLink(AutolatheSecurityFirmware.SecurityPrinterKitPrefabName, "Kit (Security Printer)"))
				.Append(" is firmware-locked off Autolathes until flashed (4 s on a powered Autolathe) with a CHAC ")
				.Append(ThingLink(AutolatheSecurityFirmware.VerifiedDiskPrefabName, "Security Printer Firmware Disk"))
				.Append(" or a black-market ")
				.Append(ThingLink(AutolatheSecurityFirmware.BootlegDiskPrefabName, "Bootleg Security Printer Firmware"))
				.AppendLine(".");
		} else {
			sb.Append("- <b>Security Printer Schematics:</b> Local Autolathes carry unlocked ")
				.Append(ThingLink(AutolatheSecurityFirmware.SecurityPrinterKitPrefabName, "Kit (Security Printer)"))
				.AppendLine(" schematics.");
		}

		if (AuthorisedPersonnelConfig.RestrictExplosivesToSecurity) {
			sb.Append("- <b>Munitions Control:</b> ")
				.Append(ThingLink("ItemMiningCharge", "Mining Charge")).Append(", ")
				.Append(ThingLink("ItemExplosive", "Demolition Charge")).Append(", and ")
				.Append(ThingLink("ItemRemoteDetonator", "Remote Detonator"))
				.Append(" are restricted to the ").Append(ThingLink("StructureSecurityPrinter", "Security Printer"))
				.AppendLine(" and orbital security or black-market traders.");
		}

		if (AuthorisedPersonnelConfig.RestrictMusicMachinesToContraband) {
			sb.Append("- <b>Anti-Distraction Directive:</b> ")
				.Append(ThingLink("ItemKitMusicMachines", "Kit (Music Machines)"))
				.Append(" and sound cartridges are locked off Electronics Printers until flashed (4.5 s on a powered printer) with ")
				.Append(ThingLink(ContrabandMusicFirmware.FirmwareDiskPrefabName, "Contraband Firmware Disk"))
				.AppendLine(".");
		}
	}

	private static string BuildAreaClaimsGuide() {
		StringBuilder sb = new();
		sb.AppendLine("After licensed Stationeers started selling bootleg {LINK:CHAC;CHAC} firmware copies, the {LINK:ODA;ODA} began pushing outposts to register via the ODA Relay in exchange for territorial protections. In theory this lets the ODA enforce licence terms; in practice enforcement was outsourced to CHAC, who worked out it pays better to play both sides.");
		sb.AppendLine();
		sb.Append("See ")
			.Append(ScannersAndTradersGuideLink)
			.Append(" for licensing and checkpoints, or ")
			.Append(AccessAndEquipmentGuideLink)
			.AppendLine(" for MkII badges and CHAC gear.");
		sb.AppendLine();
		AppendClaimSetupSection(sb);
		sb.AppendLine();
		AppendClaimProtectionsSection(sb);
		sb.AppendLine();
		AppendSubclaimsAndContestsSection(sb);
		return sb.ToString().TrimEnd();
	}

	private static void AppendClaimSetupSection(StringBuilder sb) {
		sb.AppendLine("<b>Registering an Outpost</b>");
		sb.Append("- Place three or more ").Append(ThingLink(ClaimPrefabs.KitClaimFlagName, "Kit (Claim Flag)"))
			.Append(" markers (up to ")
			.AppendFormat(CultureInfo.InvariantCulture, "{0:0}", AuthorisedPersonnelConfig.ClaimMaxFlagSpacingMeters)
			.Append(" m between adjacent flags) and assign a matching Claim ID to each with a ")
			.Append(ThingLink("ItemLabeller", "Labeller"))
			.AppendLine(".");
		sb.Append("- Install ").Append(ThingLink(ClaimPrefabs.MotherboardClaimName, "Motherboard (Claim)"))
			.Append(" in a powered ").Append(ThingLink("StructureComputer", "Computer"))
			.Append(" linked to a ").Append(ThingLink("StructureSatelliteDish", "Satellite Dish"))
			.AppendLine(" aimed at the <b>ODA Relay</b> (bearings appear on the Claim board and Comms Motherboard).");
		if (AuthorisedPersonnelConfig.ClaimPowerMultiplier > 0f) {
			sb.AppendLine("- Upkeep power scales with enclosed area. Overlapping perimeters cannot activate.");
		} else {
			sb.AppendLine("- Upkeep power is disabled. Overlapping perimeters cannot activate.");
		}
		sb.Append("- Power or relay loss triggers a ")
			.Append(FormatDuration(AuthorisedPersonnelConfig.ClaimGracePeriodSeconds))
			.AppendLine(" grace period before protection lapses.");
	}

	private static void AppendClaimProtectionsSection(StringBuilder sb) {
		sb.AppendLine("<b>Territorial Protections & Roster</b>");
		sb.Append("- Active claims block outsiders from building, dismantling, mining (including quarries and mining robots), firing weapons, planting explosives, ")
			.Append(FormatCanisterPolicyClause())
			.AppendLine("and cracking locks inside the perimeter.");
		sb.AppendLine("- Doors, devices, weather, and machinery damage are unaffected. Registered members build and operate normally.");
		sb.Append("- Manage members on the Members tab, or open registration so anyone carrying a matching ")
			.Append(ThingLink(AuthorisedPersonnelPrefabs.AccessCardMkIIName, "Access Card (MkII)"))
			.AppendLine(" can register at the Computer.");
	}

	private static void AppendSubclaimsAndContestsSection(StringBuilder sb) {
		sb.AppendLine("<b>Room Subclaims, Derelicts & Contests</b>");
		sb.AppendLine("- <b>Room Subclaims:</b> Lease sealed rooms via an MkII wildcard mask and optional expiry day. Tenants can build inside their leased space without removing perimeter walls; enable Allow Merge on two neighbouring rooms to let a shared tenant remove the wall between them.");
		float expiryDays = AuthorisedPersonnelConfig.ClaimInactivityExpiryDays;
		if (expiryDays > 0f) {
			sb.Append("- <b>Derelict Claims:</b> After ")
				.AppendFormat(CultureInfo.InvariantCulture, "{0:0.#}", expiryDays)
				.Append(" days without member activity, a claim becomes Derelict. Cracking the Claim Computer with a ")
				.Append(ThingLink(AuthorisedPersonnelPrefabs.CartridgeCrackingName, "Cartridge (ID Cracker)"))
				.AppendLine(" allows seizing or dissolving it.");
		}
		sb.AppendLine("- <b>Mutual Contests:</b> Two claims can enter a mutual Contest from the Relations tab. After a brief preparation window, weapon, explosive, and cracking protection drops on both claims; ceasefires lock during the opening phase and take a short countdown before restoring protection.");
	}

	private static string FormatCanisterPolicyClause() => AuthorisedPersonnelConfig.ClaimPortableCanisterPolicy switch {
		ClaimPortableCanisterPolicy.BlockAllOutsider => "rupturing portable gas canisters, ",
		ClaimPortableCanisterPolicy.AllowAll => string.Empty,
		_ => "rupturing imported portable gas canisters, "
	};

	private static string FormatDuration(float seconds) {
		if (seconds <= 0f) {
			return "0-second";
		}
		if (seconds >= 60f && seconds % 60f < 0.5f) {
			int minutes = (int)(seconds / 60f);
			return minutes == 1 ? "1-minute" : $"{minutes}-minute";
		}
		return $"{(int)seconds}-second";
	}

	private static string ThingLink(string prefabName, string fallbackLabel) =>
		PrefabStationpedia.ThingLink(prefabName, fallbackLabel);
}
