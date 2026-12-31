// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Access;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Save data for <see cref="ClaimMotherboard"/> persisting Claim ID, name, room subclaims,
/// contest state, and remaining grace period.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;ClaimMotherboardSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(ClaimMotherboardSaveData))]
public class ClaimMotherboardSaveData : MotherboardSaveData {
	/// <summary>Claim ID (<c>1..9999</c>).</summary>
	[XmlElement]
	public int ClaimId { get; set; }

	/// <summary>Faction or base claim name.</summary>
	[XmlElement]
	public string ClaimName { get; set; } = string.Empty;

	/// <summary>Mutually contested opposing Claim ID, or <c>0</c>.</summary>
	[XmlElement]
	public int ContestedWithClaimId { get; set; }

	/// <summary>Incoming contest challenge Claim ID, or <c>0</c>.</summary>
	[XmlElement]
	public int PendingContestFromClaimId { get; set; }

	/// <summary>Remaining preparation seconds before a mutually accepted contest goes live.</summary>
	[XmlElement]
	public float ContestPrepRemainingSeconds { get; set; }

	/// <summary>Remaining minimum contest lock seconds before ceasefire may be requested.</summary>
	[XmlElement]
	public float ContestLockRemainingSeconds { get; set; }

	/// <summary>Remaining ceasefire wind-down seconds before contest ends.</summary>
	[XmlElement]
	public float CeasefireRemainingSeconds { get; set; }

	/// <summary>Remaining grace period in seconds across save/load.</summary>
	[XmlElement]
	public float GraceRemainingSeconds { get; set; }

	/// <summary>Accumulated server-uptime seconds without an active claim member.</summary>
	[XmlElement]
	public float InactiveSeconds { get; set; }

	/// <summary>When <c>true</c>, this claim is an infinite, uncontestable server claim (spawn/hub).</summary>
	[XmlElement]
	public bool IsServerClaim { get; set; }

	/// <summary>When <c>true</c>, players carrying a matching MkII card may register themselves at the Claim Computer.</summary>
	[XmlElement]
	public bool RegistrationOpen { get; set; }

	/// <summary>Explicit roster of registered player SteamIDs authorised to build, mine, and operate inside this claim.</summary>
	[XmlArray]
	public List<ClaimMember> Members { get; set; } = new();

	/// <summary>Persisted vanilla room subclaims inside this claim.</summary>
	[XmlArray]
	public List<RoomSubclaim> Subclaims { get; set; } = new();
}

/// <summary>
/// Computer motherboard managing an area claim defined by 3+ <see cref="ClaimFlag"/> markers,
/// scaling host <see cref="Computer"/> power draw by polygon area, verifying <c>ODA Relay</c>
/// satellite lock, managing room-based subclaims, and handling mutual claim contests.
/// </summary>
public sealed class ClaimMotherboard : Motherboard {
	private const float PollIntervalSeconds = 0.25f;

	private readonly List<RoomSubclaim> _subclaims = new();
	private readonly List<ClaimMember> _members = new();

	private ClaimMotherboardScreenHost _screenHost;
	private float _nextPollAt;
	private float _lastPollTime;
	private float _nextRoomReconcileAt;
	private volatile float _requiredPowerWatts;

	/// <summary>Claim ID (<c>1..9999</c>).</summary>
	public int ClaimId { get; private set; }

	/// <summary>Faction or base display name.</summary>
	public string ClaimName { get; private set; } = string.Empty;

	/// <summary>Opposing Claim ID when mutually contested, or <c>0</c>.</summary>
	public int ContestedWithClaimId { get; private set; }

	/// <summary>Incoming contest challenge Claim ID awaiting acceptance, or <c>0</c>.</summary>
	public int PendingContestFromClaimId { get; private set; }

	/// <summary>Active contest preparation, minimum lock, and ceasefire countdown timers.</summary>
	public ContestTimers ContestTimers { get; private set; }

	/// <summary><c>true</c> while a mutually accepted contest is in its pre-combat preparation window.</summary>
	public bool IsContestPreparing => ContestedWithClaimId > 0 && ContestTimers.IsPrepActive;

	/// <summary><c>true</c> while a contest is live (protections disabled).</summary>
	public bool IsContestLive => ContestedWithClaimId > 0 && !ContestTimers.IsPrepActive;

	/// <summary>Current live protection status.</summary>
	public AreaClaimStatus Status { get; private set; }

	/// <summary>Number of live <see cref="ClaimFlag"/> markers bound to this claim.</summary>
	public int FlagCount { get; private set; }

	/// <summary><c>true</c> when two consecutive perimeter flags exceed the maximum allowed spacing.</summary>
	public bool HasOversizedEdge { get; private set; }

	/// <summary><c>true</c> when this claim's polygon overlaps another active claim.</summary>
	public bool HasOverlapConflict { get; private set; }

	/// <summary><c>true</c> when the hosting Computer is powered and locked onto the ODA Relay.</summary>
	public bool HasLiveLock { get; private set; }

	/// <summary>Longest edge (metres) between consecutive perimeter flags.</summary>
	public float MaxEdgeLengthMeters { get; private set; }

	/// <summary>Enclosed horizontal claim area in square metres.</summary>
	public float AreaSquareMeters { get; private set; }

	/// <summary>Additional power draw (watts) billed to the hosting <see cref="Computer"/> (thread-safe for background power ticks).</summary>
	public float RequiredPowerWatts => _requiredPowerWatts;

	/// <summary>Latest <c>ODA Relay</c> dish signal strength (<c>0..1</c>).</summary>
	public float SatelliteSignal { get; private set; }

	/// <summary>Remaining outage grace period in seconds.</summary>
	public float GraceRemainingSeconds { get; private set; }

	/// <summary>Accumulated server-uptime seconds without an active claim member.</summary>
	public float InactiveSeconds { get; private set; }

	/// <summary>When <c>true</c>, this claim is an infinite, uncontestable server claim requiring no power or satellite lock.</summary>
	public bool IsServerClaim { get; private set; }

	/// <summary>When <c>true</c>, players carrying a valid MkII card may register themselves at the Claim Computer.</summary>
	public bool RegistrationOpen { get; private set; }

	/// <summary>Read-only view of registered claim roster members.</summary>
	public IReadOnlyList<ClaimMember> Members => _members;

	/// <summary>Read-only view of configured vanilla room subclaims.</summary>
	public IReadOnlyList<RoomSubclaim> Subclaims => _subclaims;

	/// <summary><c>true</c> when this claim actively protects its polygon (Active, GracePeriod, Contested, or Derelict).</summary>
	public bool IsProtecting => Status is AreaClaimStatus.Active or AreaClaimStatus.GracePeriod or AreaClaimStatus.Contested or AreaClaimStatus.Derelict;

	/// <summary>Underlying access-controlled <see cref="Thing"/> (hosting Computer when installed, else this board).</summary>
	public Thing AccessTarget => ParentComputer?.AsThing() ?? this;

	/// <inheritdoc />
	public override bool IsOperable => true;

	/// <inheritdoc />
	public override bool IsError => false;

	/// <inheritdoc />
	public override void Awake() {
		base.Awake();
		if (GameManager.GameState == GameState.None) {
			return;
		}
		if (ClaimId <= 0) {
			ClaimId = AreaClaimRegistry.AllocateClaimId();
		}
		AreaClaimRegistry.RegisterBoard(this);
		OdaRelaySatellite.EnsureInitializedForWorld();
		EnsureScreenMounted();
	}

	/// <inheritdoc />
	public override void OnInsertedToComputer(IComputer computer) {
		base.OnInsertedToComputer(computer);
		ClaimMotherboardEvaluator.ClearHostErrorIfNeeded(ParentComputer);
		EnsureScreenMounted();
	}

	/// <inheritdoc />
	public override void OnDestroy() {
		_screenHost?.Dispose();
		_screenHost = null;
		if (GameManager.RunSimulation
			&& GameManager.GameState == GameState.Running
			&& AreaClaimRegistry.ContainsBoard(this)) {
			AreaClaimNetwork.HandleBoardDestroyed(this);
		}
		AreaClaimRegistry.UnregisterBoard(this);
		base.OnDestroy();
	}

	/// <summary>Resolves the stable player client ID (SteamID) for <paramref name="actor"/>, falling back cleanly in offline singleplayer.</summary>
	public static ulong ResolveActorClientId(Human actor) =>
		ClaimMotherboardEvaluator.ResolveActorClientId(actor);

	/// <summary>Returns <c>true</c> if <paramref name="actor"/> is on this claim's explicit player roster (or Admin/unlocked while roster is empty).</summary>
	public bool IsClaimMember(Human actor) =>
		ClaimMotherboardEvaluator.IsClaimMember(this, actor, _members);

	/// <summary>Returns <c>true</c> if <paramref name="clientId"/> is explicitly registered on this claim's roster.</summary>
	public bool ContainsMember(ulong clientId) {
		if (clientId == 0UL) {
			return false;
		}
		for (int i = 0; i < _members.Count; i++) {
			if (_members[i].ClientId == clientId) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Sets whether self-registration at the Claim Computer is open.</summary>
	public void ApplyRegistrationOpen(bool isOpen) => RegistrationOpen = isOpen;

	/// <summary>Adds or updates a player entry on the explicit claim roster locally.</summary>
	public bool ApplyAddMember(ulong clientId, string name) => ClaimRosterRules.UpsertMember(_members, clientId, name);

	/// <summary>Removes a player entry from the explicit claim roster locally.</summary>
	public bool ApplyRemoveMember(ulong clientId) => ClaimRosterRules.RemoveMember(_members, clientId);

	/// <summary>Replaces the entire roster and registration toggle from a server sync snapshot.</summary>
	public void ApplyRosterSnapshot(bool registrationOpen, IReadOnlyList<ClaimMember> members) {
		RegistrationOpen = registrationOpen;
		_members.Clear();
		if (members == null) {
			return;
		}
		for (int i = 0; i < members.Count; i++) {
			if (members[i] != null) {
				ClaimRosterRules.UpsertMember(_members, members[i].ClientId, members[i].Name);
			}
		}
	}

	/// <summary>Returns <c>true</c> if <paramref name="actor"/> has active room-subclaim access at <paramref name="cell"/>.</summary>
	public bool HasCellSubclaimAccess(RoomCell cell, long liveRoomId, Human actor) =>
		AreaClaimRoomGuard.HasCellSubclaimAccess(_subclaims, cell, liveRoomId, actor);

	/// <summary>
	/// Returns <c>true</c> if <paramref name="actor"/> may build or dismantle a face-sealing structure
	/// separating <paramref name="sideA"/> and <paramref name="sideB"/>.
	/// </summary>
	public bool CanModifySubclaimFace(
		RoomCell sideA,
		long liveRoomIdA,
		RoomCell sideB,
		long liveRoomIdB,
		Human actor
	) => AreaClaimRoomGuard.CanModifySubclaimFace(_subclaims, sideA, liveRoomIdA, sideB, liveRoomIdB, actor);

	/// <summary>Looks up a configured room subclaim by vanilla <paramref name="roomId"/>.</summary>
	public bool TryGetSubclaim(long roomId, out RoomSubclaim subclaim) {
		for (int i = 0; i < _subclaims.Count; i++) {
			if (_subclaims[i].RoomId == roomId) {
				subclaim = _subclaims[i];
				return true;
			}
		}
		subclaim = null;
		return false;
	}

	/// <summary>Returns all subclaimed vanilla room IDs on this claim.</summary>
	public long[] GetSubclaimRoomIds() {
		long[] ids = new long[_subclaims.Count];
		for (int i = 0; i < _subclaims.Count; i++) {
			ids[i] = _subclaims[i].RoomId;
		}
		return ids;
	}

	/// <summary>Applies Claim ID and display name locally (called by server or sync messages).</summary>
	public void ApplyConfig(int claimId, string claimName) {
		bool inContest = ContestedWithClaimId > 0 || PendingContestFromClaimId > 0;
		bool canChangeId = !inContest
			&& claimId > 0
			&& claimId <= 9999
			&& !AreaClaimRegistry.IsClaimIdTakenByOther(claimId, this);
		int sanitised = canChangeId ? claimId : ClaimId;
		if (sanitised <= 0) {
			sanitised = AreaClaimRegistry.AllocateClaimId();
		}
		ClaimId = sanitised;
		ClaimName = XmlSanitiser.SanitiseLabel(claimName, 32);
		AreaClaimRegistry.MarkFlagsDirty();
	}

	/// <summary>Applies a room subclaim upsert locally and returns the sanitised record, or <c>null</c> for invalid room IDs.</summary>
	public RoomSubclaim ApplySubclaim(
		long roomId,
		string label,
		string tenantMask,
		int expiryDay,
		bool allowMerge = false,
		IReadOnlyList<RoomCell> cells = null,
		bool forceReplaceCells = false,
		long groupId = 0L
	) => ClaimSubclaimLifecycle.UpsertSubclaim(_subclaims, roomId, label, tenantMask, expiryDay, allowMerge, cells, forceReplaceCells, groupId);

	/// <summary>Removes a room subclaim locally.</summary>
	public void RemoveSubclaimLocal(long roomId) {
		for (int i = _subclaims.Count - 1; i >= 0; i--) {
			if (_subclaims[i].RoomId == roomId) {
				_subclaims.RemoveAt(i);
			}
		}
	}

	/// <summary>Authoritatively sets a room subclaim (snapshotting room cells on initial lease) and broadcasts to peers.</summary>
	public bool SetSubclaimAuthoritative(long roomId, string label, string tenantMask, int expiryDay, bool allowMerge = false) {
		if (!GameManager.RunSimulation || roomId == 0L) {
			return false;
		}
		List<RoomCell> snapshot = TryGetSubclaim(roomId, out RoomSubclaim existing) && existing.HasSnapshottedCells
			? null
			: AreaClaimRegistry.SnapshotRoomCells(roomId);
		RoomSubclaim saved = ApplySubclaim(roomId, label, tenantMask, expiryDay, allowMerge, snapshot);
		if (saved == null) {
			return false;
		}
		AreaClaimNetwork.BroadcastSubclaim(this, roomId, remove: false, saved.Label, saved.TenantMask, saved.ExpiryDay, saved.AllowMerge, saved.GroupId, saved.Cells);
		return true;
	}

	/// <summary>Authoritatively removes a room subclaim and broadcasts to multiplayer peers.</summary>
	public bool RemoveSubclaimAuthoritative(long roomId) {
		if (!GameManager.RunSimulation || roomId == 0L) {
			return false;
		}
		RemoveSubclaimLocal(roomId);
		AreaClaimNetwork.BroadcastSubclaim(this, roomId, remove: true, string.Empty, string.Empty, 0, allowMerge: false, groupId: 0L, cells: null);
		return true;
	}

	/// <summary>Reconciles snapshotted room leases against live room splits or rejoined sibling partitions on the host.</summary>
	internal void ReconcileSubclaimsAuthoritative() =>
		ClaimSubclaimLifecycle.ReconcileSubclaims(this, _subclaims);

	/// <summary>Applies contest state and timers locally and updates claim status and snapshots immediately.</summary>
	public void ApplyContestState(int contestedWithClaimId, int pendingFromClaimId, ContestTimers timers = default) {
		ContestedWithClaimId = Math.Max(0, contestedWithClaimId);
		PendingContestFromClaimId = Math.Max(0, pendingFromClaimId);
		ContestTimers = ContestedWithClaimId > 0 ? timers : ContestTimers.None;
		EvaluateImmediateIfRunning();
	}

	/// <summary>Clears subclaims, roster, and contest state on dissolve.</summary>
	public void DissolveLocal() {
		_subclaims.Clear();
		_members.Clear();
		RegistrationOpen = false;
		ContestedWithClaimId = 0;
		PendingContestFromClaimId = 0;
		ContestTimers = ContestTimers.None;
		GraceRemainingSeconds = 0f;
		InactiveSeconds = 0f;
		IsServerClaim = false;
		HasOverlapConflict = false;
		_requiredPowerWatts = 0f;
		Status = AreaClaimStatus.Inactive;
		ClaimName = string.Empty;
		AreaClaimRegistry.RefreshSnapshots();
	}

	/// <summary>Applies admin server-claim flag locally, clearing any contest or inactivity state and refreshing status immediately.</summary>
	internal void ApplyServerClaim(bool isServerClaim) {
		IsServerClaim = isServerClaim;
		if (isServerClaim) {
			ContestedWithClaimId = 0;
			PendingContestFromClaimId = 0;
			ContestTimers = ContestTimers.None;
			InactiveSeconds = 0f;
		}
		EvaluateImmediateIfRunning();
		AreaClaimRegistry.RefreshSnapshots();
	}

	/// <summary>Re-evaluates live protection status immediately when the world is running so transitions never lag behind the poll tick.</summary>
	private void EvaluateImmediateIfRunning() {
		if (GameManager.GameState == GameState.Running) {
			ClaimMotherboardEvaluator.Evaluate(this, 0f);
		}
	}

	/// <summary>Resets accumulated inactivity (for example after salvage seizure or member activity).</summary>
	public void ResetInactivity() {
		InactiveSeconds = 0f;
		if (Status == AreaClaimStatus.Derelict) {
			Status = AreaClaimStatus.Active;
			AreaClaimRegistry.RefreshSnapshots();
		}
	}

	/// <summary>Applies synced inactivity seconds and optional status update from the authoritative evaluator or server.</summary>
	internal void ApplySyncedInactivity(float inactiveSeconds, bool updateStatus, AreaClaimStatus nextStatus) {
		InactiveSeconds = Math.Max(0f, inactiveSeconds);
		if (updateStatus && Status != nextStatus) {
			Status = nextStatus;
			AreaClaimRegistry.RefreshSnapshots();
		}
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData data = new ClaimMotherboardSaveData();
		InitialiseSaveData(ref data);
		return data;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is ClaimMotherboardSaveData claimData) {
			claimData.ClaimId = ClaimId;
			claimData.ClaimName = ClaimName ?? string.Empty;
			claimData.ContestedWithClaimId = ContestedWithClaimId;
			claimData.PendingContestFromClaimId = PendingContestFromClaimId;
			claimData.ContestPrepRemainingSeconds = ContestTimers.PrepRemaining;
			claimData.ContestLockRemainingSeconds = ContestTimers.LockRemaining;
			claimData.CeasefireRemainingSeconds = ContestTimers.CeasefireRemaining;
			claimData.GraceRemainingSeconds = GraceRemainingSeconds;
			claimData.InactiveSeconds = InactiveSeconds;
			claimData.IsServerClaim = IsServerClaim;
			claimData.RegistrationOpen = RegistrationOpen;
			claimData.Members = new List<ClaimMember>(_members);
			claimData.Subclaims = new List<RoomSubclaim>(_subclaims);
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData savedData) {
		base.DeserializeSave(savedData);
		if (savedData is ClaimMotherboardSaveData claimData) {
			ClaimId = claimData.ClaimId > 0 ? claimData.ClaimId : AreaClaimRegistry.AllocateClaimId();
			ClaimName = claimData.ClaimName ?? string.Empty;
			ContestedWithClaimId = claimData.ContestedWithClaimId;
			PendingContestFromClaimId = claimData.PendingContestFromClaimId;
			ContestTimers = ContestedWithClaimId > 0
				? new ContestTimers(claimData.ContestPrepRemainingSeconds, claimData.ContestLockRemainingSeconds, claimData.CeasefireRemainingSeconds)
				: ContestTimers.None;
			GraceRemainingSeconds = Math.Max(0f, claimData.GraceRemainingSeconds);
			InactiveSeconds = Math.Max(0f, claimData.InactiveSeconds);
			IsServerClaim = claimData.IsServerClaim;
			RegistrationOpen = claimData.RegistrationOpen;
			RestoreSavedMembers(claimData.Members);
			_subclaims.Clear();
			if (claimData.Subclaims != null) {
				_subclaims.AddRange(claimData.Subclaims);
			}
			AreaClaimRegistry.MarkFlagsDirty();
		}
	}

	private void RestoreSavedMembers(List<ClaimMember> savedMembers) {
		_members.Clear();
		if (savedMembers == null) {
			return;
		}
		for (int i = 0; i < savedMembers.Count; i++) {
			ClaimMember m = savedMembers[i];
			if (m != null) {
				ClaimRosterRules.UpsertMember(_members, m.ClientId, m.Name);
			}
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		ClaimMotherboardCodec.WriteJoin(writer, this, _subclaims, _members);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		ClaimMotherboardCodec.ReadJoin(reader, this);
	}

	/// <summary>Periodically evaluates claim geometry, relay lock, grace period, and screen refresh.</summary>
	private void Update() {
		if (GameManager.GameState == GameState.None) {
			return;
		}
		float now = Time.time;
		if (now < _nextPollAt) {
			return;
		}
		float dt = _lastPollTime > 0f ? Math.Min(now - _lastPollTime, 2f) : PollIntervalSeconds;
		_lastPollTime = now;
		_nextPollAt = now + PollIntervalSeconds;

		ClaimMotherboardEvaluator.Evaluate(this, dt);
		if (now >= _nextRoomReconcileAt) {
			_nextRoomReconcileAt = now + 2f;
			ReconcileSubclaimsAuthoritative();
		}
		EnsureScreenMounted();
		_screenHost?.TickRefresh(ParentComputer);
	}

	/// <summary>Commits newly evaluated claim metrics and refreshes lock-free snapshots when protection state changes.</summary>
	internal bool ApplyLiveMetrics(
		int flagCount,
		bool hasOversizedEdge,
		bool hasOverlapConflict,
		bool hasLiveLock,
		float maxEdgeMeters,
		float areaSqM,
		float powerWatts,
		float signal,
		float grace,
		float inactiveSeconds,
		ContestTimers contestTimers,
		AreaClaimStatus status
	) {
		bool derelictChanged = (Status == AreaClaimStatus.Derelict) != (status == AreaClaimStatus.Derelict);
		bool snapshotChanged = Status != status
			|| FlagCount != flagCount
			|| HasOverlapConflict != hasOverlapConflict
			|| HasOversizedEdge != hasOversizedEdge;
		FlagCount = flagCount;
		HasOversizedEdge = hasOversizedEdge;
		HasOverlapConflict = hasOverlapConflict;
		HasLiveLock = hasLiveLock;
		MaxEdgeLengthMeters = maxEdgeMeters;
		AreaSquareMeters = areaSqM;
		_requiredPowerWatts = powerWatts;
		SatelliteSignal = signal;
		GraceRemainingSeconds = grace;
		InactiveSeconds = inactiveSeconds;
		ContestTimers = contestTimers;
		Status = status;
		if (snapshotChanged) {
			AreaClaimRegistry.RefreshSnapshots();
		}
		return derelictChanged;
	}

	/// <summary>Restores top-level claim fields received during multiplayer join before subclaims and members are read.</summary>
	internal void ApplyJoinedState(
		int claimId,
		string name,
		int contestedWith,
		int pendingFrom,
		ContestTimers contestTimers,
		float grace,
		float inactiveSeconds,
		bool isServerClaim,
		bool registrationOpen
	) {
		ClaimId = claimId;
		ClaimName = name;
		ContestedWithClaimId = contestedWith;
		PendingContestFromClaimId = pendingFrom;
		ContestTimers = ContestedWithClaimId > 0 ? contestTimers : ContestTimers.None;
		GraceRemainingSeconds = grace;
		InactiveSeconds = inactiveSeconds;
		IsServerClaim = isServerClaim;
		RegistrationOpen = registrationOpen;
		_members.Clear();
		_subclaims.Clear();
	}

	/// <summary>Lazily mounts the WorldSpace Computer terminal UI on non-headless clients.</summary>
	private void EnsureScreenMounted() {
		if (_screenHost != null || GameManager.IsBatchMode) {
			return;
		}
		_screenHost = new ClaimMotherboardScreenHost(this);
	}
}
