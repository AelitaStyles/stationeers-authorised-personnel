// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Api;
using AuthorisedPersonnel.Networking;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Restraints;

/// <summary>Single discovered item returned to the frisking officer for selective inspection or confiscation.</summary>
public struct FriskFoundItem {
	/// <summary>Reference ID of the item on the restrained player.</summary>
	public long ItemId { get; set; }

	/// <summary>Human-readable display name.</summary>
	public string DisplayName { get; set; }

	/// <summary>Short location label (Hands, Belt, Uniform, Backpack, Face).</summary>
	public string SlotLabel { get; set; }

	/// <summary>Why the item surfaced during the frisk.</summary>
	public FriskItemKind Kind { get; set; }
}

/// <summary>Authoritative server outcome of frisking a restrained <see cref="Human"/>.</summary>
internal sealed class FriskOutcome {
	/// <summary>Reference ID of the frisked player.</summary>
	public long TargetHumanId;
	/// <summary>Display name of the frisked player.</summary>
	public string TargetName = string.Empty;
	/// <summary>Number of contraband items dropped onto the ground.</summary>
	public int DroppedToFloorCount;
	/// <summary>Number of contraband items stowed into the officer's held container.</summary>
	public int PlacedInContainerCount;
	/// <summary>Display names of all auto-confiscated contraband items.</summary>
	public string[] ConfiscatedNames = Array.Empty<string>();
	/// <summary>Discovered credentials, licensed items, and trouble items offered in the selective modal.</summary>
	public FriskFoundItem[] ModalItems = Array.Empty<FriskFoundItem>();
	/// <summary>When <c>true</c>, the client shows only a toast and skips opening the inspection modal.</summary>
	public bool SkipModal;
}

/// <summary>
/// Server-authoritative frisk evaluation and item transfer engine for handcuffed players.
/// Auto-confiscates unauthorised contraband (to a held container or the floor) while preserving
/// loaded attachments, applying deterministic concealment rolls, and surfacing licences,
/// credentials, licensed contraband, and breakout tools for selective inspection.
/// </summary>
internal static class HandcuffFriskEngine {
	private const float FriskReachPaddingMeters = 0.6f;

	/// <summary>Returns <c>true</c> when <paramref name="officer"/> may currently frisk <paramref name="target"/>.</summary>
	public static bool CanFrisk(Human officer, Human target) {
		if (!officer.IsAlive() || officer.IsDead || !target.IsAlive() || target.IsDead) {
			return false;
		}
		if (officer == target || HandcuffManager.IsCuffed(officer) || !HandcuffManager.IsCuffed(target)) {
			return false;
		}
		return Vector3.Distance(officer.Position, target.Position) <= HandcuffManager.MaxApplyDistanceMeters + FriskReachPaddingMeters;
	}

	/// <summary>
	/// Authoritatively frisks <paramref name="target"/> on behalf of <paramref name="officer"/>.
	/// Auto-drops discovered unauthorised contraband (or stows it into <paramref name="heldContainer"/>)
	/// and returns remaining discovered credentials, licensed items, and trouble items.
	/// </summary>
	public static FriskOutcome ExecuteFriskServer(Human officer, Human target, DynamicThing heldContainer) {
		if (!GameManager.RunSimulation || !CanFrisk(officer, target) || !HandcuffManager.TryGetRecord(target, out HandcuffRecord rec)) {
			return null;
		}

		DynamicThing validContainer = ValidateHeldContainer(officer, heldContainer);
		List<DynamicThing> toConfiscate = new();
		List<FriskFoundItem> modalItems = new();
		ScanTargetInventory(officer, target, rec, toConfiscate, modalItems);

		List<string> confiscatedNames = new(toConfiscate.Count);
		int placedInContainer = 0;
		int droppedToFloor = 0;
		for (int i = 0; i < toConfiscate.Count; i++) {
			DynamicThing item = toConfiscate[i];
			if (!item.IsAlive() || item.RootParentHuman != target) {
				continue;
			}
			confiscatedNames.Add(FormatItemName(item));
			if (TryMoveToContainer(item, validContainer)) {
				placedInContainer++;
			} else {
				DropItemNear(item, target, i);
				droppedToFloor++;
			}
		}

		return new FriskOutcome {
			TargetHumanId = target.ReferenceId,
			TargetName = !string.IsNullOrEmpty(target.DisplayName) ? target.DisplayName : "Suspect",
			DroppedToFloorCount = droppedToFloor,
			PlacedInContainerCount = placedInContainer,
			ConfiscatedNames = confiscatedNames.ToArray(),
			ModalItems = modalItems.ToArray(),
			SkipModal = validContainer != null || modalItems.Count == 0
		};
	}

	/// <summary>
	/// Authoritatively takes or drops a single frisk-discovered item from <paramref name="target"/>
	/// when requested from the officer's Frisk Results modal, then returns the refreshed item list.
	/// </summary>
	public static FriskOutcome ExecuteModalItemActionServer(
		Human officer,
		Human target,
		long itemId,
		bool takeToHand,
		DynamicThing heldContainer
	) {
		if (!GameManager.RunSimulation || !CanFrisk(officer, target) || !HandcuffManager.TryGetRecord(target, out HandcuffRecord rec)) {
			return null;
		}

		if (TryResolveAllowedFriskItem(officer, target, rec, itemId, out DynamicThing item)) {
			if (takeToHand) {
				MoveItemToOfficerOrFloor(item, officer, ValidateHeldContainer(officer, heldContainer));
			} else {
				DropItemNear(item, target, 0);
			}
		}

		return BuildModalSnapshotServer(officer, target, rec);
	}

	/// <summary>Builds a refreshed list of remaining modal items on <paramref name="target"/> without dropping anything new.</summary>
	private static FriskOutcome BuildModalSnapshotServer(Human officer, Human target, HandcuffRecord rec) {
		List<DynamicThing> ignoredAutoDrop = new();
		List<FriskFoundItem> remaining = new();
		ScanTargetInventory(officer, target, rec, ignoredAutoDrop, remaining);
		return new FriskOutcome {
			TargetHumanId = target.ReferenceId,
			TargetName = !string.IsNullOrEmpty(target.DisplayName) ? target.DisplayName : "Suspect",
			ModalItems = remaining.ToArray(),
			SkipModal = false
		};
	}

	/// <summary>Traverses the target's outer, wearable, and backpack slots while skipping life-support EVA suit internals.</summary>
	private static void ScanTargetInventory(
		Human officer,
		Human target,
		HandcuffRecord rec,
		List<DynamicThing> autoDrop,
		List<FriskFoundItem> modalItems
	) {
		HashSet<int> visited = new();
		ScanSlot(target.LeftHandSlot, "Hands", FriskSlotExposure.Exposed, false, officer, target, rec, visited, autoDrop, modalItems);
		ScanSlot(target.RightHandSlot, "Hands", FriskSlotExposure.Exposed, false, officer, target, rec, visited, autoDrop, modalItems);
		ScanSlot(target.ToolbeltSlot, "Belt", FriskSlotExposure.Exposed, true, officer, target, rec, visited, autoDrop, modalItems);
		ScanSlot(target.UniformSlot, "Uniform", FriskSlotExposure.Stashed, true, officer, target, rec, visited, autoDrop, modalItems);
		ScanSlot(target.BackpackSlot, "Backpack", FriskSlotExposure.Stashed, true, officer, target, rec, visited, autoDrop, modalItems);
		ScanSlot(target.GlassesSlot, "Face", FriskSlotExposure.Exposed, false, officer, target, rec, visited, autoDrop, modalItems);

		// Never strip the EVA suit itself or its life-support slots; only check a worn backpack/pack mounted on Suit.BackSlot.
		if (target.SuitSlot?.Get() is SuitBase suit && suit.BackSlot != null) {
			ScanSlot(suit.BackSlot, "Backpack", FriskSlotExposure.Stashed, true, officer, target, rec, visited, autoDrop, modalItems);
		}
	}

	/// <summary>Inspects either the occupant of <paramref name="slot"/> directly or the contents inside a worn garment/pack.</summary>
	private static void ScanSlot(
		Slot slot,
		string slotLabel,
		FriskSlotExposure baseExposure,
		bool isWearableContainerSlot,
		Human officer,
		Human target,
		HandcuffRecord rec,
		HashSet<int> visited,
		List<DynamicThing> autoDrop,
		List<FriskFoundItem> modalItems
	) {
		DynamicThing occupant = slot?.Get();
		if (!occupant.IsAlive() || occupant is Organ) {
			return;
		}
		if (isWearableContainerSlot) {
			// Inspect items inside the worn belt, uniform, or backpack rather than stripping the garment itself.
			ScanChildSlots(occupant, slotLabel, baseExposure, officer, target, rec, visited, autoDrop, modalItems);
			return;
		}
		InspectItem(occupant, slotLabel, baseExposure, officer, target, rec, visited, autoDrop, modalItems);
	}

	/// <summary>Iterates over all non-organ child items inside <paramref name="container"/>.</summary>
	private static void ScanChildSlots(
		Thing container,
		string slotLabel,
		FriskSlotExposure childExposure,
		Human officer,
		Human target,
		HandcuffRecord rec,
		HashSet<int> visited,
		List<DynamicThing> autoDrop,
		List<FriskFoundItem> modalItems
	) {
		if (!container.IsAlive() || container.Slots == null) {
			return;
		}
		for (int i = 0; i < container.Slots.Count; i++) {
			DynamicThing child = container.Slots[i]?.Get();
			if (child.IsAlive() && child is not Organ) {
				InspectItem(child, slotLabel, childExposure, officer, target, rec, visited, autoDrop, modalItems);
			}
		}
	}

	/// <summary>Applies concealment rolls and classifies <paramref name="item"/> into auto-confiscation or modal inspection lists.</summary>
	private static void InspectItem(
		DynamicThing item,
		string slotLabel,
		FriskSlotExposure exposure,
		Human officer,
		Human target,
		HandcuffRecord rec,
		HashSet<int> visited,
		List<DynamicThing> autoDrop,
		List<FriskFoundItem> modalItems
	) {
		if (!item.IsAlive() || !visited.Add(item.GetInstanceID())) {
			return;
		}

		ContrabandRule rule = ContrabandApi.GetRule(item);
		if (!rule.IsFriskRelevant) {
			ScanChildSlots(item, slotLabel, FriskSlotExposure.DeepNested, officer, target, rec, visited, autoDrop, modalItems);
			return;
		}

		if (FriskConcealment.ShouldMiss(rec.FriskSeed, officer.ReferenceId, item.ReferenceId, rule.IsConcealable, exposure, rec.RevealedByScanner)) {
			return;
		}

		if (ShouldAutoConfiscate(target, item, rule)) {
			autoDrop.Add(item);
			// Keep attached children (e.g. a loaded magazine inside a pistol) together with the dropped parent.
			return;
		}

		FriskItemKind kind = rule.Policy == ContrabandPolicy.ConditionalContraband
			? FriskItemKind.LicensedContraband
			: rule.FriskKind;

		modalItems.Add(new FriskFoundItem {
			ItemId = item.ReferenceId,
			DisplayName = FormatItemName(item),
			SlotLabel = slotLabel,
			Kind = kind
		});

		// Still inspect nested slots of non-dropped containers (for example a cracking cartridge inside a tablet).
		ScanChildSlots(item, slotLabel, FriskSlotExposure.DeepNested, officer, target, rec, visited, autoDrop, modalItems);
	}

	/// <summary>Returns <c>true</c> when <paramref name="item"/> is unauthorised contraband that should be confiscated immediately.</summary>
	private static bool ShouldAutoConfiscate(Human target, DynamicThing item, ContrabandRule rule) {
		if (rule.Policy == ContrabandPolicy.AlwaysContraband) {
			return true;
		}
		if (rule.Policy == ContrabandPolicy.ConditionalContraband) {
			return !ContrabandApi.IsExemptFor(target, item);
		}
		return false;
	}

	/// <summary>Verifies that <paramref name="itemId"/> belongs to <paramref name="target"/> and is discovered by <paramref name="officer"/>'s frisk.</summary>
	private static bool TryResolveAllowedFriskItem(
		Human officer,
		Human target,
		HandcuffRecord rec,
		long itemId,
		out DynamicThing resolved
	) {
		resolved = null;
		if (itemId <= 0L || !ThingLifetime.TryFindAlive(itemId, out DynamicThing candidate)) {
			return false;
		}
		if (candidate is Organ || candidate.RootParentHuman != target) {
			return false;
		}

		List<DynamicThing> autoDrop = new();
		List<FriskFoundItem> modalItems = new();
		ScanTargetInventory(officer, target, rec, autoDrop, modalItems);

		for (int i = 0; i < modalItems.Count; i++) {
			if (modalItems[i].ItemId == itemId) {
				resolved = candidate;
				return true;
			}
		}
		for (int i = 0; i < autoDrop.Count; i++) {
			if (autoDrop[i].ReferenceId == itemId) {
				resolved = candidate;
				return true;
			}
		}
		return false;
	}

	/// <summary>Returns <c>true</c> when <paramref name="item"/> is a general-purpose storage container (box, backpack, belt, etc.).</summary>
	public static bool IsStorageContainer(DynamicThing item) {
		if (!item.IsAlive() || !item.HasSlots || item.Slots == null || item is Constructor or MultiConstructor or AuthoringTool) {
			return false;
		}
		for (int i = 0; i < item.Slots.Count; i++) {
			Slot slot = item.Slots[i];
			if (slot != null && slot.Type == Slot.Class.None) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Returns <paramref name="container"/> only when it is a general storage container held in <paramref name="officer"/>'s hands.</summary>
	private static DynamicThing ValidateHeldContainer(Human officer, DynamicThing container) {
		if (!IsStorageContainer(container) || container.RootParentHuman != officer) {
			return null;
		}
		return container.ParentSlot == officer.LeftHandSlot || container.ParentSlot == officer.RightHandSlot
			? container
			: null;
	}

	/// <summary>Attempts to move <paramref name="item"/> into the first compatible empty slot of <paramref name="container"/>.</summary>
	private static bool TryMoveToContainer(DynamicThing item, DynamicThing container) {
		if (!container.IsAlive() || container.Slots == null) {
			return false;
		}
		for (int i = 0; i < container.Slots.Count; i++) {
			Slot slot = container.Slots[i];
			if (slot != null && slot.IsEmpty() && Slot.AllowMove(item, slot)) {
				OnServer.MoveToSlot(item, slot);
				return true;
			}
		}
		return false;
	}

	/// <summary>Moves a selectively taken item into the officer's held container, hands, or onto the floor at their feet.</summary>
	private static void MoveItemToOfficerOrFloor(DynamicThing item, Human officer, DynamicThing heldContainer) {
		if (TryMoveToContainer(item, heldContainer)) {
			return;
		}
		if (TryMoveToSlot(item, officer.RightHandSlot) || TryMoveToSlot(item, officer.LeftHandSlot)) {
			return;
		}
		DropItemNear(item, officer, 0);
	}

	/// <summary>Attempts to place <paramref name="item"/> into <paramref name="slot"/> if empty and allowed.</summary>
	private static bool TryMoveToSlot(DynamicThing item, Slot slot) {
		if (slot == null || !slot.IsEmpty() || !Slot.AllowMove(item, slot)) {
			return false;
		}
		OnServer.MoveToSlot(item, slot);
		return true;
	}

	/// <summary>Drops <paramref name="item"/> onto the ground cleanly clear of <paramref name="owner"/>'s collider.</summary>
	private static void DropItemNear(DynamicThing item, Human owner, int spreadIndex) {
		OnServer.MoveToWorld(item, HandcuffDropHelper.ResolveSafeDropPosition(owner, spreadIndex), Quaternion.identity);
	}

	/// <summary>Returns a non-empty display label for <paramref name="thing"/>.</summary>
	private static string FormatItemName(Thing thing) {
		if (!string.IsNullOrEmpty(thing.DisplayName)) {
			return thing.DisplayName;
		}
		return !string.IsNullOrEmpty(thing.PrefabName) ? thing.PrefabName : "Item";
	}
}
