// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Items;
using AuthorisedPersonnel.Prefabs;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Access;

/// <summary>
/// Thread-safe runtime store mapping access-capable <see cref="Thing"/> reference IDs
/// to their dual-code <see cref="DeviceAccessRule"/> (Admin + User wildcard masks).
/// </summary>
public static class DeviceLockRegistry {
	/// <summary>Backed <see cref="ThingStateStore{T}"/> persisting MkII rules into <see cref="ThingSaveData.States"/> and join snapshots.</summary>
	internal static readonly ThingStateStore<DeviceAccessRule> Store = new(
		statePrefix: "AuthorisedPersonnel.DeviceLock:",
		defaultValue: DeviceAccessRule.Unlocked,
		isDefault: rule => !rule.HasLock,
		encode: rule => $"{rule.AdminMask.Pattern}|{rule.UserMask.Pattern}",
		tryDecode: TryDecodeRule
	);

	/// <summary>Returns the active MkII rule for <paramref name="thing"/>, or <see cref="DeviceAccessRule.Unlocked"/>.</summary>
	public static DeviceAccessRule GetRule(Thing thing) {
		if (!thing.IsAlive()) {
			return DeviceAccessRule.Unlocked;
		}
		return Store.Get(thing.ReferenceId);
	}

	/// <summary>Returns the active MkII rule for <paramref name="referenceId"/>, or <see cref="DeviceAccessRule.Unlocked"/>.</summary>
	public static DeviceAccessRule GetRule(long referenceId) => Store.Get(referenceId);

	/// <summary>Whether <paramref name="thing"/> can hold a dual-code MkII rule (access-capable devices or Security Scanner circuitboards).</summary>
	public static bool SupportsMkIIRule(Thing thing) =>
		thing.IsAlive() && (
			thing.HasAccessState
			|| string.Equals(thing.PrefabName, SecurityScannerPrefabs.CircuitboardSecurityScannerName, StringComparison.Ordinal)
		);

	/// <summary>Whether <paramref name="human"/> carries a valid MkII card matching the Security mask (<c>UserMask</c>) on <paramref name="board"/>.</summary>
	public static bool IsSecurityExempt(Thing board, Human human) {
		DeviceAccessRule rule = GetRule(board);
		if (!rule.UserMask.IsSet || !human.IsAlive()) {
			return false;
		}
		List<AccessCode> codes = CollectValidCodes(human);
		for (int i = 0; i < codes.Count; i++) {
			if (rule.UserMask.Matches(codes[i])) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Whether <paramref name="thing"/> currently has an Admin or User MkII mask configured.</summary>
	public static bool HasMkIILock(Thing thing) => GetRule(thing).HasLock;

	/// <summary>Sets or clears a device's MkII rule directly (used by server authority, load, and network sync).</summary>
	public static void SetRuleInternal(long referenceId, DeviceAccessRule rule) => Store.SetLocal(referenceId, rule);

	/// <summary>Removes any stored rule for a destroyed or deregistered device.</summary>
	public static void Remove(long referenceId) => Store.Remove(referenceId);

	/// <summary>Returns a snapshot of all active device lock rules for persistence and join sync.</summary>
	public static List<KeyValuePair<long, DeviceAccessRule>> Snapshot() => Store.SnapshotAll();

	/// <summary>Clears all session device rules on world teardown.</summary>
	public static void Reset() => Store.Clear();

	/// <summary>Decodes a pipe-delimited <c>AdminMask|UserMask</c> string back into a <see cref="DeviceAccessRule"/>.</summary>
	private static bool TryDecodeRule(string encoded, out DeviceAccessRule rule) {
		rule = DeviceAccessRule.Unlocked;
		if (string.IsNullOrEmpty(encoded)) {
			return false;
		}
		string[] parts = encoded.Split('|');
		string adminStr = parts.Length > 0 ? parts[0] : string.Empty;
		string userStr = parts.Length > 1 ? parts[1] : string.Empty;
		AccessMask.TryParse(adminStr, out AccessMask admin);
		AccessMask.TryParse(userStr, out AccessMask user);
		rule = new DeviceAccessRule(admin, user);
		return rule.HasLock;
	}

	/// <summary>
	/// Returns whether <paramref name="source"/> is authorised to operate <paramref name="target"/>
	/// under its MkII rule. Returns <c>true</c> if <paramref name="target"/> has no MkII lock.
	/// </summary>
	public static bool CanOperate(Thing target, Thing source) {
		DeviceAccessRule rule = GetRule(target);
		if (!rule.HasLock) {
			return true;
		}
		List<AccessCode> codes = CollectValidCodes(source);
		return rule.CanOperate(codes);
	}

	/// <summary>
	/// Returns whether <paramref name="source"/> is authorised to modify or clear
	/// <paramref name="target"/>'s MkII lock.
	/// </summary>
	public static bool CanAdminister(Thing target, Thing source) {
		DeviceAccessRule rule = GetRule(target);
		if (!rule.HasLock) {
			return true;
		}
		List<AccessCode> codes = CollectValidCodes(source);
		return rule.CanAdminister(codes);
	}

	/// <summary>
	/// Collects all non-expired <see cref="AccessCode"/> values held by <paramref name="source"/>
	/// (Uniform AccessCard slots, left hand, and right hand for a <see cref="Human"/>,
	/// or the card itself if <paramref name="source"/> is an <see cref="AccessCardMkII"/>).
	/// </summary>
	public static List<AccessCode> CollectValidCodes(Thing source) {
		List<AccessCode> codes = new(4);
		if (!source.IsAlive()) {
			return codes;
		}

		int currentDay = (int)WorldManager.DaysPast;

		if (source is AccessCardMkII directCard) {
			TryAddCardCode(directCard, currentDay, codes);
			return codes;
		}

		if (source is Human human) {
			CollectHumanCardCodes(human, currentDay, codes);
		}

		return codes;
	}

	/// <summary>Collects valid MkII card codes from a <see cref="Human"/>'s uniform access card slots and hands.</summary>
	private static void CollectHumanCardCodes(Human human, int currentDay, List<AccessCode> codes) {
		if (human.Uniform.IsAlive() && human.Uniform.Slots != null) {
			foreach (Slot slot in human.Uniform.Slots) {
				if (slot?.Type == Slot.Class.AccessCard) {
					TryAddSlotCardCode(slot, currentDay, codes);
				}
			}
		}

		TryAddSlotCardCode(human.LeftHandSlot, currentDay, codes);
		TryAddSlotCardCode(human.RightHandSlot, currentDay, codes);
	}

	/// <summary>Adds the code from an <see cref="AccessCardMkII"/> inside <paramref name="slot"/> when valid.</summary>
	private static void TryAddSlotCardCode(Slot slot, int currentDay, List<AccessCode> target) {
		if (slot?.Get() is AccessCardMkII card) {
			TryAddCardCode(card, currentDay, target);
		}
	}

	/// <summary>Appends <paramref name="card"/>'s code to <paramref name="target"/> if the card is live, valid, and not expired.</summary>
	private static void TryAddCardCode(AccessCardMkII card, int currentDay, List<AccessCode> target) {
		if (!card.IsAlive()) {
			return;
		}
		if (card.IsExpired(currentDay)) {
			return;
		}
		AccessCode code = card.CardCode;
		if (code.IsValid) {
			target.Add(code);
		}
	}
}
