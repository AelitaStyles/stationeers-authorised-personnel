// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Authoritative runtime registry of live <see cref="ClaimFlag"/> and <see cref="ClaimMotherboard"/>
/// instances, polygon rebuilding, room-subclaim authorisation, weapon gating, and mutual contest state.
/// </summary>
internal static class AreaClaimRegistry {
	private static readonly List<ClaimFlag> Flags = new();
	private static readonly List<ClaimMotherboard> Boards = new();
	private static readonly Dictionary<int, AreaClaimPolygon> PolygonsByClaimId = new();
	private static readonly Dictionary<int, int> FlagCountByClaimId = new();

	private static bool _polygonsDirty = true;
	private static volatile AreaClaimPolygon[] _peacefulPolygons = Array.Empty<AreaClaimPolygon>();
	private static volatile bool _hasAnyProtectingClaims;

	/// <summary>Lock-free fast check indicating whether any claim is currently protecting territory.</summary>
	public static bool HasProtectingClaims => _hasAnyProtectingClaims;

	/// <summary>Registers a live <see cref="ClaimFlag"/> and invalidates cached polygons.</summary>
	public static void RegisterFlag(ClaimFlag flag) {
		if (flag != null && !Flags.Contains(flag)) {
			Flags.Add(flag);
			_polygonsDirty = true;
		}
	}

	/// <summary>Unregisters a destroyed <see cref="ClaimFlag"/> and invalidates cached polygons.</summary>
	public static void UnregisterFlag(ClaimFlag flag) {
		if (flag != null && Flags.Remove(flag)) {
			_polygonsDirty = true;
		}
	}

	/// <summary>Marks claim polygons dirty after a flag's Claim ID or position changes.</summary>
	public static void MarkFlagsDirty() => _polygonsDirty = true;

	/// <summary>Copies all live, placed <see cref="ClaimFlag"/> structures (excluding ghost cursors) into <paramref name="output"/>.</summary>
	public static void CollectPlacedFlags(List<ClaimFlag> output, ClaimFlag exclude) {
		output.Clear();
		for (int i = Flags.Count - 1; i >= 0; i--) {
			ClaimFlag flag = Flags[i];
			if (!flag.IsAlive()) {
				Flags.RemoveAt(i);
				continue;
			}
			if (flag == exclude || flag.ReferenceId == 0L) {
				continue;
			}
			output.Add(flag);
		}
	}

	/// <summary>Registers a live <see cref="ClaimMotherboard"/>.</summary>
	public static void RegisterBoard(ClaimMotherboard board) {
		if (board != null && !Boards.Contains(board)) {
			Boards.Add(board);
		}
	}

	/// <summary>Returns <c>true</c> if <paramref name="board"/> is currently registered.</summary>
	public static bool ContainsBoard(ClaimMotherboard board) => board != null && Boards.Contains(board);

	/// <summary>Unregisters a destroyed <see cref="ClaimMotherboard"/>.</summary>
	public static void UnregisterBoard(ClaimMotherboard board) {
		if (board != null && Boards.Remove(board)) {
			RefreshSnapshots();
		}
	}

	/// <summary>Clears all tracked flags, boards, and polygons on <c>WorldManager.ClearWorld</c>.</summary>
	public static void Clear() {
		Flags.Clear();
		Boards.Clear();
		PolygonsByClaimId.Clear();
		FlagCountByClaimId.Clear();
		_polygonsDirty = true;
		_peacefulPolygons = Array.Empty<AreaClaimPolygon>();
		_hasAnyProtectingClaims = false;
		AreaClaimPlayerExplosiveScopePatches.ClearTracking();
		AreaClaimPortableCanisterPatches.ClearTracking();
	}

	/// <summary>
	/// Rebuilds the immutable lock-free snapshots used by hot-path and background-thread
	/// damage and explosion guards. Must be called from the main thread when board status
	/// or polygons change.
	/// </summary>
	public static void RefreshSnapshots() {
		EnsurePolygonsBuilt();
		RefreshSnapshotsCore();
	}

	/// <summary>Rebuilds the peaceful-polygon array and protecting-claim flag from current polygons without re-grouping flags.</summary>
	private static void RefreshSnapshotsCore() {
		PruneDeadBoards();

		List<AreaClaimPolygon> peaceful = new();
		bool anyProtecting = false;
		for (int i = 0; i < Boards.Count; i++) {
			ClaimMotherboard board = Boards[i];
			if (!board.IsProtecting || board.ClaimId <= 0) {
				continue;
			}
			if (!PolygonsByClaimId.TryGetValue(board.ClaimId, out AreaClaimPolygon poly) || !poly.IsValid) {
				continue;
			}
			anyProtecting = true;
			if (board.Status != AreaClaimStatus.Contested) {
				peaceful.Add(poly);
			}
		}

		_hasAnyProtectingClaims = anyProtecting;
		_peacefulPolygons = peaceful.Count > 0 ? peaceful.ToArray() : Array.Empty<AreaClaimPolygon>();
	}

	/// <summary>
	/// Thread-safe, lock-free check returning <c>true</c> when <paramref name="worldPos"/> lies inside
	/// a peaceful (<see cref="AreaClaimStatus.Active"/> or <see cref="AreaClaimStatus.GracePeriod"/>)
	/// claim. Contested claims return <c>false</c> so explosions and structural damage remain enabled.
	/// </summary>
	public static bool IsPeacefullyProtected(Vector3 worldPos) {
		AreaClaimPolygon[] snapshot = _peacefulPolygons;
		for (int i = 0; i < snapshot.Length; i++) {
			if (snapshot[i].ContainsPoint(worldPos.x, worldPos.z)) {
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Returns <c>true</c> when a horizontal blast circle intersects any peaceful claim in which
	/// <paramref name="actor"/> is not a claim member. Contested claims are excluded.
	/// </summary>
	public static bool AnyPeacefulClaimBlocksExplosive(Vector3 center, float radius, Human actor) {
		if (_peacefulPolygons.Length == 0) {
			return false;
		}
		EnsurePolygonsBuilt();
		PruneDeadBoards();
		bool actorAlive = actor.IsAlive();
		for (int i = 0; i < Boards.Count; i++) {
			ClaimMotherboard board = Boards[i];
			if (!board.IsProtecting || board.Status == AreaClaimStatus.Contested || board.ClaimId <= 0) {
				continue;
			}
			if (!PolygonsByClaimId.TryGetValue(board.ClaimId, out AreaClaimPolygon poly) || !poly.IntersectsCircle(center.x, center.z, radius)) {
				continue;
			}
			if (!actorAlive || !board.IsClaimMember(actor)) {
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Returns whether a player explosive triggered by <paramref name="actor"/> may damage a target
	/// at <paramref name="worldPos"/>. Permitted outside peaceful claims, in Contested claims, or
	/// inside a peaceful claim when <paramref name="actor"/> has build/mine permission there.
	/// </summary>
	public static bool CanExplosiveDamageAt(Vector3 worldPos, Human actor) {
		if (!IsPeacefullyProtected(worldPos)) {
			return true;
		}
		return actor.IsAlive() && CanBuildOrMineAt(worldPos, actor);
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="candidate"/> overlaps another claim's valid polygon
	/// that either is already protecting or has a live power/relay lock with deterministic load priority
	/// (lower Claim ID). Unpowered, inactive ghost claims never block a powered claim from activating.
	/// </summary>
	public static bool HasOverlapConflict(int claimId, AreaClaimPolygon candidate, out int conflictingClaimId) {
		conflictingClaimId = 0;
		if (claimId <= 0 || candidate == null || !candidate.IsValid) {
			return false;
		}
		EnsurePolygonsBuilt();
		PruneDeadBoards();

		for (int i = 0; i < Boards.Count; i++) {
			ClaimMotherboard other = Boards[i];
			if (other.ClaimId <= 0 || other.ClaimId == claimId) {
				continue;
			}
			if (!PolygonsByClaimId.TryGetValue(other.ClaimId, out AreaClaimPolygon otherPoly) || !otherPoly.IsValid) {
				continue;
			}
			if (!candidate.Overlaps(otherPoly)) {
				continue;
			}
			if (other.IsProtecting || other.IsServerClaim || (other.HasLiveLock && other.ClaimId < claimId)) {
				conflictingClaimId = other.ClaimId;
				return true;
			}
		}
		return false;
	}

	/// <summary>Returns the current polygon for <paramref name="claimId"/>, rebuilding if dirty.</summary>
	public static AreaClaimPolygon GetPolygon(int claimId, out int flagCount) {
		EnsurePolygonsBuilt();
		FlagCountByClaimId.TryGetValue(claimId, out flagCount);
		return PolygonsByClaimId.TryGetValue(claimId, out AreaClaimPolygon poly) ? poly : null;
	}

	/// <summary>
	/// Copies the ordered perimeter flag XZ coordinates for <paramref name="claimId"/> into <paramref name="output"/>
	/// (or raw flag coordinates when fewer than 3 flags are placed) for schematic rendering.
	/// </summary>
	public static void CollectClaimFlagPositions(int claimId, List<Vertex2D> output) {
		output.Clear();
		if (claimId <= 0) {
			return;
		}
		AreaClaimPolygon poly = GetPolygon(claimId, out _);
		if (poly != null && poly.Vertices.Count >= 3) {
			IReadOnlyList<Vertex2D> verts = poly.Vertices;
			for (int i = 0; i < verts.Count; i++) {
				output.Add(verts[i]);
			}
			return;
		}
		for (int i = Flags.Count - 1; i >= 0; i--) {
			ClaimFlag flag = Flags[i];
			if (!flag.IsAlive()) {
				Flags.RemoveAt(i);
				continue;
			}
			if (flag.ClaimId == claimId && flag.ReferenceId != 0L) {
				Vector3 pos = flag.Position;
				output.Add(new Vertex2D(pos.x, pos.z));
			}
		}
	}

	/// <summary>Returns <c>true</c> if another live <see cref="ClaimMotherboard"/> already owns <paramref name="claimId"/>.</summary>
	public static bool IsClaimIdTakenByOther(int claimId, ClaimMotherboard self) {
		if (claimId <= 0) {
			return false;
		}
		PruneDeadBoards();
		for (int i = 0; i < Boards.Count; i++) {
			if (Boards[i] != self && Boards[i].ClaimId == claimId) {
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Returns whether <paramref name="target"/> may be probed by an ID Cracker.
	/// Unclaimed areas, <see cref="AreaClaimStatus.Contested"/> claims, and
	/// <see cref="AreaClaimStatus.Derelict"/> claims permit cracking all locked devices;
	/// peaceful claims (<see cref="AreaClaimStatus.Active"/> / <see cref="AreaClaimStatus.GracePeriod"/>)
	/// and Server Claims block ID Cracking on all devices inside (and on their hosting
	/// <see cref="ClaimMotherboard"/> Computer).
	/// </summary>
	public static bool CanCrackThing(Thing target) {
		if (!target.IsAlive()) {
			return false;
		}
		if (target is Computer computer
			&& computer.CurrentMotherboard is ClaimMotherboard hostedBoard
			&& hostedBoard.IsAlive()
			&& IsCrackBlockedByBoard(hostedBoard)) {
			return false;
		}
		if (TryFindProtectingClaimAt(target.Position, out ClaimMotherboard areaBoard)
			&& IsCrackBlockedByBoard(areaBoard)) {
			return false;
		}
		return true;
	}

	/// <summary>Returns <c>true</c> when <paramref name="board"/> actively protects its claim and forbids ID cracking.</summary>
	private static bool IsCrackBlockedByBoard(ClaimMotherboard board) =>
		board.IsProtecting
		&& (board.IsServerClaim || board.Status is not (AreaClaimStatus.Contested or AreaClaimStatus.Derelict));

	/// <summary>Finds the live <see cref="ClaimMotherboard"/> owning <paramref name="claimId"/>, or <c>null</c>.</summary>
	public static ClaimMotherboard FindBoardByClaimId(int claimId) {
		if (claimId <= 0) {
			return null;
		}
		PruneDeadBoards();
		for (int i = 0; i < Boards.Count; i++) {
			if (Boards[i].ClaimId == claimId) {
				return Boards[i];
			}
		}
		return null;
	}

	/// <summary>Copies all live <see cref="ClaimMotherboard"/> instances with a non-zero Claim ID into <paramref name="output"/>.</summary>
	public static void CollectActiveBoards(List<ClaimMotherboard> output) {
		output.Clear();
		PruneDeadBoards();
		for (int i = 0; i < Boards.Count; i++) {
			if (Boards[i].ClaimId > 0) {
				output.Add(Boards[i]);
			}
		}
	}

	/// <summary>Finds the first protecting (Active, GracePeriod, or Contested) claim covering <paramref name="worldPos"/>.</summary>
	public static bool TryFindProtectingClaimAt(Vector3 worldPos, out ClaimMotherboard owner) {
		owner = null;
		EnsurePolygonsBuilt();
		PruneDeadBoards();

		for (int i = 0; i < Boards.Count; i++) {
			ClaimMotherboard board = Boards[i];
			if (!board.IsProtecting || board.ClaimId <= 0) {
				continue;
			}
			if (PolygonsByClaimId.TryGetValue(board.ClaimId, out AreaClaimPolygon poly)
				&& poly.IsValid
				&& poly.ContainsPoint(worldPos.x, worldPos.z)) {
				owner = board;
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Returns whether <paramref name="actor"/> is allowed to construct, deconstruct, or mine at <paramref name="worldPos"/>.
	/// </summary>
	public static bool CanBuildOrMineAt(Vector3 worldPos, Human actor) =>
		AreaClaimRoomGuard.CanBuildOrMineAt(worldPos, actor);

	/// <summary>
	/// Returns whether <paramref name="actor"/> is allowed to construct, modify, or dismantle <paramref name="structure"/>,
	/// enforcing boundary-wall protection and optional adjacent-room merging on <see cref="CollisionType.BlockFace"/> structures.
	/// </summary>
	public static bool CanModifyStructure(Structure structure, Human actor) =>
		AreaClaimRoomGuard.CanModifyStructure(structure, actor);

	/// <summary>
	/// Returns whether <paramref name="actor"/> is allowed to construct <paramref name="prefab"/> at
	/// <paramref name="worldPos"/> with <paramref name="rotation"/>.
	/// </summary>
	public static bool CanConstructPrefab(Structure prefab, Vector3 worldPos, Quaternion rotation, Human actor) =>
		AreaClaimRoomGuard.CanConstructPrefab(prefab, worldPos, rotation, actor);

	/// <summary>
	/// Returns whether <paramref name="actor"/> may deconstruct or relabel <paramref name="flag"/>,
	/// optionally reassigning it to <paramref name="targetClaimId"/>.
	/// Prevents non-members from dismantling a protecting claim's boundary flags or injecting
	/// remote flags into another faction's claim to warp its polygon and power draw.
	/// </summary>
	public static bool CanModifyClaimFlag(ClaimFlag flag, Human actor, int targetClaimId = -1) {
		if (!flag.IsAlive()) {
			return false;
		}
		if (!CanBuildOrMineAt(flag.Position, actor)) {
			return false;
		}
		if (flag.ClaimId > 0) {
			ClaimMotherboard existing = FindBoardByClaimId(flag.ClaimId);
			if (existing != null && existing.IsProtecting && (!actor.IsAlive() || !existing.IsClaimMember(actor))) {
				return false;
			}
		}
		if (targetClaimId > 0 && targetClaimId != flag.ClaimId) {
			ClaimMotherboard target = FindBoardByClaimId(targetClaimId);
			if (target != null && (!actor.IsAlive() || !target.IsClaimMember(actor))) {
				return false;
			}
			if (WouldFlagOverlapOtherClaim(flag, targetClaimId)) {
				return false;
			}
		}
		return true;
	}

	/// <summary>Tests whether assigning <paramref name="candidateFlag"/> to <paramref name="targetClaimId"/> would overlap another claim.</summary>
	private static bool WouldFlagOverlapOtherClaim(ClaimFlag candidateFlag, int targetClaimId) {
		List<Vertex2D> verts = new();
		for (int i = Flags.Count - 1; i >= 0; i--) {
			ClaimFlag existing = Flags[i];
			if (!existing.IsAlive()) {
				Flags.RemoveAt(i);
				continue;
			}
			if (existing == candidateFlag || existing.ClaimId == targetClaimId) {
				Vector3 pos = existing.Position;
				verts.Add(new Vertex2D(pos.x, pos.z));
			}
		}
		if (verts.Count < 3) {
			return false;
		}
		AreaClaimPolygon candidate = new(verts, AuthorisedPersonnelConfig.ClaimMaxFlagSpacingMeters);
		return HasOverlapConflict(targetClaimId, candidate, out _);
	}

	/// <summary>
	/// Returns whether weapon or restraint use by <paramref name="actor"/> is permitted at <paramref name="worldPos"/>.
	/// Unclaimed areas, <see cref="AreaClaimStatus.Contested"/> claims, and peaceful claims where
	/// <paramref name="actor"/> is a claim member allow weapons; outsiders in peaceful claims are blocked.
	/// </summary>
	public static bool CanUseWeaponAt(Vector3 worldPos, Human actor = null) {
		if (!TryFindProtectingClaimAt(worldPos, out ClaimMotherboard board)) {
			return true;
		}
		if (board.Status == AreaClaimStatus.Contested) {
			return true;
		}
		return actor.IsAlive() && board.IsClaimMember(actor);
	}

	/// <summary>Populates <paramref name="output"/> with vanilla <see cref="Room.RoomId"/>s lying inside <paramref name="claimId"/>'s polygon.</summary>
	public static void CollectRoomsInClaim(int claimId, List<long> output) {
		output.Clear();
		AreaClaimPolygon poly = GetPolygon(claimId, out _);
		List<Room> rooms = ResolveWorldRooms();
		if (poly == null || !poly.HasGeometry || rooms == null) {
			return;
		}
		int roomCount = rooms.Count;
		for (int i = 0; i < roomCount; i++) {
			if (!TryGetRoomAt(rooms, i, out Room room)) {
				break;
			}
			if (IsEligibleRoom(room) && IsAnyRoomGridInPolygon(room, poly) && !output.Contains(room.RoomId)) {
				output.Add(room.RoomId);
			}
		}
	}

	/// <summary>Returns the current grid-cell count for a vanilla room, or <c>0</c> if unavailable.</summary>
	public static int GetRoomGridCount(long roomId) {
		if (roomId == 0L || RoomController.World == null) {
			return 0;
		}
		Room room = RoomController.Get(roomId);
		return room?.Grids != null ? room.Grids.Count : 0;
	}

	/// <summary>Snapshots all current <see cref="RoomCell"/> coordinates belonging to vanilla room <paramref name="roomId"/>.</summary>
	public static List<RoomCell> SnapshotRoomCells(long roomId) =>
		AreaClaimRoomGuard.SnapshotRoomCells(roomId);

	/// <summary>Returns the active world room list, falling back cleanly across controller references.</summary>
	private static List<Room> ResolveWorldRooms() =>
		RoomController.World?.Rooms
		?? GridController.World?.RoomController?.Rooms
		?? Room.AllRooms;

	/// <summary>Safely reads <paramref name="rooms"/>[<paramref name="index"/>] while tolerating concurrent room-evaluator updates.</summary>
	private static bool TryGetRoomAt(List<Room> rooms, int index, out Room room) {
		try {
			if (index < rooms.Count) {
				room = rooms[index];
				return true;
			}
		} catch (ArgumentOutOfRangeException) {
			// Room list shrank on the background evaluator thread; stop iteration cleanly.
		}
		room = null;
		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="room"/> is a live, addressable vanilla room.</summary>
	private static bool IsEligibleRoom(Room room) =>
		room != null && !room.IsDeletionCandidate && room.RoomId != 0L;

	/// <summary>Returns <c>true</c> if any grid cell of <paramref name="room"/> lies inside <paramref name="poly"/> (tolerant of background room updates).</summary>
	private static bool IsAnyRoomGridInPolygon(Room room, AreaClaimPolygon poly) {
		List<WorldGrid> grids = room.Grids;
		if (grids == null) {
			return false;
		}
		int gridCount = grids.Count;
		for (int i = 0; i < gridCount; i++) {
			WorldGrid grid;
			try {
				if (i >= grids.Count) {
					break;
				}
				grid = grids[i];
			} catch (ArgumentOutOfRangeException) {
				break;
			}
			Vector3 sample = grid.Value.ToVector3();
			if (poly.ContainsPoint(sample.x, sample.z)) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Allocates an unused Claim ID (<c>1..9999</c>) for a freshly placed motherboard.</summary>
	public static int AllocateClaimId() {
		PruneDeadBoards();
		for (int candidate = 1; candidate <= 9999; candidate++) {
			if (FindBoardByClaimId(candidate) == null) {
				return candidate;
			}
		}
		return 1;
	}

	/// <summary>Re-groups live claim flags by Claim ID and rebuilds cached XZ polygons when marked dirty.</summary>
	private static void EnsurePolygonsBuilt() {
		if (!_polygonsDirty) {
			return;
		}
		_polygonsDirty = false;
		PolygonsByClaimId.Clear();
		FlagCountByClaimId.Clear();

		Dictionary<int, List<Vertex2D>> grouped = new();
		for (int i = Flags.Count - 1; i >= 0; i--) {
			ClaimFlag flag = Flags[i];
			if (!flag.IsAlive()) {
				Flags.RemoveAt(i);
				continue;
			}
			int id = flag.ClaimId;
			if (id <= 0) {
				continue;
			}
			if (!grouped.TryGetValue(id, out List<Vertex2D> verts)) {
				verts = new List<Vertex2D>();
				grouped[id] = verts;
			}
			Vector3 pos = flag.Position;
			verts.Add(new Vertex2D(pos.x, pos.z));
		}

		float maxSpacing = AuthorisedPersonnelConfig.ClaimMaxFlagSpacingMeters;
		foreach (KeyValuePair<int, List<Vertex2D>> kvp in grouped) {
			FlagCountByClaimId[kvp.Key] = kvp.Value.Count;
			if (kvp.Value.Count >= 3) {
				AreaClaimPolygon poly = new(kvp.Value, maxSpacing);
				if (poly.IsValid || poly.HasOversizedEdge) {
					PolygonsByClaimId[kvp.Key] = poly;
				}
			}
		}
		RefreshSnapshotsCore();
	}

	/// <summary>Evicts destroyed <see cref="ClaimMotherboard"/> entries from the live registry list.</summary>
	private static void PruneDeadBoards() {
		for (int i = Boards.Count - 1; i >= 0; i--) {
			if (!Boards[i].IsAlive()) {
				Boards.RemoveAt(i);
			}
		}
	}
}
