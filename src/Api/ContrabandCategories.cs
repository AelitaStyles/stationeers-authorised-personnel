// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace AuthorisedPersonnel.Api;

/// <summary>
/// Bitmask of contraband categories screened by a <c>SecurityScanner</c>.
/// </summary>
[Flags]
public enum ContrabandCategory : uint {
	/// <summary>No categories enabled (scanner passes all items).</summary>
	None = 0,

	/// <summary>Ballistic firearms and magazines (Security Pistol, Pistol Magazine).</summary>
	Firearms = 1u << 0,

	/// <summary>Non-lethal stun weapons, restraints, and stun chems (Taser, Baton, Handcuffs, Stun Pill/Injector).</summary>
	StunAndRestraints = 1u << 1,

	/// <summary>Mining charges, demolition charges, detonators, dynamite, and grenades.</summary>
	Explosives = 1u << 2,

	/// <summary>Access card crackers, cracking cartridges, and bootleg/contraband firmware disks.</summary>
	HackingAndFirmware = 1u << 3,

	/// <summary>Vanilla music machines, step sequencers, and sound cartridges.</summary>
	MusicAndMedia = 1u << 4,

	/// <summary>Third-party contraband registered via single-argument <c>RegisterPrefab</c> or <c>RegisterPrefix</c>.</summary>
	Other = 1u << 5,

	/// <summary>All contraband categories enabled.</summary>
	All = Firearms | StunAndRestraints | Explosives | HackingAndFirmware | MusicAndMedia | Other
}

/// <summary>
/// Legal and frisk-screening policy for a registered item prefab or prefix.
/// </summary>
public enum ContrabandPolicy : byte {
	/// <summary>Not contraband and not surfaced during a manual frisk.</summary>
	None = 0,

	/// <summary>Always flagged as contraband on scanners (ignores per-player exemptions) and dropped on frisk.</summary>
	AlwaysContraband = 1,

	/// <summary>
	/// Contraband unless cleared by a per-player exemption (such as a licence or prescription).
	/// Still surfaces during a manual frisk of a cuffed player so officers can inspect credentials or disarm them.
	/// </summary>
	ConditionalContraband = 2,

	/// <summary>
	/// Never flagged as contraband by Security Scanners, but surfaced in a manual frisk
	/// (for example licences, access cards, and breakout tools).
	/// </summary>
	FriskOnly = 3
}

/// <summary>
/// Classification tag shown when an item is discovered during a manual frisk.
/// </summary>
public enum FriskItemKind : byte {
	/// <summary>Not relevant to a frisk.</summary>
	None = 0,

	/// <summary>Unauthorised contraband (dropped automatically during a frisk).</summary>
	Contraband = 1,

	/// <summary>Conditional contraband currently covered by a valid licence or exemption.</summary>
	LicensedContraband = 2,

	/// <summary>Licence, prescription, or access credential.</summary>
	Credential = 3,

	/// <summary>Non-contraband tool or device of security interest (e.g. crowbars, cutters, tablets).</summary>
	TroubleItem = 4
}

/// <summary>
/// Resolved contraband and frisk classification for a prefab or runtime item.
/// </summary>
public readonly struct ContrabandRule {
	/// <summary>Default benign rule for unregistered items.</summary>
	public static readonly ContrabandRule None = new(ContrabandCategory.None, ContrabandPolicy.None, FriskItemKind.None, false);

	/// <summary>Scanner contraband category (or <see cref="ContrabandCategory.None"/> for frisk-only items).</summary>
	public ContrabandCategory Category { get; }

	/// <summary>Whether the item is always contraband, conditionally contraband, frisk-only, or benign.</summary>
	public ContrabandPolicy Policy { get; }

	/// <summary>Frisk classification tag for UI display and drop behaviour.</summary>
	public FriskItemKind FriskKind { get; }

	/// <summary>Whether the item is small enough to carry a concealment miss chance during a manual pat-down.</summary>
	public bool IsConcealable { get; }

	/// <summary>True when this rule marks the item as scanner contraband (always or conditional).</summary>
	public bool IsScannerContraband =>
		Policy is ContrabandPolicy.AlwaysContraband or ContrabandPolicy.ConditionalContraband
		&& Category != ContrabandCategory.None;

	/// <summary>True when this rule causes the item to appear in a manual frisk.</summary>
	public bool IsFriskRelevant => Policy != ContrabandPolicy.None;

	/// <summary>Creates a resolved <see cref="ContrabandRule"/>.</summary>
	public ContrabandRule(
		ContrabandCategory category,
		ContrabandPolicy policy,
		FriskItemKind friskKind,
		bool isConcealable
	) {
		Category = category;
		Policy = policy;
		FriskKind = friskKind;
		IsConcealable = isConcealable;
	}

	/// <summary>Builds a rule for unconditional contraband.</summary>
	public static ContrabandRule Always(ContrabandCategory category, bool concealable = false) =>
		category == ContrabandCategory.None
			? None
			: new ContrabandRule(category & ContrabandCategory.All, ContrabandPolicy.AlwaysContraband, FriskItemKind.Contraband, concealable);

	/// <summary>Builds a rule for conditional/licensed contraband.</summary>
	public static ContrabandRule Conditional(ContrabandCategory category, bool concealable = true) =>
		category == ContrabandCategory.None
			? None
			: new ContrabandRule(category & ContrabandCategory.All, ContrabandPolicy.ConditionalContraband, FriskItemKind.Contraband, concealable);

	/// <summary>Builds a rule for non-contraband items surfaced during a frisk.</summary>
	public static ContrabandRule Frisk(bool isCredential, bool concealable) =>
		new(
			ContrabandCategory.None,
			ContrabandPolicy.FriskOnly,
			isCredential ? FriskItemKind.Credential : FriskItemKind.TroubleItem,
			concealable
		);
}

/// <summary>
/// Pure, Unity-independent registry mapping exact prefab names and prefixes to <see cref="ContrabandRule"/> entries.
/// </summary>
internal static class ContrabandRegistry {
	private static readonly object SyncRoot = new();

	private static readonly Dictionary<string, ContrabandRule> ExactPrefabs = new(StringComparer.OrdinalIgnoreCase) {
		// Conditional contraband: weapons, restraints, and stun chems (honour registered exemptions on scanners)
		["ItemSecurityPistol"] = ContrabandRule.Conditional(ContrabandCategory.Firearms, concealable: false),
		["ItemPistolMagazine"] = ContrabandRule.Conditional(ContrabandCategory.Firearms, concealable: true),
		["ItemTaser"] = ContrabandRule.Conditional(ContrabandCategory.StunAndRestraints, concealable: false),
		["ItemTaserCartridge"] = ContrabandRule.Conditional(ContrabandCategory.StunAndRestraints, concealable: true),
		["ItemSecurityBaton"] = ContrabandRule.Conditional(ContrabandCategory.StunAndRestraints, concealable: false),
		["ItemHandcuffs"] = ContrabandRule.Conditional(ContrabandCategory.StunAndRestraints, concealable: true),
		["ItemPillStun"] = ContrabandRule.Conditional(ContrabandCategory.StunAndRestraints, concealable: true),
		["ItemInjectorStun"] = ContrabandRule.Conditional(ContrabandCategory.StunAndRestraints, concealable: true),
		["ItemStunInjector"] = ContrabandRule.Conditional(ContrabandCategory.StunAndRestraints, concealable: true),

		// Always contraband: explosives, hacking gear, bootleg firmware, unauthorised music hardware
		["ItemMiningCharge"] = ContrabandRule.Always(ContrabandCategory.Explosives, concealable: false),
		["ItemExplosive"] = ContrabandRule.Always(ContrabandCategory.Explosives, concealable: false),
		["ItemDemolitionCharge"] = ContrabandRule.Always(ContrabandCategory.Explosives, concealable: false),
		["ItemRemoteDetonator"] = ContrabandRule.Always(ContrabandCategory.Explosives, concealable: false),
		["ItemDynamite"] = ContrabandRule.Always(ContrabandCategory.Explosives, concealable: false),
		["ItemGrenade"] = ContrabandRule.Always(ContrabandCategory.Explosives, concealable: true),
		["AccessCardCracker"] = ContrabandRule.Always(ContrabandCategory.HackingAndFirmware, concealable: true),
		["CartridgeCracking"] = ContrabandRule.Always(ContrabandCategory.HackingAndFirmware, concealable: true),
		["ItemContrabandFirmwareDisk"] = ContrabandRule.Always(ContrabandCategory.HackingAndFirmware, concealable: true),
		["ItemBootlegSecurityPrinterFirmwareDisk"] = ContrabandRule.Always(ContrabandCategory.HackingAndFirmware, concealable: true),
		["LogicStepSequencer8"] = ContrabandRule.Always(ContrabandCategory.MusicAndMedia, concealable: false),
		["ItemKitMusicMachines"] = ContrabandRule.Always(ContrabandCategory.MusicAndMedia, concealable: false),

		// Frisk-only credentials: never trip scanners, surfaced during a pat-down
		["ItemSecurityLicense"] = ContrabandRule.Frisk(isCredential: true, concealable: true),
		["AccessCardMkII"] = ContrabandRule.Frisk(isCredential: true, concealable: true),

		// Frisk-only trouble items: breakout/bypass tools and tablets
		["ItemCrowbar"] = ContrabandRule.Frisk(isCredential: false, concealable: false),
		["ItemAngleGrinder"] = ContrabandRule.Frisk(isCredential: false, concealable: false),
		["ItemWeldingTorch"] = ContrabandRule.Frisk(isCredential: false, concealable: false),
		["ItemDrill"] = ContrabandRule.Frisk(isCredential: false, concealable: false),
		["ItemHeavyDrill"] = ContrabandRule.Frisk(isCredential: false, concealable: false),
		["ItemWrench"] = ContrabandRule.Frisk(isCredential: false, concealable: false),
		["ItemTablet"] = ContrabandRule.Frisk(isCredential: false, concealable: false),
		["ItemAdvancedTablet"] = ContrabandRule.Frisk(isCredential: false, concealable: false),
		["ItemWireCutters"] = ContrabandRule.Frisk(isCredential: false, concealable: true),
		["ItemScrewdriver"] = ContrabandRule.Frisk(isCredential: false, concealable: true),
		["ItemLabeller"] = ContrabandRule.Frisk(isCredential: false, concealable: true)
	};

	private static readonly List<(string Prefix, ContrabandRule Rule)> PrefabPrefixes = new() {
		("ItemSoundCartridge", ContrabandRule.Always(ContrabandCategory.MusicAndMedia, concealable: true)),
		("AccessCard", ContrabandRule.Frisk(isCredential: true, concealable: true))
	};

	/// <summary>Masks <paramref name="rawMask"/> to the valid <see cref="ContrabandCategory.All"/> bits.</summary>
	public static ContrabandCategory SanitiseMask(int rawMask) =>
		(ContrabandCategory)(rawMask & (int)ContrabandCategory.All);

	/// <summary>Registers an exact prefab name under <paramref name="category"/> as conditional contraband.</summary>
	public static void RegisterPrefab(string prefabName, ContrabandCategory category) =>
		RegisterPrefabRule(prefabName, ContrabandRule.Conditional(category, concealable: true));

	/// <summary>Registers an exact prefab name with an explicit <see cref="ContrabandRule"/>.</summary>
	public static void RegisterPrefabRule(string prefabName, ContrabandRule rule) {
		if (string.IsNullOrWhiteSpace(prefabName) || rule.Policy == ContrabandPolicy.None) {
			return;
		}
		lock (SyncRoot) {
			ExactPrefabs[prefabName.Trim()] = rule;
		}
	}

	/// <summary>Unregisters an exact prefab name from the registry.</summary>
	public static bool UnregisterPrefab(string prefabName) {
		if (string.IsNullOrWhiteSpace(prefabName)) {
			return false;
		}
		lock (SyncRoot) {
			return ExactPrefabs.Remove(prefabName.Trim());
		}
	}

	/// <summary>Registers a prefab name prefix under <paramref name="category"/> as conditional contraband.</summary>
	public static void RegisterPrefix(string prefabPrefix, ContrabandCategory category) =>
		RegisterPrefixRule(prefabPrefix, ContrabandRule.Conditional(category, concealable: true));

	/// <summary>Registers a prefab name prefix with an explicit <see cref="ContrabandRule"/>.</summary>
	public static void RegisterPrefixRule(string prefabPrefix, ContrabandRule rule) {
		if (string.IsNullOrWhiteSpace(prefabPrefix) || rule.Policy == ContrabandPolicy.None) {
			return;
		}
		string trimmed = prefabPrefix.Trim();
		lock (SyncRoot) {
			for (int i = 0; i < PrefabPrefixes.Count; i++) {
				if (string.Equals(PrefabPrefixes[i].Prefix, trimmed, StringComparison.OrdinalIgnoreCase)) {
					PrefabPrefixes[i] = (trimmed, rule);
					return;
				}
			}
			PrefabPrefixes.Add((trimmed, rule));
		}
	}

	/// <summary>Unregisters a previously registered prefab prefix.</summary>
	public static bool UnregisterPrefix(string prefabPrefix) {
		if (string.IsNullOrWhiteSpace(prefabPrefix)) {
			return false;
		}
		string trimmed = prefabPrefix.Trim();
		lock (SyncRoot) {
			for (int i = 0; i < PrefabPrefixes.Count; i++) {
				if (string.Equals(PrefabPrefixes[i].Prefix, trimmed, StringComparison.OrdinalIgnoreCase)) {
					PrefabPrefixes.RemoveAt(i);
					return true;
				}
			}
		}
		return false;
	}

	/// <summary>Resolves the full <see cref="ContrabandRule"/> for <paramref name="prefabName"/>.</summary>
	public static ContrabandRule GetPrefabRule(string prefabName) {
		if (string.IsNullOrWhiteSpace(prefabName)) {
			return ContrabandRule.None;
		}
		string trimmed = prefabName.Trim();
		lock (SyncRoot) {
			if (ExactPrefabs.TryGetValue(trimmed, out ContrabandRule exact)) {
				return exact;
			}
			for (int i = 0; i < PrefabPrefixes.Count; i++) {
				if (trimmed.StartsWith(PrefabPrefixes[i].Prefix, StringComparison.OrdinalIgnoreCase)) {
					return PrefabPrefixes[i].Rule;
				}
			}
		}
		return ContrabandRule.None;
	}

	/// <summary>Resolves the scanner <see cref="ContrabandCategory"/> for <paramref name="prefabName"/>, or <see cref="ContrabandCategory.None"/>.</summary>
	public static ContrabandCategory GetPrefabCategory(string prefabName) {
		ContrabandRule rule = GetPrefabRule(prefabName);
		return rule.IsScannerContraband ? rule.Category : ContrabandCategory.None;
	}

	/// <summary>Returns <c>true</c> if <paramref name="prefabName"/> matches any registered scanner contraband in <paramref name="enabledCategories"/>.</summary>
	public static bool Matches(string prefabName, ContrabandCategory enabledCategories) =>
		enabledCategories != ContrabandCategory.None
		&& (GetPrefabCategory(prefabName) & enabledCategories) != ContrabandCategory.None;
}
