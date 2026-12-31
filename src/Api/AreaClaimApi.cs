// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Claims;
using UnityEngine;

namespace AuthorisedPersonnel.Api;

/// <summary>
/// Public cross-mod API for querying area claims and managing vanilla <c>Room</c>-based subclaims
/// (e.g. for <c>ColonyCredit</c> automated plot/room rentals). Uses BCL/Unity/Stationeers types
/// for reflection-friendly soft compatibility.
/// </summary>
public static class AreaClaimApi {
	/// <summary>Returns <c>true</c> if an active or contested area claim covers <paramref name="worldPos"/>.</summary>
	public static bool TryGetClaimAt(
		Vector3 worldPos,
		out int claimId,
		out string claimName,
		out bool isContested
	) {
		if (AreaClaimRegistry.TryFindProtectingClaimAt(worldPos, out ClaimMotherboard board)) {
			claimId = board.ClaimId;
			claimName = board.ClaimName;
			isContested = board.Status == AreaClaimStatus.Contested;
			return true;
		}
		claimId = 0;
		claimName = string.Empty;
		isContested = false;
		return false;
	}

	/// <summary>Returns <c>true</c> if <paramref name="actor"/> may build, deconstruct, or mine at <paramref name="worldPos"/>.</summary>
	public static bool CanBuildAt(Vector3 worldPos, Human actor) =>
		AreaClaimRegistry.CanBuildOrMineAt(worldPos, actor);

	/// <summary>Reads a room subclaim on <paramref name="claimId"/> for <paramref name="roomId"/>.</summary>
	public static bool TryGetRoomSubclaim(
		int claimId,
		long roomId,
		out string label,
		out string tenantMask,
		out int expiryDay
	) {
		ClaimMotherboard board = AreaClaimRegistry.FindBoardByClaimId(claimId);
		if (board != null && board.TryGetSubclaim(roomId, out RoomSubclaim sub)) {
			label = sub.Label;
			tenantMask = sub.TenantMask;
			expiryDay = sub.ExpiryDay;
			return true;
		}
		label = string.Empty;
		tenantMask = string.Empty;
		expiryDay = 0;
		return false;
	}

	/// <summary>Creates or updates a room subclaim on <paramref name="claimId"/> and syncs to clients.</summary>
	public static bool SetRoomSubclaim(int claimId, long roomId, string label, string tenantMask, int expiryDay) {
		ClaimMotherboard board = AreaClaimRegistry.FindBoardByClaimId(claimId);
		return board != null && board.SetSubclaimAuthoritative(roomId, label, tenantMask, expiryDay);
	}

	/// <summary>Removes a room subclaim from <paramref name="claimId"/> and syncs to clients.</summary>
	public static bool ClearRoomSubclaim(int claimId, long roomId) {
		ClaimMotherboard board = AreaClaimRegistry.FindBoardByClaimId(claimId);
		return board != null && board.RemoveSubclaimAuthoritative(roomId);
	}

	/// <summary>Returns all subclaimed vanilla <c>Room.RoomId</c> values registered on <paramref name="claimId"/>.</summary>
	public static long[] GetSubclaimRoomIds(int claimId) {
		ClaimMotherboard board = AreaClaimRegistry.FindBoardByClaimId(claimId);
		return board != null ? board.GetSubclaimRoomIds() : Array.Empty<long>();
	}
}
