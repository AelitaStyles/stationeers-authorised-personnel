// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Restraints;
using LaunchPadBooster;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace AuthorisedPersonnel.Claims;

/// <summary>Networking facade for Area Claim flags, configuration, room subclaims, and RPC dispatch.</summary>
internal static class AreaClaimNetwork {
	/// <summary>Registers all Area Claim messages and RPCs with <see cref="LaunchPadBooster"/>.</summary>
	public static void RegisterMessages(Mod mod) {
		mod.Networking.RegisterMessage<ClaimFlagUpdateMessage>();
		mod.Networking.RegisterMessage<ClaimConfigMessage>();
		mod.Networking.RegisterMessage<ClaimSubclaimMessage>();
		mod.Networking.RegisterMessage<ClaimContestMessage>();
		mod.Networking.RegisterRPC<ClaimMutationRpc>();
		ClaimRosterNetwork.RegisterMessages(mod);
	}

	/// <summary>Invalidates any pending claim mutation RPC callbacks on world unload.</summary>
	public static void Reset() => ClaimMutationDispatch.Reset();

	/// <summary>Validates that <paramref name="clientId"/> is alive, in reach of <paramref name="board"/>'s host, and has Admin clearance.</summary>
	public static bool CanSenderAdminBoard(long clientId, ClaimMotherboard board, out Human sender) {
		if (!board.IsAlive()
			|| !HeldItemValidation.TryValidateSenderInRange(clientId, board.AccessTarget.Position, SecurityScannerNetwork.MaxConsoleInteractDistanceMeters, out sender)
			|| HandcuffManager.IsCuffed(sender)) {
			sender = null;
			return false;
		}
		return DeviceLockRegistry.CanAdminister(board.AccessTarget, sender);
	}

	/// <summary>Requests or applies a <see cref="ClaimFlag"/> Claim ID and label update.</summary>
	public static void RequestSetFlag(ClaimFlag flag, int claimId, string flagText) {
		if (!flag.IsAlive()) {
			return;
		}
		int syncedId = claimId;
		string syncedText = flagText ?? string.Empty;
		if (NetworkRoles.IsAuthoritative) {
			if (Human.LocalHuman.IsAlive() && !AreaClaimRegistry.CanModifyClaimFlag(flag, Human.LocalHuman, claimId)) {
				return;
			}
			flag.ApplyClaimData(claimId, flagText);
			syncedId = flag.ClaimId;
			syncedText = flag.FlagText;
		} else if (!NetworkRoles.IsRemoteClient) {
			return;
		}
		new ClaimFlagUpdateMessage {
			FlagId = flag.ReferenceId,
			ClaimId = syncedId,
			FlagText = syncedText
		}.SendToPeers();
	}

	/// <summary>Requests or applies Claim ID and name configuration on <paramref name="board"/>.</summary>
	public static void RequestSetClaimConfig(
		ClaimMotherboard board,
		int claimId,
		string claimName,
		Action<ClaimActionOutcome> onOutcome = null
	) {
		if (!board.IsAlive()) {
			return;
		}
		if (NetworkRoles.IsAuthoritative) {
			onOutcome?.Invoke(ApplySetConfigAuthoritative(board, Human.LocalHuman, claimId, claimName));
			return;
		}
		if (NetworkRoles.IsRemoteClient) {
			ClaimMutationDispatch.SendToHost(new ClaimMutationRpc {
				BoardId = board.ReferenceId,
				Kind = (byte)ClaimMutationKind.SetConfig,
				IntArg = claimId,
				TextA = claimName ?? string.Empty
			}, onOutcome);
		}
	}

	/// <summary>Validates sender admin rights and applies Claim ID/name config on the server.</summary>
	public static ClaimActionOutcome ExecuteSetConfigServer(long clientId, ClaimMotherboard board, int claimId, string claimName) {
		if (!CanSenderAdminBoard(clientId, board, out Human sender)) {
			return ClaimActionOutcome.Fail("ADMIN REQUIRED");
		}
		return ApplySetConfigAuthoritative(board, sender, claimId, claimName);
	}

	/// <summary>Requests or applies a vanilla room subclaim upsert or removal.</summary>
	public static void RequestSetSubclaim(
		ClaimMotherboard board,
		long roomId,
		bool remove,
		string label,
		string tenantMask,
		int expiryDay,
		bool allowMerge = false,
		Action<ClaimActionOutcome> onOutcome = null
	) => AreaClaimSubclaimNetwork.RequestSetSubclaim(board, roomId, remove, label, tenantMask, expiryDay, allowMerge, onOutcome);

	/// <summary>Validates sender admin rights and applies a room subclaim update on the server.</summary>
	public static ClaimActionOutcome ExecuteSetSubclaimServer(
		long clientId,
		ClaimMotherboard board,
		long roomId,
		bool remove,
		string label,
		string tenantMask,
		int expiryDay,
		bool allowMerge
	) => AreaClaimSubclaimNetwork.ExecuteSetSubclaimServer(clientId, board, roomId, remove, label, tenantMask, expiryDay, allowMerge);

	/// <summary>Broadcasts a room subclaim update to multiplayer peers.</summary>
	public static void BroadcastSubclaim(
		ClaimMotherboard board,
		long roomId,
		bool remove,
		string label,
		string tenantMask,
		int expiryDay,
		bool allowMerge,
		long groupId,
		IReadOnlyList<RoomCell> cells
	) => AreaClaimSubclaimNetwork.BroadcastSubclaim(board, roomId, remove, label, tenantMask, expiryDay, allowMerge, groupId, cells);

	/// <summary>Requests or executes a claim contest action.</summary>
	public static void RequestContestAction(
		ClaimMotherboard board,
		ClaimContestAction action,
		int targetClaimId,
		Action<ClaimActionOutcome> onOutcome = null
	) => AreaClaimContestCoordinator.RequestContestAction(board, action, targetClaimId, onOutcome);

	/// <summary>Validates sender admin rights and executes a contest action via RPC on the server.</summary>
	public static ClaimActionOutcome ExecuteContestRpcServer(
		long clientId,
		ClaimMotherboard board,
		ClaimContestAction action,
		int targetClaimId
	) => AreaClaimContestCoordinator.ExecuteContestRpcServer(clientId, board, action, targetClaimId);

	/// <summary>Executes a validated contest action authoritatively on the simulation host.</summary>
	public static ClaimActionOutcome ExecuteContestActionServer(
		ClaimMotherboard board,
		Human actor,
		ClaimContestAction action,
		int targetClaimId
	) => AreaClaimContestCoordinator.ExecuteContestActionServer(board, actor, action, targetClaimId);

	/// <summary>Clears any active or pending contest links referencing a destroyed <paramref name="board"/>.</summary>
	public static void HandleBoardDestroyed(ClaimMotherboard board) =>
		AreaClaimContestCoordinator.HandleBoardDestroyed(board);

	/// <summary>Authoritatively marks or unmarks <paramref name="board"/> as an infinite, uncontestable Server Claim.</summary>
	public static void AdminSetServerClaim(ClaimMotherboard board, bool isServerClaim) =>
		AreaClaimContestCoordinator.AdminSetServerClaim(board, isServerClaim);

	/// <summary>Authoritatively dissolves <paramref name="board"/> (used by salvage/contest dissolve and admin console).</summary>
	public static void AdminDissolveBoard(ClaimMotherboard board) =>
		AreaClaimContestCoordinator.AdminDissolveBoard(board);

	/// <summary>Authoritatively marks <paramref name="board"/> Derelict for salvage (used by admin console).</summary>
	public static void AdminMarkDerelict(ClaimMotherboard board) =>
		AreaClaimContestCoordinator.AdminMarkDerelict(board);

	/// <summary>Broadcasts a board's current inactivity/derelict state from server to clients.</summary>
	public static void BroadcastDerelictState(ClaimMotherboard board) =>
		AreaClaimContestCoordinator.BroadcastDerelictState(board);

	private static ClaimActionOutcome ApplySetConfigAuthoritative(
		ClaimMotherboard board,
		Human actor,
		int claimId,
		string claimName
	) {
		if (actor.IsAlive() && !DeviceLockRegistry.CanAdminister(board.AccessTarget, actor)) {
			return ClaimActionOutcome.Fail("ADMIN REQUIRED");
		}
		if (claimId <= 0 || claimId > 9999) {
			return ClaimActionOutcome.Fail("INVALID CLAIM ID");
		}
		if (claimId != board.ClaimId) {
			if (board.ContestedWithClaimId > 0 || board.PendingContestFromClaimId > 0) {
				return ClaimActionOutcome.Fail("CONTEST ACTIVE");
			}
			if (AreaClaimRegistry.IsClaimIdTakenByOther(claimId, board)) {
				return ClaimActionOutcome.Fail("CLAIM ID IN USE");
			}
		}

		board.ApplyConfig(claimId, claimName);
		ClaimRosterNetwork.AutoRegisterFounderIfEmpty(board, actor);
		if (NetworkManager.IsServer) {
			new ClaimConfigMessage {
				BoardId = board.ReferenceId,
				ClaimId = board.ClaimId,
				ClaimName = board.ClaimName
			}.SendToPeers();
		}
		return ClaimActionOutcome.Ok("SAVED");
	}
}

/// <summary>Room subclaim networking helpers backing <see cref="AreaClaimNetwork"/>.</summary>
internal static class AreaClaimSubclaimNetwork {
	public static void RequestSetSubclaim(
		ClaimMotherboard board,
		long roomId,
		bool remove,
		string label,
		string tenantMask,
		int expiryDay,
		bool allowMerge,
		Action<ClaimActionOutcome> onOutcome
	) {
		if (!board.IsAlive() || roomId == 0L) {
			return;
		}
		if (NetworkRoles.IsAuthoritative) {
			onOutcome?.Invoke(ApplySetSubclaimAuthoritative(board, Human.LocalHuman, roomId, remove, label, tenantMask, expiryDay, allowMerge));
			return;
		}
		if (NetworkRoles.IsRemoteClient) {
			ClaimMutationDispatch.SendToHost(new ClaimMutationRpc {
				BoardId = board.ReferenceId,
				Kind = (byte)ClaimMutationKind.SetSubclaim,
				SubAction = allowMerge ? (byte)1 : (byte)0,
				LongArg = roomId,
				Flag = remove,
				TextA = label ?? string.Empty,
				TextB = tenantMask ?? string.Empty,
				IntArg = expiryDay
			}, onOutcome);
		}
	}

	public static ClaimActionOutcome ExecuteSetSubclaimServer(
		long clientId,
		ClaimMotherboard board,
		long roomId,
		bool remove,
		string label,
		string tenantMask,
		int expiryDay,
		bool allowMerge
	) {
		if (!AreaClaimNetwork.CanSenderAdminBoard(clientId, board, out Human sender)) {
			return ClaimActionOutcome.Fail("ADMIN REQUIRED");
		}
		return ApplySetSubclaimAuthoritative(board, sender, roomId, remove, label, tenantMask, expiryDay, allowMerge);
	}

	public static void BroadcastSubclaim(
		ClaimMotherboard board,
		long roomId,
		bool remove,
		string label,
		string tenantMask,
		int expiryDay,
		bool allowMerge,
		long groupId,
		IReadOnlyList<RoomCell> cells
	) {
		new ClaimSubclaimMessage {
			BoardId = board.ReferenceId,
			RoomId = roomId,
			Remove = remove,
			Label = label ?? string.Empty,
			TenantMask = tenantMask ?? string.Empty,
			ExpiryDay = expiryDay,
			AllowMerge = allowMerge,
			GroupId = groupId,
			Cells = cells != null ? new List<RoomCell>(cells) : new List<RoomCell>()
		}.SendToPeers();
	}

	private static ClaimActionOutcome ApplySetSubclaimAuthoritative(
		ClaimMotherboard board,
		Human actor,
		long roomId,
		bool remove,
		string label,
		string tenantMask,
		int expiryDay,
		bool allowMerge
	) {
		if (actor.IsAlive() && !DeviceLockRegistry.CanAdminister(board.AccessTarget, actor)) {
			return ClaimActionOutcome.Fail("ADMIN REQUIRED");
		}
		if (roomId == 0L) {
			return ClaimActionOutcome.Fail("NO ROOM");
		}
		if (remove) {
			board.RemoveSubclaimAuthoritative(roomId);
			return ClaimActionOutcome.Ok("CLEARED");
		}
		if (!AccessMask.TryParse(tenantMask ?? string.Empty, out AccessMask mask) || !mask.IsSet) {
			return ClaimActionOutcome.Fail("INVALID MASK");
		}
		board.SetSubclaimAuthoritative(roomId, label, mask.Pattern, expiryDay, allowMerge);
		return ClaimActionOutcome.Ok("SAVED");
	}
}

/// <summary>Server-side contest lifecycle, derelict state, and admin takeover coordinator for Area Claims.</summary>
internal static class AreaClaimContestCoordinator {
	public static void RequestContestAction(
		ClaimMotherboard board,
		ClaimContestAction action,
		int targetClaimId,
		Action<ClaimActionOutcome> onOutcome
	) {
		if (!board.IsAlive()) {
			return;
		}
		if (NetworkRoles.IsAuthoritative) {
			onOutcome?.Invoke(ExecuteContestActionServer(board, Human.LocalHuman, action, targetClaimId));
			return;
		}
		if (NetworkRoles.IsRemoteClient) {
			ClaimMutationDispatch.SendToHost(new ClaimMutationRpc {
				BoardId = board.ReferenceId,
				Kind = (byte)ClaimMutationKind.ContestAction,
				SubAction = (byte)action,
				IntArg = targetClaimId
			}, onOutcome);
		}
	}

	public static ClaimActionOutcome ExecuteContestRpcServer(
		long clientId,
		ClaimMotherboard board,
		ClaimContestAction action,
		int targetClaimId
	) {
		if (action is ClaimContestAction.SyncDerelict or ClaimContestAction.SyncServerClaim) {
			return ClaimActionOutcome.Fail("INVALID ACTION");
		}
		if (!AreaClaimNetwork.CanSenderAdminBoard(clientId, board, out Human sender)) {
			return ClaimActionOutcome.Fail("ADMIN REQUIRED");
		}
		return ExecuteContestActionServer(board, sender, action, targetClaimId);
	}

	public static ClaimActionOutcome ExecuteContestActionServer(
		ClaimMotherboard board,
		Human actor,
		ClaimContestAction action,
		int targetClaimId
	) {
		if (!NetworkRoles.IsAuthoritative || !board.IsAlive()) {
			return ClaimActionOutcome.Fail("UNAVAILABLE");
		}
		if (actor.IsAlive() && !DeviceLockRegistry.CanAdminister(board.AccessTarget, actor)) {
			return ClaimActionOutcome.Fail("ADMIN REQUIRED");
		}
		return action switch {
			ClaimContestAction.Challenge => HandleChallenge(board, targetClaimId),
			ClaimContestAction.Accept => HandleAccept(board),
			ClaimContestAction.Ceasefire => HandleCeasefire(board, actor),
			ClaimContestAction.Seize => HandleSeize(board, actor),
			ClaimContestAction.Dissolve => HandleDissolve(board, actor),
			ClaimContestAction.Decline => HandleDecline(board),
			_ => ClaimActionOutcome.Fail("INVALID ACTION")
		};
	}

	public static void HandleBoardDestroyed(ClaimMotherboard board) {
		if (!NetworkRoles.IsAuthoritative || board == null || board.ClaimId <= 0) {
			return;
		}
		int deadId = board.ClaimId;
		List<ClaimMotherboard> active = new();
		AreaClaimRegistry.CollectActiveBoards(active);
		for (int i = 0; i < active.Count; i++) {
			ClaimMotherboard other = active[i];
			if (other == board) {
				continue;
			}
			bool contestedMatch = other.ContestedWithClaimId == deadId;
			bool pendingMatch = other.PendingContestFromClaimId == deadId;
			if (!contestedMatch && !pendingMatch) {
				continue;
			}
			int nextContested = contestedMatch ? 0 : other.ContestedWithClaimId;
			int nextPending = pendingMatch ? 0 : other.PendingContestFromClaimId;
			other.ApplyContestState(nextContested, nextPending);
			BroadcastContestState(other, ClaimContestAction.Ceasefire);
		}
	}

	public static void AdminSetServerClaim(ClaimMotherboard board, bool isServerClaim) {
		if (!NetworkRoles.IsAuthoritative || !board.IsAlive()) {
			return;
		}
		if (isServerClaim && board.ContestedWithClaimId > 0) {
			EndContestPair(board);
		}
		board.ApplyServerClaim(isServerClaim);
		BroadcastContestState(board, ClaimContestAction.SyncServerClaim);
	}

	public static void AdminDissolveBoard(ClaimMotherboard board) {
		if (!NetworkRoles.IsAuthoritative || !board.IsAlive()) {
			return;
		}
		if (board.ContestedWithClaimId > 0) {
			EndContestPair(board);
		}
		board.DissolveLocal();
		AuthorisedPersonnelNetwork.RequestSetDeviceRule(board.AccessTarget, null, DeviceAccessRule.Unlocked);
		BroadcastContestState(board, ClaimContestAction.Dissolve);
	}

	public static void AdminMarkDerelict(ClaimMotherboard board) {
		if (!NetworkRoles.IsAuthoritative || !board.IsAlive()) {
			return;
		}
		ClaimMotherboardEvaluator.ForceMarkDerelict(board);
		BroadcastDerelictState(board);
	}

	public static void BroadcastDerelictState(ClaimMotherboard board) =>
		BroadcastContestState(board, ClaimContestAction.SyncDerelict);

	private static ClaimActionOutcome HandleChallenge(ClaimMotherboard challenger, int targetClaimId) {
		ClaimMotherboard target = AreaClaimRegistry.FindBoardByClaimId(targetClaimId);
		if (target == null || target == challenger || challenger.IsServerClaim || target.IsServerClaim || challenger.ContestedWithClaimId > 0 || target.ContestedWithClaimId > 0) {
			return ClaimActionOutcome.Fail("TARGET UNAVAILABLE");
		}
		if (challenger.PendingContestFromClaimId == target.ClaimId) {
			ActivateMutualContest(challenger, target);
			return ClaimActionOutcome.Ok(FormatContestStartedOutcome(target.ClaimId), isWarning: true);
		}
		target.ApplyContestState(0, challenger.ClaimId);
		BroadcastContestState(target, ClaimContestAction.Challenge);
		return ClaimActionOutcome.Ok($"SENT TO #{targetClaimId}", isWarning: true);
	}

	private static ClaimActionOutcome HandleAccept(ClaimMotherboard defender) {
		if (defender.IsServerClaim) {
			return ClaimActionOutcome.Fail("SERVER CLAIM");
		}
		ClaimMotherboard challenger = AreaClaimRegistry.FindBoardByClaimId(defender.PendingContestFromClaimId);
		if (challenger == null || challenger.IsServerClaim || challenger.ContestedWithClaimId > 0 || defender.ContestedWithClaimId > 0) {
			defender.ApplyContestState(defender.ContestedWithClaimId, 0, defender.ContestTimers);
			BroadcastContestState(defender, ClaimContestAction.Accept);
			return ClaimActionOutcome.Fail("CHALLENGE EXPIRED");
		}
		ActivateMutualContest(challenger, defender);
		return ClaimActionOutcome.Ok(FormatContestStartedOutcome(challenger.ClaimId), isWarning: true);
	}

	private static ClaimActionOutcome HandleDecline(ClaimMotherboard board) {
		if (board.PendingContestFromClaimId <= 0) {
			return ClaimActionOutcome.Fail("NO CHALLENGE");
		}
		board.ApplyContestState(board.ContestedWithClaimId, 0, board.ContestTimers);
		BroadcastContestState(board, ClaimContestAction.Decline);
		return ClaimActionOutcome.Ok("DISMISSED");
	}

	private static void ActivateMutualContest(ClaimMotherboard a, ClaimMotherboard b) {
		ContestTimers timers = ContestTimers.Start(
			AuthorisedPersonnelConfig.ClaimContestPrepSeconds,
			AuthorisedPersonnelConfig.ClaimContestMinDurationSeconds
		);
		a.ApplyContestState(b.ClaimId, 0, timers);
		b.ApplyContestState(a.ClaimId, 0, timers);
		BroadcastContestState(a, ClaimContestAction.Accept);
		BroadcastContestState(b, ClaimContestAction.Accept);
	}

	private static string FormatContestStartedOutcome(int opponentClaimId) =>
		AuthorisedPersonnelConfig.ClaimContestPrepSeconds > 0f
			? $"PREP #{opponentClaimId}"
			: $"CONTEST #{opponentClaimId}";

	private static ClaimActionOutcome HandleCeasefire(ClaimMotherboard board, Human actor) {
		ulong actorId = ClaimMotherboard.ResolveActorClientId(actor);
		bool isMember = actorId != 0UL && board.ContainsMember(actorId);
		if (!ClaimUiFormatting.CanCallCeasefire(board.ContestedWithClaimId, board.Members.Count, isMember)) {
			return ClaimActionOutcome.Fail("MEMBER REQUIRED");
		}
		if (board.ContestTimers.IsCeasefireLocked) {
			return ClaimActionOutcome.Fail("CEASEFIRE LOCKED");
		}
		if (board.ContestTimers.IsCeasefirePending) {
			return ClaimActionOutcome.Ok("CEASEFIRE PENDING", isWarning: true);
		}
		float delay = AuthorisedPersonnelConfig.ClaimContestCeasefireDelaySeconds;
		if (delay <= 0f) {
			return EndContestPair(board);
		}

		ContestTimers next = ContestTimers.BeginCeasefire(delay);
		ClaimMotherboard other = AreaClaimRegistry.FindBoardByClaimId(board.ContestedWithClaimId);
		board.ApplyContestState(board.ContestedWithClaimId, 0, next);
		BroadcastContestState(board, ClaimContestAction.Ceasefire);
		if (other != null && other.ContestedWithClaimId == board.ClaimId) {
			other.ApplyContestState(other.ContestedWithClaimId, 0, next);
			BroadcastContestState(other, ClaimContestAction.Ceasefire);
		}
		return ClaimActionOutcome.Ok($"CEASEFIRE {ClaimUiFormatting.FormatCountdown(delay)}", isWarning: true);
	}

	/// <summary>Completes an elapsed ceasefire countdown on both contested claims.</summary>
	public static void CompleteCeasefirePair(ClaimMotherboard board) {
		if (!NetworkRoles.IsAuthoritative || !board.IsAlive() || board.ContestedWithClaimId <= 0) {
			return;
		}
		EndContestPair(board);
	}

	private static ClaimActionOutcome EndContestPair(ClaimMotherboard board) {
		ClaimMotherboard other = AreaClaimRegistry.FindBoardByClaimId(board.ContestedWithClaimId);
		board.ApplyContestState(0, 0, ContestTimers.None);
		BroadcastContestState(board, ClaimContestAction.Ceasefire);
		if (other != null) {
			other.ApplyContestState(0, 0, ContestTimers.None);
			BroadcastContestState(other, ClaimContestAction.Ceasefire);
		}
		return ClaimActionOutcome.Ok("CEASEFIRE");
	}

	private static ClaimActionOutcome HandleSeize(ClaimMotherboard board, Human actor) {
		ulong actorId = ClaimMotherboard.ResolveActorClientId(actor);
		bool isMember = actorId != 0UL && board.ContainsMember(actorId);
		if (isMember) {
			return ClaimActionOutcome.Fail("ALREADY OWNED");
		}
		if (!ClaimUiFormatting.CanSeizeClaim(board.Status, board.IsServerClaim, board.IsContestLive, isMember)) {
			return ClaimActionOutcome.Fail("CANNOT SEIZE");
		}
		if (board.ContestedWithClaimId > 0) {
			EndContestPair(board);
		}
		board.ResetInactivity();
		ClaimRosterNetwork.TransferOwnershipToSeizer(board, actor);
		BroadcastContestState(board, ClaimContestAction.Seize);
		return ClaimActionOutcome.Ok("SEIZED");
	}

	private static ClaimActionOutcome HandleDissolve(ClaimMotherboard board, Human actor) {
		ulong actorId = ClaimMotherboard.ResolveActorClientId(actor);
		bool isMember = actorId != 0UL && board.ContainsMember(actorId);
		if (!ClaimUiFormatting.CanDissolveClaim(board.Status, board.IsServerClaim, board.IsContestLive, board.Members.Count, isMember)) {
			return ClaimActionOutcome.Fail("CANNOT DISSOLVE");
		}
		AdminDissolveBoard(board);
		return ClaimActionOutcome.Ok("DISSOLVED");
	}

	private static void BroadcastContestState(ClaimMotherboard board, ClaimContestAction action) {
		if (!NetworkManager.IsServer || !board.IsAlive()) {
			return;
		}
		new ClaimContestMessage {
			BoardId = board.ReferenceId,
			Action = (byte)action,
			ContestedWithClaimId = board.ContestedWithClaimId,
			PendingFromClaimId = board.PendingContestFromClaimId,
			ContestPrepRemainingSeconds = board.ContestTimers.PrepRemaining,
			ContestLockRemainingSeconds = board.ContestTimers.LockRemaining,
			CeasefireRemainingSeconds = board.ContestTimers.CeasefireRemaining,
			InactiveSeconds = board.InactiveSeconds,
			IsServerClaim = board.IsServerClaim
		}.SendToPeers();
	}
}
