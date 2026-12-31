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

/// <summary>
/// Server-authoritative networking helpers for <see cref="ClaimMotherboard"/> explicit player rosters
/// and Admin registration toggles.
/// </summary>
internal static class ClaimRosterNetwork {
	/// <summary>Registers roster network messages with <see cref="LaunchPadBooster"/>.</summary>
	public static void RegisterMessages(Mod mod) => mod.Networking.RegisterMessage<ClaimRosterMessage>();

	/// <summary>Requests or applies a change to the claim's self-registration open flag.</summary>
	public static void RequestSetRegistrationOpen(
		ClaimMotherboard board,
		bool isOpen,
		Action<ClaimActionOutcome> onOutcome = null
	) {
		if (!board.IsAlive()) {
			return;
		}
		if (NetworkRoles.IsAuthoritative) {
			onOutcome?.Invoke(ExecuteRosterActionLocal(board, Human.LocalHuman, ClaimRosterAction.ToggleRegistration, isOpen, 0UL));
			return;
		}
		if (NetworkRoles.IsRemoteClient) {
			ClaimMutationDispatch.SendToHost(new ClaimMutationRpc {
				BoardId = board.ReferenceId,
				Kind = (byte)ClaimMutationKind.RosterAction,
				SubAction = (byte)ClaimRosterAction.ToggleRegistration,
				Flag = isOpen
			}, onOutcome);
		}
	}

	/// <summary>Requests or applies self-registration of the local player onto <paramref name="board"/>'s roster.</summary>
	public static void RequestRegisterSelf(ClaimMotherboard board, Action<ClaimActionOutcome> onOutcome = null) {
		if (!board.IsAlive()) {
			return;
		}
		if (NetworkRoles.IsAuthoritative) {
			onOutcome?.Invoke(ExecuteRosterActionLocal(board, Human.LocalHuman, ClaimRosterAction.RegisterSelf, false, 0UL));
			return;
		}
		if (NetworkRoles.IsRemoteClient) {
			ClaimMutationDispatch.SendToHost(new ClaimMutationRpc {
				BoardId = board.ReferenceId,
				Kind = (byte)ClaimMutationKind.RosterAction,
				SubAction = (byte)ClaimRosterAction.RegisterSelf
			}, onOutcome);
		}
	}

	/// <summary>Requests or applies removal of <paramref name="targetClientId"/> from <paramref name="board"/>'s roster.</summary>
	public static void RequestRemoveMember(
		ClaimMotherboard board,
		ulong targetClientId,
		Action<ClaimActionOutcome> onOutcome = null
	) {
		if (!board.IsAlive() || targetClientId == 0UL) {
			return;
		}
		if (NetworkRoles.IsAuthoritative) {
			onOutcome?.Invoke(ExecuteRosterActionLocal(board, Human.LocalHuman, ClaimRosterAction.RemoveMember, false, targetClientId));
			return;
		}
		if (NetworkRoles.IsRemoteClient) {
			ClaimMutationDispatch.SendToHost(new ClaimMutationRpc {
				BoardId = board.ReferenceId,
				Kind = (byte)ClaimMutationKind.RosterAction,
				SubAction = (byte)ClaimRosterAction.RemoveMember,
				UlongArg = targetClientId
			}, onOutcome);
		}
	}

	/// <summary>Validates sender reach and executes a remote client's roster action on the host.</summary>
	public static ClaimActionOutcome ExecuteRosterActionServer(
		long senderClientId,
		ClaimMotherboard board,
		ClaimRosterAction action,
		bool registrationOpen,
		ulong targetClientId
	) {
		if (!NetworkRoles.IsAuthoritative
			|| !board.IsAlive()
			|| !HeldItemValidation.TryValidateSenderInRange(senderClientId, board.AccessTarget.Position, SecurityScannerNetwork.MaxConsoleInteractDistanceMeters, out Human sender)
			|| HandcuffManager.IsCuffed(sender)) {
			return ClaimActionOutcome.Fail("OUT OF RANGE");
		}
		return ExecuteRosterActionLocal(board, sender, action, registrationOpen, targetClientId);
	}

	/// <summary>Auto-registers the configuring Admin when saving a claim whose roster is still empty.</summary>
	public static void AutoRegisterFounderIfEmpty(ClaimMotherboard board, Human founder) {
		if (!NetworkRoles.IsAuthoritative || !board.IsAlive() || board.Members.Count > 0 || !founder.IsAlive()) {
			return;
		}
		ulong clientId = ClaimMotherboard.ResolveActorClientId(founder);
		if (clientId == 0UL) {
			return;
		}
		if (board.ApplyAddMember(clientId, ResolveActorDisplayName(founder))) {
			BroadcastRosterSnapshot(board);
		}
	}

	/// <summary>Transfers Admin lock ownership and replaces the roster on a seized claim with only the seizing player.</summary>
	public static void TransferOwnershipToSeizer(ClaimMotherboard board, Human seizer) {
		if (!NetworkRoles.IsAuthoritative || !board.IsAlive()) {
			return;
		}
		List<AccessCode> codes = DeviceLockRegistry.CollectValidCodes(seizer);
		if (codes.Count > 0) {
			AccessMask newAdmin = AccessMask.FromCode(codes[0]);
			AuthorisedPersonnelNetwork.RequestSetDeviceRule(board.AccessTarget, seizer, new DeviceAccessRule(newAdmin, AccessMask.None));
		}

		List<ClaimMember> next = new();
		if (seizer.IsAlive()) {
			ulong clientId = ClaimMotherboard.ResolveActorClientId(seizer);
			if (clientId != 0UL) {
				ClaimRosterRules.UpsertMember(next, clientId, ResolveActorDisplayName(seizer));
			}
		}
		board.ApplyRosterSnapshot(registrationOpen: false, next);
		BroadcastRosterSnapshot(board);
	}

	/// <summary>Broadcasts the canonical registration toggle and member list from server to all clients.</summary>
	public static void BroadcastRosterSnapshot(ClaimMotherboard board) {
		if (!NetworkManager.IsServer || !board.IsAlive()) {
			return;
		}
		List<ClaimMember> copy = new(board.Members.Count);
		for (int i = 0; i < board.Members.Count; i++) {
			ClaimMember m = board.Members[i];
			copy.Add(new ClaimMember { ClientId = m.ClientId, Name = m.Name });
		}
		new ClaimRosterMessage {
			BoardId = board.ReferenceId,
			Action = (byte)ClaimRosterAction.SyncFull,
			RegistrationOpen = board.RegistrationOpen,
			Members = copy
		}.SendToPeers();
	}

	private static string ResolveActorDisplayName(Human actor) {
		if (!actor.IsAlive()) {
			return string.Empty;
		}
		if (!string.IsNullOrWhiteSpace(actor.DisplayName)) {
			return actor.DisplayName;
		}
		return actor.CustomName ?? string.Empty;
	}

	private static ClaimActionOutcome ExecuteRosterActionLocal(
		ClaimMotherboard board,
		Human actor,
		ClaimRosterAction action,
		bool registrationOpen,
		ulong targetClientId
	) {
		if (!actor.IsAlive()) {
			return ClaimActionOutcome.Fail("UNAVAILABLE");
		}
		bool isAdmin = DeviceLockRegistry.CanAdminister(board.AccessTarget, actor);
		bool isUser = DeviceLockRegistry.CanOperate(board.AccessTarget, actor);
		ulong actorClientId = ClaimMotherboard.ResolveActorClientId(actor);

		return action switch {
			ClaimRosterAction.ToggleRegistration => ApplyToggle(board, isAdmin, registrationOpen),
			ClaimRosterAction.RegisterSelf => ApplyRegisterSelf(board, actor, isAdmin, isUser, actorClientId),
			ClaimRosterAction.RemoveMember => ApplyRemoveMember(board, isAdmin, actorClientId, targetClientId),
			_ => ClaimActionOutcome.Fail("INVALID ACTION")
		};
	}

	private static ClaimActionOutcome ApplyToggle(ClaimMotherboard board, bool isAdmin, bool registrationOpen) {
		if (!isAdmin) {
			return ClaimActionOutcome.Fail("ADMIN REQUIRED");
		}
		if (board.RegistrationOpen != registrationOpen) {
			board.ApplyRegistrationOpen(registrationOpen);
			BroadcastRosterSnapshot(board);
		}
		return ClaimActionOutcome.Ok(registrationOpen ? "REGISTRATION OPEN" : "REGISTRATION CLOSED");
	}

	private static ClaimActionOutcome ApplyRegisterSelf(
		ClaimMotherboard board,
		Human actor,
		bool isAdmin,
		bool isUser,
		ulong actorClientId
	) {
		if (actorClientId == 0UL) {
			return ClaimActionOutcome.Fail("UNAVAILABLE");
		}
		if (!isAdmin && !board.RegistrationOpen) {
			return ClaimActionOutcome.Fail("REGISTRATIONS CLOSED");
		}
		if (!ClaimRosterRules.CanRegisterSelf(isAdmin, isUser, board.RegistrationOpen)) {
			return ClaimActionOutcome.Fail("CARD REQUIRED");
		}
		if (!board.ContainsMember(actorClientId) && board.Members.Count >= ClaimRosterRules.MaxMembers) {
			return ClaimActionOutcome.Fail("ROSTER FULL");
		}
		if (board.ApplyAddMember(actorClientId, ResolveActorDisplayName(actor))) {
			BroadcastRosterSnapshot(board);
		}
		return ClaimActionOutcome.Ok("REGISTERED");
	}

	private static ClaimActionOutcome ApplyRemoveMember(
		ClaimMotherboard board,
		bool isAdmin,
		ulong actorClientId,
		ulong targetClientId
	) {
		if (!ClaimRosterRules.CanRemoveMember(isAdmin, actorClientId, targetClientId)) {
			return ClaimActionOutcome.Fail("ADMIN REQUIRED");
		}
		if (board.ApplyRemoveMember(targetClientId)) {
			BroadcastRosterSnapshot(board);
		}
		bool leftSelf = actorClientId == targetClientId;
		return ClaimActionOutcome.Ok(leftSelf ? "LEFT CLAIM" : "REMOVED", isWarning: true);
	}
}
