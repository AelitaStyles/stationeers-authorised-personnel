// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Weapons;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Api;

/// <summary>
/// Public mod-interoperability API for registering and querying contraband and frisk-visible items
/// used by AuthorisedPersonnel's walk-in <see cref="Structures.SecurityScanner"/> and handcuff frisking.
/// New registration methods use distinct names so reflection callers invoking <c>GetMethod("RegisterPrefab")</c>
/// without parameter types remain unambiguous.
/// </summary>
public static class ContrabandApi {
	private static readonly object SyncRoot = new();
	private static readonly List<Func<Human, Thing, bool>> ExemptionPredicates = new();

	/// <summary>Masks <paramref name="rawMask"/> to the valid <see cref="ContrabandCategory.All"/> bits.</summary>
	public static ContrabandCategory SanitiseMask(int rawMask) =>
		ContrabandRegistry.SanitiseMask(rawMask);

	/// <summary>Registers a per-player contraband exemption predicate (returns <c>true</c> when <paramref name="predicate"/> clears a conditional item for a player).</summary>
	public static void RegisterExemption(Func<Human, Thing, bool> predicate) {
		if (predicate == null) {
			return;
		}
		lock (SyncRoot) {
			if (!ExemptionPredicates.Contains(predicate)) {
				ExemptionPredicates.Add(predicate);
			}
		}
	}

	/// <summary>Unregisters a previously registered contraband exemption predicate.</summary>
	public static bool UnregisterExemption(Func<Human, Thing, bool> predicate) {
		if (predicate == null) {
			return false;
		}
		lock (SyncRoot) {
			return ExemptionPredicates.Remove(predicate);
		}
	}

	/// <summary>Registers an exact prefab name as conditional contraband under <see cref="ContrabandCategory.Other"/> (case-insensitive).</summary>
	public static void RegisterPrefab(string prefabName) =>
		ContrabandRegistry.RegisterPrefab(prefabName, ContrabandCategory.Other);

	/// <summary>Registers an exact prefab name as conditional contraband under <paramref name="category"/> (case-insensitive).</summary>
	public static void RegisterCategorisedPrefab(string prefabName, ContrabandCategory category) =>
		ContrabandRegistry.RegisterPrefab(prefabName, category);

	/// <summary>Registers an exact prefab name as unconditional contraband (ignores per-player exemptions).</summary>
	public static void RegisterAlwaysContrabandPrefab(string prefabName, ContrabandCategory category = ContrabandCategory.Other, bool concealable = false) =>
		ContrabandRegistry.RegisterPrefabRule(prefabName, ContrabandRule.Always(category, concealable));

	/// <summary>Reflection-friendly overload registering an exact prefab name as unconditional contraband using an integer category mask.</summary>
	public static void RegisterAlwaysContrabandPrefabRaw(string prefabName, int categoryMask, bool concealable) =>
		ContrabandRegistry.RegisterPrefabRule(prefabName, ContrabandRule.Always(SanitiseMask(categoryMask), concealable));

	/// <summary>Registers an exact prefab name as conditional contraband that honours per-player licence/exemption predicates on scanners.</summary>
	public static void RegisterConditionalContrabandPrefab(string prefabName, ContrabandCategory category = ContrabandCategory.Other, bool concealable = true) =>
		ContrabandRegistry.RegisterPrefabRule(prefabName, ContrabandRule.Conditional(category, concealable));

	/// <summary>Reflection-friendly overload registering an exact prefab name as conditional contraband using an integer category mask.</summary>
	public static void RegisterConditionalContrabandPrefabRaw(string prefabName, int categoryMask, bool concealable) =>
		ContrabandRegistry.RegisterPrefabRule(prefabName, ContrabandRule.Conditional(SanitiseMask(categoryMask), concealable));

	/// <summary>Registers an exact prefab name as non-contraband on scanners but surfaced during a manual frisk (such as licences, credentials, or breakout tools).</summary>
	public static void RegisterFriskItemPrefab(string prefabName, bool isCredential = false, bool concealable = false) =>
		ContrabandRegistry.RegisterPrefabRule(prefabName, ContrabandRule.Frisk(isCredential, concealable));

	/// <summary>Unregisters an exact prefab name from the registry.</summary>
	public static bool UnregisterPrefab(string prefabName) =>
		ContrabandRegistry.UnregisterPrefab(prefabName);

	/// <summary>Registers a prefab name prefix (wildcard <c>Prefix*</c>) as conditional contraband under <see cref="ContrabandCategory.Other"/> (case-insensitive).</summary>
	public static void RegisterPrefix(string prefabPrefix) =>
		ContrabandRegistry.RegisterPrefix(prefabPrefix, ContrabandCategory.Other);

	/// <summary>Registers a prefab name prefix (wildcard <c>Prefix*</c>) as conditional contraband under <paramref name="category"/> (case-insensitive).</summary>
	public static void RegisterCategorisedPrefix(string prefabPrefix, ContrabandCategory category) =>
		ContrabandRegistry.RegisterPrefix(prefabPrefix, category);

	/// <summary>Registers a prefab name prefix as unconditional contraband (ignores per-player exemptions).</summary>
	public static void RegisterAlwaysContrabandPrefix(string prefabPrefix, ContrabandCategory category = ContrabandCategory.Other, bool concealable = false) =>
		ContrabandRegistry.RegisterPrefixRule(prefabPrefix, ContrabandRule.Always(category, concealable));

	/// <summary>Registers a prefab name prefix as conditional contraband honouring per-player exemptions on scanners.</summary>
	public static void RegisterConditionalContrabandPrefix(string prefabPrefix, ContrabandCategory category = ContrabandCategory.Other, bool concealable = true) =>
		ContrabandRegistry.RegisterPrefixRule(prefabPrefix, ContrabandRule.Conditional(category, concealable));

	/// <summary>Registers a prefab name prefix as non-contraband on scanners but surfaced during a manual frisk.</summary>
	public static void RegisterFriskItemPrefix(string prefabPrefix, bool isCredential = false, bool concealable = false) =>
		ContrabandRegistry.RegisterPrefixRule(prefabPrefix, ContrabandRule.Frisk(isCredential, concealable));

	/// <summary>Unregisters a previously registered prefab prefix.</summary>
	public static bool UnregisterPrefix(string prefabPrefix) =>
		ContrabandRegistry.UnregisterPrefix(prefabPrefix);

	/// <summary>Resolves the full <see cref="ContrabandRule"/> for <paramref name="prefabName"/>.</summary>
	public static ContrabandRule GetPrefabRule(string prefabName) =>
		ContrabandRegistry.GetPrefabRule(prefabName);

	/// <summary>Resolves the scanner <see cref="ContrabandCategory"/> for <paramref name="prefabName"/>, or <see cref="ContrabandCategory.None"/> if not contraband.</summary>
	public static ContrabandCategory GetPrefabCategory(string prefabName) =>
		ContrabandRegistry.GetPrefabCategory(prefabName);

	/// <summary>Returns <c>true</c> if <paramref name="prefabName"/> matches any registered scanner contraband in <paramref name="enabledCategories"/>.</summary>
	public static bool IsContrabandPrefab(string prefabName, ContrabandCategory enabledCategories = ContrabandCategory.All) =>
		ContrabandRegistry.Matches(prefabName, enabledCategories);

	/// <summary>Resolves the full <see cref="ContrabandRule"/> of <paramref name="thing"/>.</summary>
	public static ContrabandRule GetRule(Thing thing) {
		if (!thing.IsAlive()) {
			return ContrabandRule.None;
		}
		ContrabandRule byName = ContrabandRegistry.GetPrefabRule(thing.PrefabName);
		if (byName.Policy != ContrabandPolicy.None) {
			return byName;
		}
		if (thing is Grenade) {
			return ContrabandRule.Always(ContrabandCategory.Explosives, concealable: true);
		}
		if (thing is ItemExplosive or ItemRemoteDetonator or Dynamite) {
			return ContrabandRule.Always(ContrabandCategory.Explosives, concealable: false);
		}
		if (thing is Injector && thing.PrefabName != null
			&& thing.PrefabName.IndexOf("Stun", StringComparison.OrdinalIgnoreCase) >= 0) {
			return ContrabandRule.Conditional(ContrabandCategory.StunAndRestraints, concealable: true);
		}
		return ContrabandRule.None;
	}

	/// <summary>Resolves the scanner <see cref="ContrabandCategory"/> of <paramref name="thing"/>, or <see cref="ContrabandCategory.None"/> if benign or frisk-only.</summary>
	public static ContrabandCategory GetCategory(Thing thing) {
		ContrabandRule rule = GetRule(thing);
		return rule.IsScannerContraband ? rule.Category : ContrabandCategory.None;
	}

	/// <summary>Returns <c>true</c> if <paramref name="thing"/> matches any scanner contraband category in <paramref name="enabledCategories"/>.</summary>
	public static bool IsContraband(Thing thing, ContrabandCategory enabledCategories = ContrabandCategory.All) =>
		enabledCategories != ContrabandCategory.None && (GetCategory(thing) & enabledCategories) != ContrabandCategory.None;

	/// <summary>Returns <c>true</c> if <paramref name="thing"/> should surface during a manual frisk (contraband or frisk-only item).</summary>
	public static bool IsFriskRelevant(Thing thing) => GetRule(thing).IsFriskRelevant;

	/// <summary>Returns <c>true</c> if <paramref name="thing"/> is currently cleared by a registered per-player exemption for <paramref name="human"/>.</summary>
	public static bool IsExemptFor(Human human, Thing thing) {
		if (!human.IsAlive() || !thing.IsAlive()) {
			return false;
		}
		Func<Human, Thing, bool>[] snapshot;
		lock (SyncRoot) {
			if (ExemptionPredicates.Count == 0) {
				return false;
			}
			snapshot = ExemptionPredicates.ToArray();
		}

		for (int i = 0; i < snapshot.Length; i++) {
			try {
				if (snapshot[i](human, thing)) {
					return true;
				}
			} catch {
				// Ignore faulty external predicates so security scans remain reliable.
			}
		}
		return false;
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="thing"/> is active scanner contraband for <paramref name="human"/>
	/// under <paramref name="enabledCategories"/>, honouring per-player exemptions only for conditional contraband.
	/// </summary>
	public static bool IsContrabandFor(Human human, Thing thing, ContrabandCategory enabledCategories = ContrabandCategory.All) {
		ContrabandRule rule = GetRule(thing);
		if (!rule.IsScannerContraband || (rule.Category & enabledCategories) == ContrabandCategory.None) {
			return false;
		}
		if (rule.Policy == ContrabandPolicy.AlwaysContraband || !human.IsAlive()) {
			return true;
		}
		return !IsExemptFor(human, thing);
	}

	/// <summary>Recursively scans every slot on <paramref name="human"/> for contraband matching <paramref name="enabledCategories"/>.</summary>
	public static bool HasContraband(Human human, ContrabandCategory enabledCategories = ContrabandCategory.All) =>
		enabledCategories != ContrabandCategory.None
		&& InventoryTraversal.Any(human, thing => IsContrabandFor(human, thing, enabledCategories));

	/// <summary>Recursively collects display names of all contraband items carried by <paramref name="human"/> matching <paramref name="enabledCategories"/>.</summary>
	public static void FindContraband(Human human, List<string> results, ContrabandCategory enabledCategories = ContrabandCategory.All) {
		if (!human.IsAlive() || results == null || enabledCategories == ContrabandCategory.None) {
			return;
		}
		List<Thing> matches = new();
		InventoryTraversal.Collect(human, thing => IsContrabandFor(human, thing, enabledCategories), matches);
		for (int i = 0; i < matches.Count; i++) {
			Thing thing = matches[i];
			string label = !string.IsNullOrEmpty(thing.DisplayName) ? thing.DisplayName : thing.PrefabName;
			if (!string.IsNullOrEmpty(label)) {
				results.Add(label);
			}
		}
	}
}
