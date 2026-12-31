// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Pipes;
using AuthorisedPersonnel.Access;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Claims;

/// <summary>Evaluates room-subclaim cell and boundary-wall access for <see cref="ClaimMotherboard"/>.</summary>
internal static class AreaClaimRoomGuard {
	public static bool CanBuildOrMineAt(Vector3 worldPos, Human actor) {
		if (!AreaClaimRegistry.TryFindProtectingClaimAt(worldPos, out ClaimMotherboard board)) {
			return true;
		}
		if (!actor.IsAlive()) {
			return false;
		}
		if (board.IsClaimMember(actor)) {
			return true;
		}
		WorldGrid wg = new(worldPos);
		return board.HasCellSubclaimAccess(ToRoomCell(wg), GetLiveRoomId(wg), actor);
	}

	public static bool CanModifyStructure(Structure structure, Human actor) {
		if (!structure.IsAlive()) {
			return true;
		}
		Vector3 pos = structure.ThingTransformPosition;
		if (!AreaClaimRegistry.TryFindProtectingClaimAt(pos, out ClaimMotherboard board)) {
			return true;
		}
		if (!actor.IsAlive()) {
			return false;
		}
		if (board.IsClaimMember(actor)) {
			return true;
		}
		if (structure.StructureCollisionType == CollisionType.BlockFace) {
			return CanModifyBlockFace(board, structure.BlockingGrids, pos, structure.ThingTransformRotation, actor);
		}
		WorldGrid wg = new(pos);
		return board.HasCellSubclaimAccess(ToRoomCell(wg), GetLiveRoomId(wg), actor);
	}

	public static bool CanConstructPrefab(Structure prefab, Vector3 worldPos, Quaternion rotation, Human actor) {
		if (!AreaClaimRegistry.TryFindProtectingClaimAt(worldPos, out ClaimMotherboard board)) {
			return true;
		}
		if (!actor.IsAlive()) {
			return false;
		}
		if (board.IsClaimMember(actor)) {
			return true;
		}
		if (prefab != null && prefab.StructureCollisionType == CollisionType.BlockFace) {
			return CanModifyBlockFace(board, null, worldPos, rotation, actor);
		}
		WorldGrid wg = new(worldPos);
		return board.HasCellSubclaimAccess(ToRoomCell(wg), GetLiveRoomId(wg), actor);
	}

	public static List<RoomCell> SnapshotRoomCells(long roomId) {
		List<RoomCell> snapshot = new();
		if (roomId == 0L || RoomController.World == null) {
			return snapshot;
		}
		Room room = RoomController.Get(roomId);
		List<WorldGrid> grids = room?.Grids;
		if (grids == null || grids.Count == 0) {
			return snapshot;
		}
		int limit = Math.Min(grids.Count, RoomSubclaim.MaxSnapshottedCells);
		for (int i = 0; i < limit; i++) {
			WorldGrid wg;
			try {
				if (i >= grids.Count) {
					break;
				}
				wg = grids[i];
			} catch (ArgumentOutOfRangeException) {
				break;
			}
			snapshot.Add(ToRoomCell(wg));
		}
		return snapshot;
	}

	public static bool HasCellSubclaimAccess(
		IReadOnlyList<RoomSubclaim> subclaims,
		RoomCell cell,
		long liveRoomId,
		Human actor
	) {
		if (subclaims == null || subclaims.Count == 0 || !actor.IsAlive()) {
			return false;
		}
		List<AccessCode> codes = DeviceLockRegistry.CollectValidCodes(actor);
		return RoomSubclaimPolicy.CanAccessCell(subclaims, cell, liveRoomId, codes, (int)WorldManager.DaysPast);
	}

	public static bool CanModifySubclaimFace(
		IReadOnlyList<RoomSubclaim> subclaims,
		RoomCell sideA,
		long liveRoomIdA,
		RoomCell sideB,
		long liveRoomIdB,
		Human actor
	) {
		if (subclaims == null || subclaims.Count == 0 || !actor.IsAlive()) {
			return false;
		}
		List<AccessCode> codes = DeviceLockRegistry.CollectValidCodes(actor);
		return RoomSubclaimPolicy.CanModifyFaceBetween(
			subclaims, sideA, liveRoomIdA, sideB, liveRoomIdB, codes, (int)WorldManager.DaysPast);
	}

	private static bool CanModifyBlockFace(
		ClaimMotherboard board,
		Grid3[] blockingGrids,
		Vector3 worldPos,
		Quaternion rotation,
		Human actor
	) {
		if (blockingGrids != null && blockingGrids.Length > 0) {
			for (int i = 0; i < blockingGrids.Length; i++) {
				Grid3 g = blockingGrids[i];
				WorldGrid sideA = new(g);
				Grid3 offset = g - sideA.Value;
				WorldGrid sideB = new(g + offset);
				if (!board.CanModifySubclaimFace(ToRoomCell(sideA), GetLiveRoomId(sideA), ToRoomCell(sideB), GetLiveRoomId(sideB), actor)) {
					return false;
				}
			}
			return true;
		}

		Vector3 forward = rotation * Vector3.forward;
		WorldGrid front = new(worldPos + (forward * 0.5f));
		WorldGrid back = new(worldPos - (forward * 0.5f));
		return board.CanModifySubclaimFace(ToRoomCell(front), GetLiveRoomId(front), ToRoomCell(back), GetLiveRoomId(back), actor);
	}

	private static RoomCell ToRoomCell(WorldGrid grid) => new(grid.Value.x, grid.Value.y, grid.Value.z);

	private static long GetLiveRoomId(WorldGrid grid) {
		Room room = RoomController.World?.GetRoom(grid);
		return room != null ? room.RoomId : 0L;
	}
}

/// <summary>Manages room-subclaim upserts, auto-splitting on live room partitions, and sibling coalescing.</summary>
internal static class ClaimSubclaimLifecycle {
	public static RoomSubclaim UpsertSubclaim(
		List<RoomSubclaim> subclaims,
		long roomId,
		string label,
		string tenantMask,
		int expiryDay,
		bool allowMerge,
		IReadOnlyList<RoomCell> cells,
		bool forceReplaceCells,
		long groupId
	) {
		if (subclaims == null || roomId == 0L) {
			return null;
		}
		string cleanLabel = XmlSanitiser.SanitiseLabel(label, 24);
		string cleanMask = AccessMask.TryParse(tenantMask ?? string.Empty, out AccessMask parsed) && parsed.IsSet
			? parsed.Pattern
			: string.Empty;
		int cleanExpiry = Math.Max(0, expiryDay);

		RoomSubclaim existing = FindSubclaimById(subclaims, roomId);
		if (existing != null) {
			UpdateExistingSubclaim(existing, cleanLabel, cleanMask, cleanExpiry, allowMerge, cells, forceReplaceCells, groupId);
			return existing;
		}
		RoomSubclaim created = new() {
			RoomId = roomId,
			GroupId = groupId != 0L ? groupId : roomId,
			Label = cleanLabel,
			TenantMask = cleanMask,
			ExpiryDay = cleanExpiry,
			AllowMerge = allowMerge
		};
		if (cells != null) {
			created.SetCells(cells);
		}
		subclaims.Add(created);
		return created;
	}

	public static void ReconcileSubclaims(ClaimMotherboard board, List<RoomSubclaim> subclaims) {
		if (!NetworkRoles.IsAuthoritative
			|| GameManager.GameState != GameState.Running
			|| board == null
			|| subclaims == null
			|| subclaims.Count == 0
			|| RoomController.World == null) {
			return;
		}
		List<long> removedIds = new();
		List<RoomSubclaim> updated = new();
		if (!RoomSubclaimPolicy.ReconcileWithLiveRooms(subclaims, ResolveLiveRoomIdForCell, removedIds, updated)) {
			return;
		}
		if (!NetworkManager.IsServer) {
			return;
		}
		for (int i = 0; i < removedIds.Count; i++) {
			AreaClaimNetwork.BroadcastSubclaim(board, removedIds[i], remove: true, string.Empty, string.Empty, 0, allowMerge: false, groupId: 0L, cells: null);
		}
		for (int i = 0; i < updated.Count; i++) {
			RoomSubclaim s = updated[i];
			AreaClaimNetwork.BroadcastSubclaim(board, s.RoomId, remove: false, s.Label, s.TenantMask, s.ExpiryDay, s.AllowMerge, s.GroupId, s.Cells);
		}
	}

	public static bool IsLiveRoomCoveredBySubclaims(long roomId, IReadOnlyList<RoomSubclaim> subclaims) {
		if (roomId == 0L || subclaims == null || subclaims.Count == 0) {
			return false;
		}
		List<RoomCell> liveCells = AreaClaimRoomGuard.SnapshotRoomCells(roomId);
		return RoomSubclaimPolicy.AreCellsCoveredBySubclaims(subclaims, liveCells);
	}

	private static RoomSubclaim FindSubclaimById(List<RoomSubclaim> subclaims, long roomId) {
		for (int i = 0; i < subclaims.Count; i++) {
			if (subclaims[i].RoomId == roomId) {
				return subclaims[i];
			}
		}
		return null;
	}

	private static void UpdateExistingSubclaim(
		RoomSubclaim existing,
		string cleanLabel,
		string cleanMask,
		int cleanExpiry,
		bool allowMerge,
		IReadOnlyList<RoomCell> cells,
		bool forceReplaceCells,
		long groupId
	) {
		bool tenantChanged = !string.Equals(existing.TenantMask, cleanMask, StringComparison.OrdinalIgnoreCase);
		existing.Label = cleanLabel;
		existing.TenantMask = cleanMask;
		existing.ExpiryDay = cleanExpiry;
		existing.AllowMerge = allowMerge;
		if (groupId != 0L) {
			existing.GroupId = groupId;
		} else if (tenantChanged || existing.GroupId == 0L) {
			existing.GroupId = existing.RoomId;
		}
		if (cells != null && (forceReplaceCells || !existing.HasSnapshottedCells)) {
			existing.SetCells(cells);
		}
	}

	private static long ResolveLiveRoomIdForCell(RoomCell cell) {
		Room room = RoomController.World?.GetRoom(new Grid3(cell.X, cell.Y, cell.Z));
		return room != null && !room.IsDeletionCandidate ? room.RoomId : 0L;
	}
}

/// <summary>Evaluates live polygon metrics, ODA Relay signal, inactivity, and grace period for <see cref="ClaimMotherboard"/>.</summary>
internal static class ClaimMotherboardEvaluator {
	/// <summary>Resolves the stable player client ID (SteamID) for <paramref name="actor"/>, falling back cleanly in offline singleplayer.</summary>
	public static ulong ResolveActorClientId(Human actor) {
		if (!actor.IsAlive()) {
			return 0UL;
		}
		if (actor.OwnerClientId != 0UL) {
			return actor.OwnerClientId;
		}
		if (actor == Human.LocalHuman) {
			return NetworkManager.LocalClientId != 0UL
				? NetworkManager.LocalClientId
				: ClaimRosterRules.OfflineSingleplayerClientId;
		}
		return 0UL;
	}

	/// <summary>Returns <c>true</c> if <paramref name="actor"/> is on <paramref name="board"/>'s explicit roster (or Admin/unlocked while empty).</summary>
	public static bool IsClaimMember(ClaimMotherboard board, Human actor, IReadOnlyList<ClaimMember> members) {
		if (!actor.IsAlive()) {
			return false;
		}
		ulong clientId = ResolveActorClientId(actor);
		Thing target = board.AccessTarget;
		bool hasLock = DeviceLockRegistry.HasMkIILock(target);
		bool isAdmin = hasLock && DeviceLockRegistry.CanAdminister(target, actor);
		return ClaimRosterRules.IsMember(members, clientId, hasLock, isAdmin);
	}

	/// <summary>Clears any stale error flag on the hosting <see cref="Computer"/> when a Claim Motherboard is inserted.</summary>
	public static void ClearHostErrorIfNeeded(IComputer parentComputer) {
		if (parentComputer is Computer host && host.IsAlive() && host.Error != 0) {
			host.CheckStatus();
		}
	}

	/// <summary>Recomputes polygon validity, satellite lock, inactivity, power draw, and protection status for <see cref="ClaimMotherboard"/>.</summary>
	public static void Evaluate(ClaimMotherboard board, float dt) {
		AreaClaimPolygon poly = AreaClaimRegistry.GetPolygon(board.ClaimId, out int flagCount);
		bool hasValidPoly = poly != null && poly.IsValid;
		bool oversized = poly != null && poly.HasOversizedEdge;
		float signal = EvaluateHostSignal(board, out bool hostPowered);
		bool hasLock = hostPowered && signal >= OdaRelaySatellite.LockedSignalThreshold;
		bool hasOverlap = hasValidPoly && AreaClaimRegistry.HasOverlapConflict(board.ClaimId, poly, out _);
		float maxEdge = poly != null ? poly.MaxEdgeLengthMeters : 0f;

		if (!hasValidPoly || hasOverlap) {
			CommitMetrics(board, flagCount, oversized, hasOverlap, hasLock, maxEdge, 0f, 0f, signal, 0f, board.InactiveSeconds, ContestTimers.None, AreaClaimStatus.Inactive);
			return;
		}

		if (board.IsServerClaim) {
			CommitMetrics(board, flagCount, false, false, true, maxEdge, poly.AreaSquareMeters, 0f, signal, 0f, 0f, ContestTimers.None, AreaClaimStatus.Active);
			return;
		}

		ContestTimers nextTimers = board.ContestTimers.Step(dt, board.ContestedWithClaimId > 0, out bool ceasefireCompleted);
		if (ceasefireCompleted && NetworkRoles.IsAuthoritative && GameManager.GameState == GameState.Running) {
			AreaClaimContestCoordinator.CompleteCeasefirePair(board);
			return;
		}

		bool isLiveContest = board.ContestedWithClaimId > 0 && !nextTimers.IsPrepActive;
		float expiryDays = AuthorisedPersonnelConfig.ClaimInactivityExpiryDays;
		float nextInactive = EvaluateInactivity(board, poly, hasLock, dt, expiryDays);
		AreaClaimStatus status = ResolveStatus(hasLock, isLiveContest, board.GraceRemainingSeconds, nextInactive, expiryDays, dt, out float nextGrace);
		float powerWatts = AreaClaimPolygon.ComputePowerWatts(poly.AreaSquareMeters, AuthorisedPersonnelConfig.ClaimPowerMultiplier);
		CommitMetrics(board, flagCount, false, false, hasLock, maxEdge, poly.AreaSquareMeters, powerWatts, signal, nextGrace, nextInactive, nextTimers, status);
	}

	/// <summary>Applies evaluated metrics to <paramref name="board"/> and broadcasts derelict transitions from the server.</summary>
	private static void CommitMetrics(
		ClaimMotherboard board,
		int flagCount,
		bool oversized,
		bool hasOverlap,
		bool hasLock,
		float maxEdge,
		float areaSqM,
		float powerWatts,
		float signal,
		float grace,
		float inactiveSeconds,
		ContestTimers contestTimers,
		AreaClaimStatus status
	) {
		bool derelictChanged = board.ApplyLiveMetrics(flagCount, oversized, hasOverlap, hasLock, maxEdge, areaSqM, powerWatts, signal, grace, inactiveSeconds, contestTimers, status);
		if (derelictChanged && NetworkManager.IsServer) {
			AreaClaimNetwork.BroadcastDerelictState(board);
		}
	}

	/// <summary>Applies synced inactivity seconds from the server onto <paramref name="board"/>.</summary>
	public static void ApplySyncedInactivity(ClaimMotherboard board, float inactiveSeconds) {
		bool canUpdate = board.IsProtecting && board.Status is not (AreaClaimStatus.Contested or AreaClaimStatus.GracePeriod);
		AreaClaimStatus next = ClaimExpiryHelper.IsDerelict(inactiveSeconds, AuthorisedPersonnelConfig.ClaimInactivityExpiryDays)
			? AreaClaimStatus.Derelict
			: AreaClaimStatus.Active;
		board.ApplySyncedInactivity(inactiveSeconds, canUpdate, next);
	}

	/// <summary>Advances <paramref name="board"/>'s inactivity counter to the configured Derelict threshold.</summary>
	public static void ForceMarkDerelict(ClaimMotherboard board) {
		float expiryDays = AuthorisedPersonnelConfig.ClaimInactivityExpiryDays;
		float targetSeconds = expiryDays > 0f ? expiryDays * ClaimExpiryHelper.SecondsPerDay : ClaimExpiryHelper.SecondsPerDay;
		ApplySyncedInactivity(board, targetSeconds);
	}

	/// <summary>Reads the strongest ODA Relay signal from any powered Satellite Dish on the host Computer's data network.</summary>
	private static float EvaluateHostSignal(ClaimMotherboard board, out bool hostPowered) {
		Computer host = board.ParentComputer as Computer;
		hostPowered = host.IsAlive() && host.OnOff && host.Powered;
		CableNetwork net = hostPowered ? host.DataCable?.CableNetwork : null;
		return net != null ? OdaRelaySatellite.EvaluateNetworkSignal(net, out _, out _) : 0f;
	}

	/// <summary>Steps or resets the claim's server-uptime inactivity counter depending on whether a member is active.</summary>
	private static float EvaluateInactivity(ClaimMotherboard board, AreaClaimPolygon poly, bool hasLock, float dt, float expiryDays) {
		if (!GameManager.RunSimulation || GameManager.GameState != GameState.Running || !hasLock || board.ContestedWithClaimId > 0) {
			return board.InactiveSeconds;
		}
		bool memberActive = HasActiveMember(board, poly);
		return ClaimExpiryHelper.StepInactivity(board.InactiveSeconds, dt, memberActive, expiryDays);
	}

	/// <summary>Returns <c>true</c> if any living claim member is online (or inside the claim when unlocked with an empty roster).</summary>
	private static bool HasActiveMember(ClaimMotherboard board, AreaClaimPolygon poly) {
		bool hasExplicitRules = DeviceLockRegistry.HasMkIILock(board.AccessTarget) || board.Members.Count > 0;
		List<Human> humans = Human.AllHumans;
		for (int i = 0; i < humans.Count; i++) {
			Human human = humans[i];
			if (!human.IsAlive() || human.IsDead) {
				continue;
			}
			if (hasExplicitRules) {
				if (board.IsClaimMember(human)) {
					return true;
				}
			} else if (poly.ContainsPoint(human.Position.x, human.Position.z)) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Resolves the next <see cref="AreaClaimStatus"/> and updated outage grace timer.</summary>
	private static AreaClaimStatus ResolveStatus(
		bool hasLock,
		bool isContested,
		float currentGrace,
		float inactiveSeconds,
		float expiryDays,
		float dt,
		out float nextGrace
	) {
		if (hasLock) {
			nextGrace = AuthorisedPersonnelConfig.ClaimGracePeriodSeconds;
			if (isContested) {
				return AreaClaimStatus.Contested;
			}
			return ClaimExpiryHelper.IsDerelict(inactiveSeconds, expiryDays)
				? AreaClaimStatus.Derelict
				: AreaClaimStatus.Active;
		}
		if (currentGrace > 0f) {
			nextGrace = Math.Max(0f, currentGrace - dt);
			return isContested ? AreaClaimStatus.Contested : AreaClaimStatus.GracePeriod;
		}
		nextGrace = 0f;
		return AreaClaimStatus.Inactive;
	}
}

/// <summary>Join-packet serialisation codec for <see cref="ClaimMotherboard"/>.</summary>
internal static class ClaimMotherboardCodec {
	private const int MaxSyncedSubclaims = 256;

	/// <summary>Writes snapshotted room cell coordinates capped at <see cref="RoomSubclaim.MaxSnapshottedCells"/>.</summary>
	public static void WriteRoomCells(RocketBinaryWriter writer, IReadOnlyList<RoomCell> cells) {
		int count = cells != null ? Math.Min(cells.Count, RoomSubclaim.MaxSnapshottedCells) : 0;
		writer.WriteInt32(count);
		for (int i = 0; i < count; i++) {
			RoomCell c = cells[i];
			writer.WriteInt32(c.X);
			writer.WriteInt32(c.Y);
			writer.WriteInt32(c.Z);
		}
	}

	/// <summary>Reads snapshotted room cell coordinates capped at <see cref="RoomSubclaim.MaxSnapshottedCells"/>.</summary>
	public static List<RoomCell> ReadRoomCells(RocketBinaryReader reader) {
		int count = Math.Max(0, Math.Min(reader.ReadInt32(), RoomSubclaim.MaxSnapshottedCells));
		List<RoomCell> cells = new(count);
		for (int i = 0; i < count; i++) {
			cells.Add(new RoomCell(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
		}
		return cells;
	}

	/// <summary>Writes claim configuration, contest/derelict state, room subclaims, and explicit roster members.</summary>
	public static void WriteJoin(RocketBinaryWriter writer, ClaimMotherboard board, List<RoomSubclaim> subclaims, List<ClaimMember> members) {
		writer.WriteInt32(board.ClaimId);
		writer.WriteString(board.ClaimName ?? string.Empty);
		writer.WriteInt32(board.ContestedWithClaimId);
		writer.WriteInt32(board.PendingContestFromClaimId);
		writer.WriteSingle(board.ContestTimers.PrepRemaining);
		writer.WriteSingle(board.ContestTimers.LockRemaining);
		writer.WriteSingle(board.ContestTimers.CeasefireRemaining);
		writer.WriteSingle(board.GraceRemainingSeconds);
		writer.WriteSingle(board.InactiveSeconds);
		writer.WriteBoolean(board.IsServerClaim);
		writer.WriteBoolean(board.RegistrationOpen);

		int count = Math.Min(subclaims.Count, MaxSyncedSubclaims);
		writer.WriteInt32(count);
		for (int i = 0; i < count; i++) {
			RoomSubclaim s = subclaims[i];
			writer.WriteInt64(s.RoomId);
			writer.WriteInt64(s.GroupId);
			writer.WriteString(s.Label ?? string.Empty);
			writer.WriteString(s.TenantMask ?? string.Empty);
			writer.WriteInt32(s.ExpiryDay);
			writer.WriteBoolean(s.AllowMerge);
			WriteRoomCells(writer, s.Cells);
		}

		int memberCount = Math.Min(members.Count, ClaimRosterRules.MaxMembers);
		writer.WriteInt32(memberCount);
		for (int i = 0; i < memberCount; i++) {
			ClaimMember m = members[i];
			writer.WriteUInt64(m.ClientId);
			writer.WriteString(m.Name ?? string.Empty);
		}
	}

	/// <summary>Reads claim configuration, contest/derelict state, room subclaims, and roster members on multiplayer join.</summary>
	public static void ReadJoin(RocketBinaryReader reader, ClaimMotherboard board) {
		int claimId = reader.ReadInt32();
		string name = reader.ReadString() ?? string.Empty;
		int contested = reader.ReadInt32();
		int pending = reader.ReadInt32();
		ContestTimers contestTimers = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
		float grace = Math.Max(0f, reader.ReadSingle());
		float inactive = Math.Max(0f, reader.ReadSingle());
		bool isServerClaim = reader.ReadBoolean();
		bool registrationOpen = reader.ReadBoolean();
		board.ApplyJoinedState(claimId, name, contested, pending, contestTimers, grace, inactive, isServerClaim, registrationOpen);

		int count = Math.Max(0, Math.Min(reader.ReadInt32(), MaxSyncedSubclaims));
		for (int i = 0; i < count; i++) {
			long roomId = reader.ReadInt64();
			long groupId = reader.ReadInt64();
			string label = reader.ReadString() ?? string.Empty;
			string mask = reader.ReadString() ?? string.Empty;
			int expiry = reader.ReadInt32();
			bool allowMerge = reader.ReadBoolean();
			List<RoomCell> cells = ReadRoomCells(reader);
			board.ApplySubclaim(roomId, label, mask, expiry, allowMerge, cells, forceReplaceCells: true, groupId: groupId);
		}

		int memberCount = Math.Max(0, Math.Min(reader.ReadInt32(), ClaimRosterRules.MaxMembers));
		for (int i = 0; i < memberCount; i++) {
			ulong clientId = reader.ReadUInt64();
			string memberName = reader.ReadString() ?? string.Empty;
			board.ApplyAddMember(clientId, memberName);
		}
		AreaClaimRegistry.MarkFlagsDirty();
	}
}

/// <summary>
/// Adds area-scaled claim power consumption onto any <see cref="Computer"/> hosting a <see cref="ClaimMotherboard"/>.
/// </summary>
[HarmonyPatch]
internal static class ClaimComputerPowerPatch {
	/// <summary>Adds the active claim's area-scaled wattage to the hosting Computer's power draw.</summary>
	[HarmonyPatch(typeof(Device), nameof(Device.GetUsedPower), typeof(CableNetwork))]
	[HarmonyPostfix]
	private static void Device_GetUsedPower_Postfix(Device __instance, ref float __result) {
		if (__instance is Computer computer
			&& computer.OnOff
			&& computer.Powered
			&& computer.CurrentMotherboard is ClaimMotherboard claimBoard
			&& claimBoard.RequiredPowerWatts > 0f) {
			__result += claimBoard.RequiredPowerWatts;
		}
	}
}
