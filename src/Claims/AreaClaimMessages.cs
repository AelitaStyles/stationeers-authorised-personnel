// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Restraints;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace AuthorisedPersonnel.Claims;

/// <summary>Contest lifecycle actions sent via <see cref="ClaimContestMessage"/>.</summary>
public enum ClaimContestAction : byte {
	/// <summary>Send a mutual contest challenge to <c>TargetClaimId</c>.</summary>
	Challenge = 0,

	/// <summary>Accept an incoming contest challenge, putting both claims into Contested state.</summary>
	Accept = 1,

	/// <summary>End an active contest peacefully.</summary>
	Ceasefire = 2,

	/// <summary>Seize a contested or derelict claim after obtaining Admin clearance (e.g. via ID Cracker).</summary>
	Seize = 3,

	/// <summary>Dissolve a contested or derelict claim after obtaining Admin clearance.</summary>
	Dissolve = 4,

	/// <summary>Server-to-client sync of accumulated inactivity and derelict status.</summary>
	SyncDerelict = 5,

	/// <summary>Server-to-client sync of the infinite, uncontestable Server Claim flag.</summary>
	SyncServerClaim = 6,

	/// <summary>Dismiss a pending incoming contest challenge without starting a contest.</summary>
	Decline = 7
}

/// <summary>Network sync for <see cref="ClaimFlag"/> Claim ID and custom text.</summary>
public sealed class ClaimFlagUpdateMessage : INetworkMessage {
	/// <summary>Reference ID of the target <see cref="ClaimFlag"/>.</summary>
	public long FlagId { get; set; }

	/// <summary>Assigned Claim ID (<c>0..9999</c>).</summary>
	public int ClaimId { get; set; }

	/// <summary>Optional short label text shown on the flag.</summary>
	public string FlagText { get; set; } = string.Empty;

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(FlagId);
		writer.WriteInt32(ClaimId);
		writer.WriteString(FlagText ?? string.Empty);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		FlagId = reader.ReadInt64();
		ClaimId = reader.ReadInt32();
		FlagText = reader.ReadString() ?? string.Empty;
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!ThingLifetime.TryFindAlive(FlagId, out ClaimFlag flag)) {
			return;
		}
		if (NetworkRoles.IsAuthoritative) {
			if (!HeldItemValidation.TryValidateSenderInRange(clientId, flag.Position, SecurityScannerNetwork.MaxConsoleInteractDistanceMeters, out Human sender)
				|| HandcuffManager.IsCuffed(sender)
				|| !AreaClaimRegistry.CanModifyClaimFlag(flag, sender, ClaimId)) {
				return;
			}
			flag.ApplyClaimData(ClaimId, FlagText);
			ClaimId = flag.ClaimId;
			FlagText = flag.FlagText;
			this.SendToPeers();
			return;
		}
		flag.ApplyClaimData(ClaimId, FlagText);
	}
}

/// <summary>Network sync for <see cref="ClaimMotherboard"/> Claim ID and name.</summary>
public sealed class ClaimConfigMessage : INetworkMessage {
	/// <summary>Reference ID of the target <see cref="ClaimMotherboard"/>.</summary>
	public long BoardId { get; set; }

	/// <summary>Assigned Claim ID (<c>1..9999</c>).</summary>
	public int ClaimId { get; set; }

	/// <summary>Faction or base claim display name.</summary>
	public string ClaimName { get; set; } = string.Empty;

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(BoardId);
		writer.WriteInt32(ClaimId);
		writer.WriteString(ClaimName ?? string.Empty);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		BoardId = reader.ReadInt64();
		ClaimId = reader.ReadInt32();
		ClaimName = reader.ReadString() ?? string.Empty;
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!ThingLifetime.TryFindAlive(BoardId, out ClaimMotherboard board)) {
			return;
		}
		if (NetworkRoles.IsAuthoritative) {
			if (!AreaClaimNetwork.CanSenderAdminBoard(clientId, board, out Human sender)) {
				return;
			}
			board.ApplyConfig(ClaimId, ClaimName);
			ClaimId = board.ClaimId;
			ClaimName = board.ClaimName;
			this.SendToPeers();
			ClaimRosterNetwork.AutoRegisterFounderIfEmpty(board, sender);
			return;
		}
		board.ApplyConfig(ClaimId, ClaimName);
	}
}

/// <summary>Network sync for vanilla <c>Room</c> subclaim upserts and removals.</summary>
public sealed class ClaimSubclaimMessage : INetworkMessage {
	/// <summary>Reference ID of the owning <see cref="ClaimMotherboard"/>.</summary>
	public long BoardId { get; set; }

	/// <summary>Vanilla <c>Room.RoomId</c> being updated or removed.</summary>
	public long RoomId { get; set; }

	/// <summary>When <c>true</c>, removes the subclaim for <see cref="RoomId"/>.</summary>
	public bool Remove { get; set; }

	/// <summary>Human-readable label for the subclaimed room.</summary>
	public string Label { get; set; } = string.Empty;

	/// <summary>MkII wildcard mask granted build/mine access in the room.</summary>
	public string TenantMask { get; set; } = string.Empty;

	/// <summary>Optional in-game expiry day (<c>0</c> = permanent).</summary>
	public int ExpiryDay { get; set; }

	/// <summary>Whether the same tenant leasing a neighbouring mergeable room may remove the dividing wall.</summary>
	public bool AllowMerge { get; set; }

	/// <summary>Original lease group ID shared by auto-split room halves.</summary>
	public long GroupId { get; set; }

	/// <summary>Snapshotted grid cells locked to this room lease.</summary>
	public List<RoomCell> Cells { get; set; } = new();

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(BoardId);
		writer.WriteInt64(RoomId);
		writer.WriteBoolean(Remove);
		writer.WriteString(Label ?? string.Empty);
		writer.WriteString(TenantMask ?? string.Empty);
		writer.WriteInt32(ExpiryDay);
		writer.WriteBoolean(AllowMerge);
		writer.WriteInt64(GroupId);
		ClaimMotherboardCodec.WriteRoomCells(writer, Cells);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		BoardId = reader.ReadInt64();
		RoomId = reader.ReadInt64();
		Remove = reader.ReadBoolean();
		Label = reader.ReadString() ?? string.Empty;
		TenantMask = reader.ReadString() ?? string.Empty;
		ExpiryDay = reader.ReadInt32();
		AllowMerge = reader.ReadBoolean();
		GroupId = reader.ReadInt64();
		Cells = ClaimMotherboardCodec.ReadRoomCells(reader);
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!ThingLifetime.TryFindAlive(BoardId, out ClaimMotherboard board)) {
			return;
		}
		if (NetworkRoles.IsAuthoritative) {
			if (!AreaClaimNetwork.CanSenderAdminBoard(clientId, board, out _)) {
				return;
			}
			ApplyAndBroadcast(board);
			return;
		}
		if (Remove) {
			board.RemoveSubclaimLocal(RoomId);
		} else {
			board.ApplySubclaim(RoomId, Label, TenantMask, ExpiryDay, AllowMerge, Cells, forceReplaceCells: true, groupId: GroupId);
		}
	}

	/// <summary>Applies the validated subclaim mutation on the host and broadcasts canonical values to peers.</summary>
	private void ApplyAndBroadcast(ClaimMotherboard board) {
		if (Remove) {
			board.RemoveSubclaimLocal(RoomId);
		} else {
			List<RoomCell> snapshot = board.TryGetSubclaim(RoomId, out RoomSubclaim existing) && existing.HasSnapshottedCells
				? null
				: AreaClaimRegistry.SnapshotRoomCells(RoomId);
			RoomSubclaim saved = board.ApplySubclaim(RoomId, Label, TenantMask, ExpiryDay, AllowMerge, snapshot);
			if (saved == null) {
				return;
			}
			Label = saved.Label;
			TenantMask = saved.TenantMask;
			ExpiryDay = saved.ExpiryDay;
			AllowMerge = saved.AllowMerge;
			GroupId = saved.GroupId;
			Cells = saved.Cells != null ? new List<RoomCell>(saved.Cells) : new List<RoomCell>();
		}
		this.SendToPeers();
	}
}

/// <summary>Network sync for claim contest challenges, mutual acceptance, ceasefire, and takeover.</summary>
public sealed class ClaimContestMessage : INetworkMessage {
	/// <summary>Reference ID of the target <see cref="ClaimMotherboard"/>.</summary>
	public long BoardId { get; set; }

	/// <summary>Encoded <see cref="ClaimContestAction"/> byte.</summary>
	public byte Action { get; set; }

	/// <summary>Opposing Claim ID when issuing a challenge.</summary>
	public int TargetClaimId { get; set; }

	/// <summary>Synced opposing Claim ID for an active mutual contest.</summary>
	public int ContestedWithClaimId { get; set; }

	/// <summary>Synced incoming challenger Claim ID awaiting acceptance.</summary>
	public int PendingFromClaimId { get; set; }

	/// <summary>Synced contest preparation countdown remaining in seconds.</summary>
	public float ContestPrepRemainingSeconds { get; set; }

	/// <summary>Synced minimum contest ceasefire-lock remaining in seconds.</summary>
	public float ContestLockRemainingSeconds { get; set; }

	/// <summary>Synced ceasefire wind-down countdown remaining in seconds.</summary>
	public float CeasefireRemainingSeconds { get; set; }

	/// <summary>Synced accumulated server-uptime inactivity in seconds.</summary>
	public float InactiveSeconds { get; set; }

	/// <summary>Synced infinite, uncontestable Server Claim flag.</summary>
	public bool IsServerClaim { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(BoardId);
		writer.WriteByte(Action);
		writer.WriteInt32(TargetClaimId);
		writer.WriteInt32(ContestedWithClaimId);
		writer.WriteInt32(PendingFromClaimId);
		writer.WriteSingle(ContestPrepRemainingSeconds);
		writer.WriteSingle(ContestLockRemainingSeconds);
		writer.WriteSingle(CeasefireRemainingSeconds);
		writer.WriteSingle(InactiveSeconds);
		writer.WriteBoolean(IsServerClaim);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		BoardId = reader.ReadInt64();
		Action = reader.ReadByte();
		TargetClaimId = reader.ReadInt32();
		ContestedWithClaimId = reader.ReadInt32();
		PendingFromClaimId = reader.ReadInt32();
		ContestPrepRemainingSeconds = Math.Max(0f, reader.ReadSingle());
		ContestLockRemainingSeconds = Math.Max(0f, reader.ReadSingle());
		CeasefireRemainingSeconds = Math.Max(0f, reader.ReadSingle());
		InactiveSeconds = reader.ReadSingle();
		IsServerClaim = reader.ReadBoolean();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!ThingLifetime.TryFindAlive(BoardId, out ClaimMotherboard board)) {
			return;
		}
		ClaimContestAction action = (ClaimContestAction)Action;
		if (NetworkRoles.IsAuthoritative) {
			if (action is ClaimContestAction.SyncDerelict or ClaimContestAction.SyncServerClaim
				|| !AreaClaimNetwork.CanSenderAdminBoard(clientId, board, out Human sender)) {
				return;
			}
			AreaClaimNetwork.ExecuteContestActionServer(board, sender, action, TargetClaimId);
			return;
		}
		ApplyClientAction(board, action);
	}

	/// <summary>Applies a server-broadcast contest, derelict, or server-claim state update on a client.</summary>
	private void ApplyClientAction(ClaimMotherboard board, ClaimContestAction action) {
		if (action == ClaimContestAction.Dissolve) {
			board.DissolveLocal();
		} else if (action == ClaimContestAction.SyncDerelict) {
			ClaimMotherboardEvaluator.ApplySyncedInactivity(board, InactiveSeconds);
		} else if (action == ClaimContestAction.SyncServerClaim) {
			board.ApplyServerClaim(IsServerClaim);
		} else {
			ContestTimers timers = new(ContestPrepRemainingSeconds, ContestLockRemainingSeconds, CeasefireRemainingSeconds);
			board.ApplyContestState(ContestedWithClaimId, PendingFromClaimId, timers);
			if (action == ClaimContestAction.Seize) {
				board.ResetInactivity();
			}
		}
	}
}

/// <summary>Roster management actions sent via <see cref="ClaimRosterMessage"/>.</summary>
public enum ClaimRosterAction : byte {
	/// <summary>Admin toggles whether self-registration at the Claim Computer is open.</summary>
	ToggleRegistration = 0,

	/// <summary>Player registers themselves onto the claim's explicit roster.</summary>
	RegisterSelf = 1,

	/// <summary>Admin removes a member, or a member removes themselves from the roster.</summary>
	RemoveMember = 2,

	/// <summary>Server-to-client authoritative sync of registration status and full member roster.</summary>
	SyncFull = 3
}

/// <summary>Network sync for explicit claim roster mutations and registration toggle state.</summary>
public sealed class ClaimRosterMessage : INetworkMessage {
	/// <summary>Reference ID of the target <see cref="ClaimMotherboard"/>.</summary>
	public long BoardId { get; set; }

	/// <summary>Encoded <see cref="ClaimRosterAction"/> byte.</summary>
	public byte Action { get; set; }

	/// <summary>Requested or synced self-registration open flag.</summary>
	public bool RegistrationOpen { get; set; }

	/// <summary>Target player SteamID when removing a member.</summary>
	public ulong TargetClientId { get; set; }

	/// <summary>Full roster snapshot sent on <see cref="ClaimRosterAction.SyncFull"/>.</summary>
	public List<ClaimMember> Members { get; set; } = new();

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(BoardId);
		writer.WriteByte(Action);
		writer.WriteBoolean(RegistrationOpen);
		writer.WriteUInt64(TargetClientId);

		int count = Members != null ? Math.Min(Members.Count, ClaimRosterRules.MaxMembers) : 0;
		writer.WriteInt32(count);
		for (int i = 0; i < count; i++) {
			ClaimMember m = Members[i];
			writer.WriteUInt64(m != null ? m.ClientId : 0UL);
			writer.WriteString(m?.Name ?? string.Empty);
		}
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		BoardId = reader.ReadInt64();
		Action = reader.ReadByte();
		RegistrationOpen = reader.ReadBoolean();
		TargetClientId = reader.ReadUInt64();

		int count = Math.Max(0, Math.Min(reader.ReadInt32(), ClaimRosterRules.MaxMembers));
		Members = new List<ClaimMember>(count);
		for (int i = 0; i < count; i++) {
			ulong clientId = reader.ReadUInt64();
			string name = reader.ReadString() ?? string.Empty;
			if (clientId != 0UL) {
				Members.Add(new ClaimMember { ClientId = clientId, Name = name });
			}
		}
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!ThingLifetime.TryFindAlive(BoardId, out ClaimMotherboard board)) {
			return;
		}
		ClaimRosterAction action = (ClaimRosterAction)Action;
		if (NetworkRoles.IsAuthoritative) {
			if (action == ClaimRosterAction.SyncFull) {
				return;
			}
			ClaimRosterNetwork.ExecuteRosterActionServer(clientId, board, action, RegistrationOpen, TargetClientId);
			return;
		}
		if (action == ClaimRosterAction.SyncFull) {
			board.ApplyRosterSnapshot(RegistrationOpen, Members);
		}
	}
}
