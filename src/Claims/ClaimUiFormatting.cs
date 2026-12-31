// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace AuthorisedPersonnel.Claims;

/// <summary>Preset duration options for vanilla Room subclaim leases.</summary>
public enum RoomLeasePreset : byte {
	/// <summary>Permanent lease with no expiry day.</summary>
	Permanent = 0,

	/// <summary>Expires 1 in-game day from today.</summary>
	OneDay = 1,

	/// <summary>Expires 5 in-game days from today.</summary>
	FiveDays = 2,

	/// <summary>Expires 20 in-game days from today.</summary>
	TwentyDays = 3,

	/// <summary>Expires 30 in-game days from today.</summary>
	ThirtyDays = 4,

	/// <summary>Custom expiry day set externally or via existing save data.</summary>
	Custom = 5
}

/// <summary>Structured protection-rules summary rendered on the Contest tab.</summary>
public readonly struct ContestRulesSummary {
	/// <summary>Single-line protection status text (e.g. <c>FULL</c>, <c>COMBAT ONLY</c>, <c>DISABLED</c>).</summary>
	public string Protection { get; }

	/// <summary>Whether weapons and explosives are currently unrestricted inside the claim.</summary>
	public bool CombatOpen { get; }

	/// <summary>Whether ID cracking is currently permitted on the Claim Computer and devices.</summary>
	public bool CrackingOpen { get; }

	/// <summary>Creates a contest rules summary snapshot.</summary>
	public ContestRulesSummary(string protection, bool combatOpen, bool crackingOpen) {
		Protection = protection;
		CombatOpen = combatOpen;
		CrackingOpen = crackingOpen;
	}
}

/// <summary>
/// Pure, Unity-independent formatting, sorting, and preset helpers backing the
/// <see cref="ClaimMotherboard"/> terminal screens.
/// </summary>
public static class ClaimUiFormatting {
	private static readonly RoomLeasePreset[] StepCycle = {
		RoomLeasePreset.Permanent,
		RoomLeasePreset.OneDay,
		RoomLeasePreset.FiveDays,
		RoomLeasePreset.TwentyDays,
		RoomLeasePreset.ThirtyDays
	};

	/// <summary>Detects which <see cref="RoomLeasePreset"/> corresponds to <paramref name="expiryDay"/> on <paramref name="currentDay"/>.</summary>
	public static RoomLeasePreset DetectLeasePreset(int expiryDay, int currentDay) {
		if (expiryDay <= 0) {
			return RoomLeasePreset.Permanent;
		}
		int remaining = expiryDay - currentDay;
		return remaining switch {
			1 => RoomLeasePreset.OneDay,
			5 => RoomLeasePreset.FiveDays,
			20 => RoomLeasePreset.TwentyDays,
			30 => RoomLeasePreset.ThirtyDays,
			_ => RoomLeasePreset.Custom
		};
	}

	/// <summary>Computes the target expiry day for <paramref name="preset"/> relative to <paramref name="currentDay"/>.</summary>
	public static int ComputeLeaseExpiryDay(RoomLeasePreset preset, int currentDay) {
		int safeDay = Math.Max(0, currentDay);
		return preset switch {
			RoomLeasePreset.OneDay => safeDay + 1,
			RoomLeasePreset.FiveDays => safeDay + 5,
			RoomLeasePreset.TwentyDays => safeDay + 20,
			RoomLeasePreset.ThirtyDays => safeDay + 30,
			_ => 0
		};
	}

	/// <summary>Steps to the next or previous standard <see cref="RoomLeasePreset"/> with wrap-around.</summary>
	public static RoomLeasePreset StepLeasePreset(RoomLeasePreset current, int delta) {
		int idx = Array.IndexOf(StepCycle, current);
		if (idx < 0) {
			return delta >= 0 ? StepCycle[0] : StepCycle[StepCycle.Length - 1];
		}
		int next = (idx + delta) % StepCycle.Length;
		if (next < 0) {
			next += StepCycle.Length;
		}
		return StepCycle[next];
	}

	/// <summary>Formats the compact stepper pill text for <paramref name="expiryDay"/> on <paramref name="currentDay"/>.</summary>
	public static string FormatLeaseStepperLabel(int expiryDay, int currentDay) {
		if (expiryDay <= 0) {
			return "Permanent";
		}
		int remaining = expiryDay - currentDay;
		if (remaining < 0) {
			return $"Expired (Day {expiryDay})";
		}
		if (remaining == 0) {
			return "Today";
		}
		return remaining == 1 ? "1 Day" : $"{remaining} Days";
	}

	/// <summary>Formats a concise lease expiry caption relative to <paramref name="currentDay"/>.</summary>
	public static string FormatLeaseCaption(int expiryDay, int currentDay) {
		int safeDay = Math.Max(0, currentDay);
		if (expiryDay <= 0) {
			return "Permanent";
		}
		if (expiryDay < safeDay) {
			return $"Expired Day {expiryDay}";
		}
		return $"Day {safeDay} -> Day {expiryDay}";
	}

	/// <summary>
	/// Sorts <paramref name="roomIds"/> so active leased rooms come first, expired leases second,
	/// and unleased rooms last (each group sorted by ascending Room ID).
	/// </summary>
	public static void SortRoomIds(List<long> roomIds, IReadOnlyList<RoomSubclaim> subclaims, int currentDay) {
		if (roomIds == null || roomIds.Count <= 1) {
			return;
		}
		Dictionary<long, int> ranks = BuildLeaseRankMap(subclaims, currentDay);
		roomIds.Sort((a, b) => CompareRoomRank(a, b, ranks));
	}

	private static Dictionary<long, int> BuildLeaseRankMap(IReadOnlyList<RoomSubclaim> subclaims, int currentDay) {
		Dictionary<long, int> ranks = new();
		if (subclaims == null) {
			return ranks;
		}
		for (int i = 0; i < subclaims.Count; i++) {
			RoomSubclaim sub = subclaims[i];
			if (sub != null) {
				ranks[sub.RoomId] = sub.IsActiveOnDay(currentDay) ? 0 : 1;
			}
		}
		return ranks;
	}

	private static int CompareRoomRank(long a, long b, Dictionary<long, int> ranks) {
		int rankA = ranks.TryGetValue(a, out int ra) ? ra : 2;
		int rankB = ranks.TryGetValue(b, out int rb) ? rb : 2;
		int cmp = rankA.CompareTo(rankB);
		return cmp != 0 ? cmp : a.CompareTo(b);
	}

	/// <summary>Builds the single-line protection-rules summary for the Contest tab.</summary>
	public static ContestRulesSummary BuildContestRulesSummary(AreaClaimStatus status, bool isServerClaim) {
		if (isServerClaim) {
			return new ContestRulesSummary("EXEMPT", combatOpen: false, crackingOpen: false);
		}
		if (status is AreaClaimStatus.Contested or AreaClaimStatus.Inactive) {
			return new ContestRulesSummary("DISABLED", combatOpen: true, crackingOpen: true);
		}
		if (status == AreaClaimStatus.Derelict) {
			return new ContestRulesSummary("COMBAT ONLY", combatOpen: false, crackingOpen: true);
		}
		return new ContestRulesSummary("FULL", combatOpen: false, crackingOpen: false);
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="actorIsMember"/> is eligible to seize a claim:
	/// the claim must be in a live contest (past preparation) or derelict, non-server, and the actor must not already be on its roster.
	/// </summary>
	public static bool CanSeizeClaim(
		AreaClaimStatus status,
		bool isServerClaim,
		bool isLiveContest,
		bool actorIsMember
	) => !isServerClaim
		&& !actorIsMember
		&& (isLiveContest || status == AreaClaimStatus.Derelict);

	/// <summary>
	/// Returns <c>true</c> when the actor may dissolve a claim:
	/// never on a Server Claim; owners (or an empty-roster admin) may dissolve at any time,
	/// while non-members may only dissolve during a live contest or when derelict.
	/// </summary>
	public static bool CanDissolveClaim(
		AreaClaimStatus status,
		bool isServerClaim,
		bool isLiveContest,
		int memberCount,
		bool actorIsMember
	) => !isServerClaim
		&& (actorIsMember || memberCount == 0 || isLiveContest || status == AreaClaimStatus.Derelict);

	/// <summary>
	/// Returns <c>true</c> when the actor may call a ceasefire on a contested claim:
	/// must be actively contested and either on the claim roster or on a claim with an empty roster.
	/// </summary>
	public static bool CanCallCeasefire(int contestedWithClaimId, int memberCount, bool actorIsMember) =>
		contestedWithClaimId > 0 && (memberCount == 0 || actorIsMember);

	/// <summary>Formats a countdown duration in seconds as <c>M:SS</c> or <c>Xs</c>.</summary>
	public static string FormatCountdown(float seconds) {
		int total = Math.Max(0, (int)Math.Ceiling(seconds));
		if (total >= 60) {
			return $"{total / 60}:{total % 60:D2}";
		}
		return $"{total}s";
	}

	/// <summary>Cubic metres per vanilla Stationeers large-grid room cell (<c>2m x 2m x 2m</c>).</summary>
	public const int CubicMetresPerRoomGrid = 8;

	/// <summary>Formats a vanilla room's internal volume in cubic metres (<c>m³</c>) from its grid count.</summary>
	public static string FormatRoomVolume(int gridCount) =>
		gridCount > 0 ? $"{gridCount * CubicMetresPerRoomGrid} m³" : string.Empty;

	/// <summary>Formats accumulated server-uptime inactivity against the configured derelict threshold.</summary>
	public static string FormatInactivityReadout(float inactiveSeconds, float expiryDays, bool isDerelict) {
		if (expiryDays <= 0f) {
			return "DISABLED";
		}
		if (isDerelict) {
			return "DERELICT";
		}
		float idleDays = Math.Max(0f, inactiveSeconds) / ClaimExpiryHelper.SecondsPerDay;
		return $"{idleDays:0.#} / {expiryDays:0.#} days";
	}
}
