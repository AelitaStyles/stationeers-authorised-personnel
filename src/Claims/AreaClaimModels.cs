// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using AuthorisedPersonnel.Access;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Persisted member entry in a <see cref="ClaimMotherboard"/>'s explicit player roster.
/// </summary>
[Serializable]
public sealed class ClaimMember {
	/// <summary>Stable player SteamID (<c>Human.OwnerClientId</c>, or <c>1</c> in offline singleplayer).</summary>
	[XmlElement]
	public ulong ClientId { get; set; }

	/// <summary>Cached display name of the registered player for UI presentation.</summary>
	[XmlElement]
	public string Name { get; set; } = string.Empty;
}

/// <summary>
/// Pure helper encapsulating explicit claim roster mutations and registration authorisation rules
/// so they can be unit-tested independently of Unity runtime types.
/// </summary>
public static class ClaimRosterRules {
	/// <summary>Maximum number of registered members allowed on a single claim roster.</summary>
	public const int MaxMembers = 128;

	/// <summary>Fallback client ID used when playing singleplayer completely offline (<c>OwnerClientId == 0</c>).</summary>
	public const ulong OfflineSingleplayerClientId = 1UL;

	/// <summary>Returns whether a player with the given clearance may register themselves onto a claim roster.</summary>
	public static bool CanRegisterSelf(bool isAdmin, bool isUser, bool registrationOpen) =>
		isAdmin || (registrationOpen && isUser);

	/// <summary>Returns whether <paramref name="actorClientId"/> may remove <paramref name="targetClientId"/> from the roster.</summary>
	public static bool CanRemoveMember(bool actorIsAdmin, ulong actorClientId, ulong targetClientId) =>
		targetClientId != 0UL && (actorIsAdmin || actorClientId == targetClientId);

	/// <summary>Returns whether <paramref name="actorClientId"/> is considered a member of a claim.</summary>
	public static bool IsMember(
		IReadOnlyList<ClaimMember> members,
		ulong actorClientId,
		bool hasMkIILock,
		bool actorIsAdmin
	) {
		if (members != null && members.Count > 0) {
			if (actorClientId == 0UL) {
				return false;
			}
			for (int i = 0; i < members.Count; i++) {
				if (members[i] != null && members[i].ClientId == actorClientId) {
					return true;
				}
			}
			return false;
		}
		return !hasMkIILock || actorIsAdmin;
	}

	/// <summary>Adds or updates a member entry in <paramref name="members"/>. Returns <c>false</c> if invalid or full.</summary>
	public static bool UpsertMember(List<ClaimMember> members, ulong clientId, string name) {
		if (members == null || clientId == 0UL) {
			return false;
		}
		string cleanName = XmlSanitiser.SanitiseLabel(name, 24);
		if (string.IsNullOrEmpty(cleanName)) {
			cleanName = $"Player {clientId % 10000UL:D4}";
		}
		for (int i = 0; i < members.Count; i++) {
			if (members[i].ClientId == clientId) {
				members[i].Name = cleanName;
				return true;
			}
		}
		if (members.Count >= MaxMembers) {
			return false;
		}
		members.Add(new ClaimMember { ClientId = clientId, Name = cleanName });
		return true;
	}

	/// <summary>Removes <paramref name="clientId"/> from <paramref name="members"/>. Returns <c>true</c> if removed.</summary>
	public static bool RemoveMember(List<ClaimMember> members, ulong clientId) {
		if (members == null || clientId == 0UL) {
			return false;
		}
		bool removed = false;
		for (int i = members.Count - 1; i >= 0; i--) {
			if (members[i] == null || members[i].ClientId == clientId) {
				members.RemoveAt(i);
				removed = true;
			}
		}
		return removed;
	}
}

/// <summary>
/// Discrete Stationeers <c>WorldGrid</c> coordinate (<c>Grid3</c> integer triple) snapshotted for a
/// <see cref="RoomSubclaim"/> so room merges or vanilla <c>RoomId</c> churn cannot expand or break a lease.
/// </summary>
[Serializable]
public struct RoomCell : IEquatable<RoomCell> {
	/// <summary>Grid X coordinate.</summary>
	[XmlAttribute]
	public int X { get; set; }

	/// <summary>Grid Y coordinate.</summary>
	[XmlAttribute]
	public int Y { get; set; }

	/// <summary>Grid Z coordinate.</summary>
	[XmlAttribute]
	public int Z { get; set; }

	/// <summary>Creates a discrete grid cell coordinate.</summary>
	public RoomCell(int x, int y, int z) {
		X = x;
		Y = y;
		Z = z;
	}

	/// <inheritdoc />
	public bool Equals(RoomCell other) => X == other.X && Y == other.Y && Z == other.Z;

	/// <inheritdoc />
	public override bool Equals(object obj) => obj is RoomCell other && Equals(other);

	/// <inheritdoc />
	public override int GetHashCode() {
		unchecked {
			int hash = 17;
			hash = (hash * 31) + X;
			hash = (hash * 31) + Y;
			hash = (hash * 31) + Z;
			return hash;
		}
	}

	/// <summary>Value equality comparison.</summary>
	public static bool operator ==(RoomCell left, RoomCell right) => left.Equals(right);

	/// <summary>Value inequality comparison.</summary>
	public static bool operator !=(RoomCell left, RoomCell right) => !left.Equals(right);
}

/// <summary>
/// Persisted vanilla <c>Room</c>-based subclaim inside a parent area claim, granting build/mine
/// permissions within its snapshotted grid cells to MkII cards matching <see cref="TenantMask"/>
/// until <see cref="ExpiryDay"/> (<c>0</c> = permanent).
/// </summary>
[Serializable]
public sealed class RoomSubclaim {
	/// <summary>Maximum snapshotted grid cells stored per leased room.</summary>
	public const int MaxSnapshottedCells = 2048;

	private HashSet<RoomCell> _cellLookup;
	private int _cachedCellCount = -1;

	/// <summary>Stationeers vanilla <c>Room.RoomId</c> when the lease was created.</summary>
	[XmlElement]
	public long RoomId { get; set; }

	/// <summary>
	/// Original lease group ID shared by halves auto-split when a leased room is partitioned,
	/// allowing the tenant to remove their own interior walls even when <see cref="AllowMerge"/> is <c>false</c>.
	/// </summary>
	[XmlElement]
	public long GroupId { get; set; }

	/// <summary>Short human-readable room label (e.g. <c>"Bay 1"</c>, <c>"Shop A"</c>).</summary>
	[XmlElement]
	public string Label { get; set; } = string.Empty;

	/// <summary>MkII wildcard mask pattern granting tenant access in this room.</summary>
	[XmlElement]
	public string TenantMask { get; set; } = string.Empty;

	/// <summary>Optional in-game expiry day (<c>0</c> = permanent).</summary>
	[XmlElement]
	public int ExpiryDay { get; set; }

	/// <summary>When <c>true</c>, the same tenant leasing a neighbouring mergeable room may modify the dividing wall.</summary>
	[XmlElement]
	public bool AllowMerge { get; set; }

	/// <summary>Snapshotted <see cref="RoomCell"/> coordinates locked to this lease.</summary>
	[XmlArray]
	public List<RoomCell> Cells { get; set; } = new();

	/// <summary><c>true</c> when this lease carries snapshotted cell bounds.</summary>
	[XmlIgnore]
	public bool HasSnapshottedCells => Cells != null && Cells.Count > 0;

	/// <summary>Returns <c>true</c> if this subclaim is active on <paramref name="currentDay"/>.</summary>
	public bool IsActiveOnDay(int currentDay) => ExpiryDay <= 0 || currentDay <= ExpiryDay;

	/// <summary>Returns <c>true</c> if <paramref name="code"/> matches <see cref="TenantMask"/> and the subclaim has not expired.</summary>
	public bool MatchesCode(AccessCode code, int currentDay) {
		if (!code.IsValid || !IsActiveOnDay(currentDay) || string.IsNullOrEmpty(TenantMask)) {
			return false;
		}
		return AccessMask.TryParse(TenantMask, out AccessMask mask) && mask.IsSet && mask.Matches(code);
	}

	/// <summary>Replaces snapshotted cells safely (deduplicated and capped at <see cref="MaxSnapshottedCells"/>).</summary>
	public void SetCells(IReadOnlyList<RoomCell> cells) {
		Cells ??= new List<RoomCell>();
		Cells.Clear();
		_cellLookup = null;
		_cachedCellCount = -1;
		if (cells == null || cells.Count == 0) {
			return;
		}

		HashSet<RoomCell> seen = new();
		int limit = Math.Min(cells.Count, MaxSnapshottedCells);
		for (int i = 0; i < cells.Count && Cells.Count < limit; i++) {
			if (seen.Add(cells[i])) {
				Cells.Add(cells[i]);
			}
		}
		_cellLookup = seen;
		_cachedCellCount = Cells.Count;
	}

	/// <summary>Returns <c>true</c> if <paramref name="cell"/> belongs to this lease's snapshotted grid cells.</summary>
	public bool ContainsCell(RoomCell cell) {
		if (Cells == null || Cells.Count == 0) {
			return false;
		}
		if (_cellLookup == null || _cachedCellCount != Cells.Count) {
			_cellLookup = new HashSet<RoomCell>(Cells);
			_cachedCellCount = Cells.Count;
		}
		return _cellLookup.Contains(cell);
	}
}

/// <summary>
/// Pure room-subclaim authorisation evaluator enforcing snapshotted cell bounds and
/// boundary-wall protection (with optional parent-claim permission for a single tenant
/// to remove dividing walls between their own neighbouring leased rooms).
/// </summary>
public static class RoomSubclaimPolicy {
	/// <summary>
	/// Finds the active <see cref="RoomSubclaim"/> granting <paramref name="actorCodes"/> access to
	/// <paramref name="cell"/> on <paramref name="currentDay"/>, falling back to <paramref name="liveRoomId"/>
	/// only for legacy subclaims without snapshotted cells.
	/// </summary>
	public static RoomSubclaim FindMatchingLease(
		IReadOnlyList<RoomSubclaim> subclaims,
		RoomCell cell,
		long liveRoomId,
		IReadOnlyList<AccessCode> actorCodes,
		int currentDay
	) {
		if (subclaims == null || subclaims.Count == 0 || actorCodes == null || actorCodes.Count == 0) {
			return null;
		}
		for (int i = 0; i < subclaims.Count; i++) {
			RoomSubclaim sub = subclaims[i];
			if (sub == null || !MatchesCellOrLegacyRoom(sub, cell, liveRoomId)) {
				continue;
			}
			if (MatchesAnyCode(sub, actorCodes, currentDay)) {
				return sub;
			}
		}
		return null;
	}

	/// <summary>Returns <c>true</c> when <paramref name="actorCodes"/> has active lease access to <paramref name="cell"/>.</summary>
	public static bool CanAccessCell(
		IReadOnlyList<RoomSubclaim> subclaims,
		RoomCell cell,
		long liveRoomId,
		IReadOnlyList<AccessCode> actorCodes,
		int currentDay
	) => FindMatchingLease(subclaims, cell, liveRoomId, actorCodes, currentDay) != null;

	/// <summary>
	/// Returns <c>true</c> when a tenant carrying <paramref name="actorCodes"/> may build or remove a
	/// face-sealing structure (wall, window, door) separating <paramref name="sideA"/> and <paramref name="sideB"/>.
	/// Exterior boundary walls are always blocked; interior walls within one lease are always allowed;
	/// dividing walls between two neighbouring rooms leased to the same tenant require both rooms to allow merging.
	/// </summary>
	public static bool CanModifyFaceBetween(
		IReadOnlyList<RoomSubclaim> subclaims,
		RoomCell sideA,
		long liveRoomIdA,
		RoomCell sideB,
		long liveRoomIdB,
		IReadOnlyList<AccessCode> actorCodes,
		int currentDay
	) {
		RoomSubclaim leaseA = FindMatchingLease(subclaims, sideA, liveRoomIdA, actorCodes, currentDay);
		if (leaseA == null) {
			return false;
		}
		RoomSubclaim leaseB = FindMatchingLease(subclaims, sideB, liveRoomIdB, actorCodes, currentDay);
		if (leaseB == null) {
			return false;
		}
		bool sameGroup = ReferenceEquals(leaseA, leaseB)
			|| (leaseA.GroupId != 0L && leaseA.GroupId == leaseB.GroupId);
		return sameGroup || (leaseA.AllowMerge && leaseB.AllowMerge);
	}

	/// <summary>
	/// Returns <c>true</c> when every cell in <paramref name="roomCells"/> is already covered by
	/// at least one snapshotted <see cref="RoomSubclaim"/> in <paramref name="subclaims"/>.
	/// </summary>
	public static bool AreCellsCoveredBySubclaims(IReadOnlyList<RoomSubclaim> subclaims, IReadOnlyList<RoomCell> roomCells) {
		if (subclaims == null || subclaims.Count == 0 || roomCells == null || roomCells.Count == 0) {
			return false;
		}
		for (int i = 0; i < roomCells.Count; i++) {
			if (!IsCellInAnySnapshottedLease(subclaims, roomCells[i])) {
				return false;
			}
		}
		return true;
	}

	/// <summary>
	/// Reconciles snapshotted <paramref name="subclaims"/> against live vanilla rooms:
	/// automatically splits a lease whose snapshotted cells now span multiple live rooms (copying
	/// permissions and preserving <see cref="RoomSubclaim.GroupId"/>), and coalesces sibling split
	/// leases with identical terms if they have rejoined into a single live room.
	/// Returns <c>true</c> when any subclaim was added, updated, or removed.
	/// </summary>
	public static bool ReconcileWithLiveRooms(
		List<RoomSubclaim> subclaims,
		Func<RoomCell, long> resolveLiveRoomId,
		List<long> removedRoomIds,
		List<RoomSubclaim> updatedSubclaims
	) {
		if (subclaims == null || subclaims.Count == 0 || resolveLiveRoomId == null) {
			return false;
		}
		bool splitChanged = TrySplitPartitionedLeases(subclaims, resolveLiveRoomId, removedRoomIds, updatedSubclaims);
		bool coalesceChanged = TryCoalesceRejoinedSiblings(subclaims, resolveLiveRoomId, removedRoomIds, updatedSubclaims);
		return splitChanged || coalesceChanged;
	}

	private static bool TrySplitPartitionedLeases(
		List<RoomSubclaim> subclaims,
		Func<RoomCell, long> resolveLiveRoomId,
		List<long> removedRoomIds,
		List<RoomSubclaim> updatedSubclaims
	) {
		bool changed = false;
		int originalCount = subclaims.Count;
		for (int i = 0; i < originalCount; i++) {
			RoomSubclaim lease = subclaims[i];
			if (lease == null || !lease.HasSnapshottedCells) {
				continue;
			}
			if (TrySplitSingleLease(subclaims, lease, resolveLiveRoomId, removedRoomIds, updatedSubclaims)) {
				changed = true;
			}
		}
		return changed;
	}

	private static bool TrySplitSingleLease(
		List<RoomSubclaim> subclaims,
		RoomSubclaim lease,
		Func<RoomCell, long> resolveLiveRoomId,
		List<long> removedRoomIds,
		List<RoomSubclaim> updatedSubclaims
	) {
		Dictionary<long, List<RoomCell>> byLiveRoom = new();
		List<RoomCell> solidCells = null;
		for (int i = 0; i < lease.Cells.Count; i++) {
			RoomCell cell = lease.Cells[i];
			long liveId = resolveLiveRoomId(cell);
			if (liveId == 0L) {
				solidCells ??= new List<RoomCell>();
				solidCells.Add(cell);
				continue;
			}
			if (!byLiveRoom.TryGetValue(liveId, out List<RoomCell> bucket)) {
				bucket = new List<RoomCell>();
				byLiveRoom[liveId] = bucket;
			}
			bucket.Add(cell);
		}
		if (byLiveRoom.Count < 2) {
			return false;
		}

		long primaryId = SelectPrimaryRoomId(lease.RoomId, byLiveRoom);
		long groupId = lease.GroupId != 0L ? lease.GroupId : lease.RoomId;
		lease.GroupId = groupId;

		List<RoomCell> primaryCells = byLiveRoom[primaryId];
		if (solidCells != null) {
			primaryCells.AddRange(solidCells);
		}
		if (lease.RoomId != primaryId && !HasOtherSubclaimWithId(subclaims, primaryId, lease)) {
			removedRoomIds?.Add(lease.RoomId);
			lease.RoomId = primaryId;
		}
		lease.SetCells(primaryCells);
		TrackUpdated(updatedSubclaims, lease);

		foreach (KeyValuePair<long, List<RoomCell>> kv in byLiveRoom) {
			if (kv.Key == primaryId || HasOtherSubclaimWithId(subclaims, kv.Key, lease)) {
				continue;
			}
			RoomSubclaim split = new() {
				RoomId = kv.Key,
				GroupId = groupId,
				Label = lease.Label,
				TenantMask = lease.TenantMask,
				ExpiryDay = lease.ExpiryDay,
				AllowMerge = lease.AllowMerge
			};
			split.SetCells(kv.Value);
			subclaims.Add(split);
			TrackUpdated(updatedSubclaims, split);
		}
		return true;
	}

	private static bool TryCoalesceRejoinedSiblings(
		List<RoomSubclaim> subclaims,
		Func<RoomCell, long> resolveLiveRoomId,
		List<long> removedRoomIds,
		List<RoomSubclaim> updatedSubclaims
	) {
		if (subclaims.Count < 2) {
			return false;
		}
		bool changed = false;
		for (int i = 0; i < subclaims.Count; i++) {
			RoomSubclaim primary = subclaims[i];
			if (primary == null || !primary.HasSnapshottedCells || primary.GroupId == 0L) {
				continue;
			}
			long liveId = ResolveSingleLiveRoomId(primary, resolveLiveRoomId);
			if (liveId == 0L) {
				continue;
			}
			if (MergeMatchingSiblingsInto(subclaims, i, primary, liveId, resolveLiveRoomId, removedRoomIds, updatedSubclaims)) {
				changed = true;
			}
		}
		return changed;
	}

	private static bool MergeMatchingSiblingsInto(
		List<RoomSubclaim> subclaims,
		int primaryIndex,
		RoomSubclaim primary,
		long liveId,
		Func<RoomCell, long> resolveLiveRoomId,
		List<long> removedRoomIds,
		List<RoomSubclaim> updatedSubclaims
	) {
		List<RoomCell> mergedCells = null;
		for (int j = subclaims.Count - 1; j > primaryIndex; j--) {
			RoomSubclaim sibling = subclaims[j];
			if (!CanCoalesceSiblings(primary, sibling, liveId, resolveLiveRoomId)) {
				continue;
			}
			mergedCells ??= new List<RoomCell>(primary.Cells);
			mergedCells.AddRange(sibling.Cells);
			removedRoomIds?.Add(sibling.RoomId);
			subclaims.RemoveAt(j);
		}
		if (mergedCells == null) {
			return false;
		}
		primary.SetCells(mergedCells);
		TrackUpdated(updatedSubclaims, primary);
		return true;
	}

	private static bool CanCoalesceSiblings(
		RoomSubclaim primary,
		RoomSubclaim sibling,
		long liveId,
		Func<RoomCell, long> resolveLiveRoomId
	) {
		if (sibling == null
			|| !sibling.HasSnapshottedCells
			|| sibling.GroupId != primary.GroupId
			|| sibling.AllowMerge != primary.AllowMerge
			|| sibling.ExpiryDay != primary.ExpiryDay
			|| !string.Equals(sibling.TenantMask, primary.TenantMask, StringComparison.OrdinalIgnoreCase)) {
			return false;
		}
		return ResolveSingleLiveRoomId(sibling, resolveLiveRoomId) == liveId;
	}

	private static long ResolveSingleLiveRoomId(RoomSubclaim sub, Func<RoomCell, long> resolveLiveRoomId) {
		long found = 0L;
		for (int i = 0; i < sub.Cells.Count; i++) {
			long liveId = resolveLiveRoomId(sub.Cells[i]);
			if (liveId == 0L) {
				continue;
			}
			if (found == 0L) {
				found = liveId;
			} else if (found != liveId) {
				return 0L;
			}
		}
		return found;
	}

	private static long SelectPrimaryRoomId(long currentRoomId, Dictionary<long, List<RoomCell>> byLiveRoom) {
		if (byLiveRoom.ContainsKey(currentRoomId)) {
			return currentRoomId;
		}
		long bestId = 0L;
		int bestCount = -1;
		foreach (KeyValuePair<long, List<RoomCell>> kv in byLiveRoom) {
			if (kv.Value.Count > bestCount || (kv.Value.Count == bestCount && kv.Key < bestId)) {
				bestId = kv.Key;
				bestCount = kv.Value.Count;
			}
		}
		return bestId;
	}

	private static bool HasOtherSubclaimWithId(List<RoomSubclaim> subclaims, long roomId, RoomSubclaim self) {
		for (int i = 0; i < subclaims.Count; i++) {
			if (subclaims[i] != self && subclaims[i].RoomId == roomId) {
				return true;
			}
		}
		return false;
	}

	private static bool IsCellInAnySnapshottedLease(IReadOnlyList<RoomSubclaim> subclaims, RoomCell cell) {
		for (int i = 0; i < subclaims.Count; i++) {
			RoomSubclaim sub = subclaims[i];
			if (sub != null && sub.HasSnapshottedCells && sub.ContainsCell(cell)) {
				return true;
			}
		}
		return false;
	}

	private static void TrackUpdated(List<RoomSubclaim> updatedSubclaims, RoomSubclaim sub) {
		if (updatedSubclaims != null && !updatedSubclaims.Contains(sub)) {
			updatedSubclaims.Add(sub);
		}
	}

	private static bool MatchesCellOrLegacyRoom(RoomSubclaim sub, RoomCell cell, long liveRoomId) {
		if (sub.HasSnapshottedCells) {
			return sub.ContainsCell(cell);
		}
		return liveRoomId != 0L && sub.RoomId == liveRoomId;
	}

	private static bool MatchesAnyCode(RoomSubclaim sub, IReadOnlyList<AccessCode> codes, int currentDay) {
		for (int i = 0; i < codes.Count; i++) {
			if (sub.MatchesCode(codes[i], currentDay)) {
				return true;
			}
		}
		return false;
	}
}

/// <summary>Live protection status of an area claim.</summary>
public enum AreaClaimStatus : byte {
	/// <summary>Fewer than 3 flags or unpowered/unlinked past grace period.</summary>
	Inactive = 0,

	/// <summary>Powered, ODA Relay locked, and 3+ flags forming a valid polygon.</summary>
	Active = 1,

	/// <summary>Power or ODA Relay lost, but still protected within the grace period.</summary>
	GracePeriod = 2,

	/// <summary>Mutually contested with another claim: weapons enabled and motherboard hackable.</summary>
	Contested = 3,

	/// <summary>
	/// Unattended past the configured server-uptime expiry: still shields against casual dismantling,
	/// but the Claim Motherboard can be ID-cracked and Seized or Dissolved as legitimate salvage.
	/// </summary>
	Derelict = 4
}

/// <summary>
/// Pure contest timer state covering preparation warmup, minimum combat lock before ceasefire,
/// and ceasefire wind-down delay.
/// </summary>
public readonly struct ContestTimers {
	/// <summary>Remaining preparation seconds before a mutually accepted contest disables protection.</summary>
	public float PrepRemaining { get; }

	/// <summary>Remaining live contest seconds before either side may request a ceasefire.</summary>
	public float LockRemaining { get; }

	/// <summary>Remaining ceasefire wind-down seconds before protection restores.</summary>
	public float CeasefireRemaining { get; }

	/// <summary>Creates a contest timer snapshot (clamped non-negative).</summary>
	public ContestTimers(float prepRemaining, float lockRemaining, float ceasefireRemaining) {
		PrepRemaining = Math.Max(0f, prepRemaining);
		LockRemaining = Math.Max(0f, lockRemaining);
		CeasefireRemaining = Math.Max(0f, ceasefireRemaining);
	}

	/// <summary>Zeroed timers for peaceful or settled claims.</summary>
	public static ContestTimers None => default;

	/// <summary><c>true</c> while the contest is still in its pre-combat preparation window.</summary>
	public bool IsPrepActive => PrepRemaining > 0f;

	/// <summary><c>true</c> while a requested ceasefire countdown is running.</summary>
	public bool IsCeasefirePending => PrepRemaining <= 0f && CeasefireRemaining > 0f;

	/// <summary><c>true</c> when ceasefire requests are currently locked (during prep or minimum combat duration).</summary>
	public bool IsCeasefireLocked => PrepRemaining > 0f || LockRemaining > 0f;

	/// <summary>Initialises timers when two claims mutually accept a contest.</summary>
	public static ContestTimers Start(float prepSeconds, float minDurationSeconds) =>
		new(Math.Max(0f, prepSeconds), Math.Max(0f, minDurationSeconds), 0f);

	/// <summary>Starts the ceasefire countdown once prep and minimum combat lock have elapsed.</summary>
	public static ContestTimers BeginCeasefire(float ceasefireDelaySeconds) =>
		new(0f, 0f, Math.Max(0f, ceasefireDelaySeconds));

	/// <summary>Advances active timers by <paramref name="dt"/> seconds, signalling when a ceasefire countdown completes.</summary>
	public ContestTimers Step(float dt, bool hasContestPair, out bool ceasefireCompleted) {
		ceasefireCompleted = false;
		if (!hasContestPair) {
			return None;
		}
		float step = Math.Max(0f, dt);
		if (PrepRemaining > 0f) {
			float nextPrep = Math.Max(0f, PrepRemaining - step);
			return new ContestTimers(nextPrep, LockRemaining, CeasefireRemaining);
		}
		if (LockRemaining > 0f) {
			float nextLock = Math.Max(0f, LockRemaining - step);
			return new ContestTimers(0f, nextLock, CeasefireRemaining);
		}
		if (CeasefireRemaining > 0f) {
			float nextCeasefire = Math.Max(0f, CeasefireRemaining - step);
			if (nextCeasefire <= 0f) {
				ceasefireCompleted = true;
			}
			return new ContestTimers(0f, 0f, nextCeasefire);
		}
		return this;
	}
}

/// <summary>Pure helper evaluating whether accumulated server-uptime inactivity makes a claim derelict.</summary>
public static class ClaimExpiryHelper {
	/// <summary>Seconds in a 24-hour real-world day.</summary>
	public const float SecondsPerDay = 86400f;

	/// <summary>Returns <c>true</c> when <paramref name="expiryDays"/> is positive and <paramref name="inactiveSeconds"/> meets or exceeds the threshold.</summary>
	public static bool IsDerelict(float inactiveSeconds, float expiryDays) =>
		expiryDays > 0f && inactiveSeconds >= expiryDays * SecondsPerDay;

	/// <summary>Computes the next inactivity counter given whether a claim member is currently active.</summary>
	public static float StepInactivity(float currentInactiveSeconds, float dt, bool memberActive, float expiryDays) {
		if (expiryDays <= 0f || memberActive) {
			return 0f;
		}
		float cap = expiryDays * SecondsPerDay;
		float next = currentInactiveSeconds + Math.Max(0f, dt);
		return next > cap ? cap : next;
	}
}

/// <summary>
/// Server policy governing portable gas canister (<c>GasCanister</c> / <c>DynamicGasCanister</c>)
/// overpressure bursts inside peaceful area claims.
/// </summary>
public enum ClaimPortableCanisterPolicy {
	/// <summary>
	/// Suppresses blast, cratering, and ignition spark only for canisters brought from outside a
	/// peaceful claim by a non-member; canisters originating inside the claim still burst normally.
	/// </summary>
	BlockImportedOutsider = 0,

	/// <summary>
	/// Suppresses blast, cratering, and ignition spark for any canister last held or dragged by
	/// a non-member inside a peaceful claim, regardless of where it originated.
	/// </summary>
	BlockAllOutsider = 1,

	/// <summary>Never suppresses portable canister bursts in peaceful claims.</summary>
	AllowAll = 2
}

/// <summary>
/// Pure provenance tracking and suppression logic for portable gas canisters entering or handled
/// inside peaceful area claims.
/// </summary>
public readonly struct CanisterProvenance {
	/// <summary><c>ReferenceId</c> of the last <c>Human</c> who picked up or dragged the canister.</summary>
	public long LastHandlerHumanId { get; }

	/// <summary>Claim ID where the canister originated for the current custody chain, or <c>0</c> if outside.</summary>
	public int OriginClaimId { get; }

	/// <summary>Whether <see cref="LastHandlerHumanId"/> was a member of <see cref="OriginClaimId"/> when touching it.</summary>
	public bool LastHandlerWasClaimMember { get; }

	/// <summary>Creates a provenance snapshot for a portable canister.</summary>
	public CanisterProvenance(long lastHandlerHumanId, int originClaimId, bool lastHandlerWasClaimMember) {
		LastHandlerHumanId = lastHandlerHumanId;
		OriginClaimId = originClaimId;
		LastHandlerWasClaimMember = lastHandlerWasClaimMember;
	}

	/// <summary>
	/// Updates provenance when <paramref name="actorHumanId"/> picks up or drags a canister located
	/// in <paramref name="currentClaimId"/> (<c>0</c> when outside any protecting claim).
	/// Prevents outsiders from laundering an imported canister's origin by dropping and re-picking it
	/// inside a claim, while preserving local origin when an outsider grabs an unsecured canister
	/// already sitting inside the claim.
	/// </summary>
	public static CanisterProvenance RecordTouch(
		CanisterProvenance? previous,
		long actorHumanId,
		int currentClaimId,
		bool actorIsMemberOfCurrentClaim
	) {
		if (!previous.HasValue) {
			return new CanisterProvenance(actorHumanId, currentClaimId, actorIsMemberOfCurrentClaim);
		}
		if (actorIsMemberOfCurrentClaim) {
			return new CanisterProvenance(actorHumanId, currentClaimId, lastHandlerWasClaimMember: true);
		}
		CanisterProvenance prev = previous.Value;
		if (prev.LastHandlerWasClaimMember) {
			return new CanisterProvenance(actorHumanId, currentClaimId, lastHandlerWasClaimMember: false);
		}
		int preservedOrigin = currentClaimId == prev.OriginClaimId ? prev.OriginClaimId : 0;
		return new CanisterProvenance(actorHumanId, preservedOrigin, lastHandlerWasClaimMember: false);
	}

	/// <summary>
	/// Evaluates whether a canister bursting inside a peaceful claim (<paramref name="targetClaimId"/>)
	/// should have its blast, cratering, and ignition spark suppressed under <paramref name="policy"/>.
	/// </summary>
	public static bool ShouldSuppressInPeacefulClaim(
		ClaimPortableCanisterPolicy policy,
		CanisterProvenance? provenance,
		int targetClaimId,
		bool lastHandlerIsMemberOfTarget
	) {
		if (policy == ClaimPortableCanisterPolicy.AllowAll || targetClaimId <= 0 || !provenance.HasValue) {
			return false;
		}
		if (lastHandlerIsMemberOfTarget) {
			return false;
		}
		if (policy == ClaimPortableCanisterPolicy.BlockAllOutsider) {
			return true;
		}
		return provenance.Value.OriginClaimId != targetClaimId;
	}
}
