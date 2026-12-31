// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Prefabs;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Physical Security Licence card sold by CHAC Security. Carrying one in any inventory
/// slot (hands, uniform, backpack, belt, pockets, or containers) authorises licensed equipment
/// purchases from CHAC Security.
/// </summary>
public class SecurityLicence : Item {
	/// <summary>Returns <c>true</c> if <paramref name="human"/> carries a <see cref="SecurityLicense"/> in any slot.</summary>
	public static bool HasValidLicense(Human human) =>
		InventoryTraversal.Any(human, IsLicense);

	/// <summary>Returns <c>true</c> if <paramref name="thing"/> is a <see cref="SecurityLicense"/> instance or matching prefab.</summary>
	private static bool IsLicense(Thing thing) =>
		thing is SecurityLicence
		|| string.Equals(thing.PrefabName, SecurityLicencePrefabs.SecurityLicenceName, StringComparison.Ordinal);
}
