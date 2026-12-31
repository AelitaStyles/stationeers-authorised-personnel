// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace AuthorisedPersonnel.Api;

/// <summary>
/// How exposed an item's slot is during a manual pat-down.
/// </summary>
public enum FriskSlotExposure : byte {
	/// <summary>Held in hands or carried directly on an outer belt slot (never missed).</summary>
	Exposed = 0,

	/// <summary>Tucked into a uniform pocket, backpack, suit, or worn slot.</summary>
	Stashed = 1,

	/// <summary>Nested inside another carried item or container (for example a cartridge inside a tablet).</summary>
	DeepNested = 2
}

/// <summary>
/// Pure, deterministic concealment calculations for manual frisks on handcuffed players.
/// Using a per-session seed + officer ID + item ID guarantees that repeated pat-downs by
/// the same officer cannot brute-force RNG while a second officer or an X-Ray Security Scanner can.
/// </summary>
internal static class FriskConcealment {
	/// <summary>Miss probability for a concealable item tucked in a uniform or backpack.</summary>
	public const float StashedMissChance = 0.22f;

	/// <summary>Miss probability for a concealable item nested inside another item or container.</summary>
	public const float DeepNestedMissChance = 0.35f;

	/// <summary>Returns the probability (<c>0..1</c>) that a manual pat-down misses an item.</summary>
	public static float GetMissChance(bool isConcealable, FriskSlotExposure exposure, bool revealedByScanner) {
		if (revealedByScanner || !isConcealable) {
			return 0f;
		}
		return exposure switch {
			FriskSlotExposure.Stashed => StashedMissChance,
			FriskSlotExposure.DeepNested => DeepNestedMissChance,
			_ => 0f
		};
	}

	/// <summary>
	/// Deterministically evaluates whether <paramref name="officerId"/> misses <paramref name="itemId"/>
	/// during the restraint session identified by <paramref name="sessionSeed"/>.
	/// </summary>
	public static bool ShouldMiss(
		int sessionSeed,
		long officerId,
		long itemId,
		bool isConcealable,
		FriskSlotExposure exposure,
		bool revealedByScanner
	) {
		float chance = GetMissChance(isConcealable, exposure, revealedByScanner);
		if (chance <= 0f) {
			return false;
		}
		return ComputeUnitRoll(sessionSeed, officerId, itemId) < chance;
	}

	/// <summary>Maps <c>(sessionSeed, officerId, itemId)</c> to a uniform deterministic float in <c>[0, 1)</c>.</summary>
	internal static float ComputeUnitRoll(int sessionSeed, long officerId, long itemId) {
		ulong h = 0x9E3779B97F4A7C15UL;
		h = Mix(h ^ (uint)sessionSeed);
		h = Mix(h ^ (ulong)officerId);
		h = Mix(h ^ (ulong)itemId);
		// Use top 24 bits for an exact IEEE-754 float in [0, 1).
		uint mantissa = (uint)(h >> 40);
		return mantissa / 16777216f;
	}

	/// <summary>Applies SplitMix64 avalanche mixing to distribute sequential IDs uniformly.</summary>
	private static ulong Mix(ulong z) {
		z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
		z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
		return z ^ (z >> 31);
	}
}
