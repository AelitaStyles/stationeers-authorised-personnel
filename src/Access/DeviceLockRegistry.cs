// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Bureaucracy.Items;
using Stationeers.ModKit;

namespace Bureaucracy.Access;

/// <summary>
/// Thread-safe runtime store mapping access-capable <see cref="Thing"/> reference IDs
/// to their dual-code <see cref="DeviceAccessRule"/> (Admin + User wildcard masks).
/// </summary>
public static class DeviceLockRegistry {
	private static readonly ConcurrentDictionary<long, DeviceAccessRule> Rules = new();

	/// <summary>Fired whenever a device's MkII rule changes (for UI and compat listeners).</summary>
	public static event Action<long, DeviceAccessRule> RuleChanged;

	/// <summary>Returns the active MkII rule for <paramref name="thing"/>, or <see cref="DeviceAccessRule.Unlocked"/>.</summary>
	public static DeviceAccessRule GetRule(Thing thing) {
		if (!thing.IsAlive()) {
			return DeviceAccessRule.Unlocked;
		}
		return GetRule(thing.ReferenceId);
	}

	/// <summary>Returns the active MkII rule for <paramref name="referenceId"/>, or <see cref="DeviceAccessRule.Unlocked"/>.</summary>
	public static DeviceAccessRule GetRule(long referenceId) {
		if (referenceId <= 0) {
			return DeviceAccessRule.Unlocked;
		}
		return Rules.TryGetValue(referenceId, out DeviceAccessRule rule) ? rule : DeviceAccessRule.Unlocked;
	}

	/// <summary>Whether <paramref name="thing"/> currently has an Admin or User MkII mask configured.</summary>
	public static bool HasMkIILock(Thing thing) => GetRule(thing).HasLock;

	/// <summary>Sets or clears a device's MkII rule directly (used by server authority, load, and network sync).</summary>
	public static void SetRuleInternal(long referenceId, DeviceAccessRule rule) {
		if (referenceId <= 0) {
			return;
		}
		if (rule.HasLock) {
			Rules[referenceId] = rule;
		} else {
			Rules.TryRemove(referenceId, out _);
		}
		RuleChanged?.Invoke(referenceId, rule);
	}

	/// <summary>Removes any stored rule for a destroyed or deregistered device.</summary>
	public static void Remove(long referenceId) {
		if (referenceId > 0) {
			Rules.TryRemove(referenceId, out _);
		}
	}

	/// <summary>Returns a snapshot of all active device lock rules for persistence and join sync.</summary>
	public static List<KeyValuePair<long, DeviceAccessRule>> Snapshot() {
		List<KeyValuePair<long, DeviceAccessRule>> list = new(Rules.Count);
		foreach (KeyValuePair<long, DeviceAccessRule> kvp in Rules) {
			if (kvp.Value.HasLock) {
				list.Add(kvp);
			}
		}
		return list;
	}

	/// <summary>Clears all session device rules on world teardown.</summary>
	public static void Reset() {
		Rules.Clear();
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
			if (human.Uniform.IsAlive() && human.Uniform.Slots != null) {
				foreach (Slot slot in human.Uniform.Slots) {
					if (slot != null && slot.Type == Slot.Class.AccessCard && slot.Get() is AccessCardMkII uniformCard) {
						TryAddCardCode(uniformCard, currentDay, codes);
					}
				}
			}

			if (human.LeftHandSlot?.Get() is AccessCardMkII leftCard) {
				TryAddCardCode(leftCard, currentDay, codes);
			}

			if (human.RightHandSlot?.Get() is AccessCardMkII rightCard) {
				TryAddCardCode(rightCard, currentDay, codes);
			}
		}

		return codes;
	}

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
