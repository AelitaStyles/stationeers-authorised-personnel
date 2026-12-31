// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Threading;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.UI;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Save data for <see cref="CrackingCartridge"/> persisting its cloned card memory.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;CrackingCartridgeSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(CrackingCartridgeSaveData))]
public class CrackingCartridgeSaveData : DynamicThingSaveData {
	/// <summary>Packed six-digit code stored in cartridge memory, or <c>-1</c> if empty.</summary>
	[XmlElement]
	public int ClonedCodeValue { get; set; } = -1;
}

/// <summary>
/// Tablet cartridge for brute-forcing MkII locks with an <see cref="AdvancedTablet"/> IC10 chip
/// + held <see cref="AccessCardCracker"/>, and for cloning held <see cref="AccessCardMkII"/> cards
/// into memory and writing them onto a <see cref="AccessCardCracker"/>.
/// </summary>
public class CrackingCartridge : Cartridge {
	private const float MaxProbeDistance = 3.5f;
	private const float MaxServerProbeDistance = 4.5f;

	private volatile int _clonedCodeValue = -1;
	private volatile int _matchedCodeValue = -1;
	private volatile int _lastTriedCodeValue = -1;
	private volatile int _matchState; // 0 = none, 1 = user match, 2 = admin match
	private volatile int _attemptsCount;
	private volatile bool _matchBroadcastPending;
	private volatile AccessCardCracker _cachedOffHandCracker;
	private long _probeTargetId;
	private long _lastSentProbeTargetId;
	private string _statusMessage = "READY";

	private CrackingCartridgeScreenView _screenView;

	/// <summary>Cloned six-digit code stored in cartridge memory.</summary>
	public AccessCode ClonedCode => new(_clonedCodeValue);

	/// <summary>Most recent code that matched a targeted MkII lock.</summary>
	public AccessCode MatchedCode => new(_matchedCodeValue);

	/// <summary>Match state for IC10 readout: <c>0</c> = none, <c>1</c> = User match, <c>2</c> = Admin match.</summary>
	public int MatchState => _matchState;

	/// <inheritdoc />
	public override float ScanTime => 0.4f;

	/// <inheritdoc />
	public override string ScanActionText {
		get {
			AccessCardMkII otherHandCard = FindOtherHandCard();
			if (otherHandCard is AccessCardCracker) {
				return ClonedCode.IsValid ? $"Write {ClonedCode}" : string.Empty;
			}
			if (otherHandCard != null) {
				return $"Clone {otherHandCard.CardCode}";
			}
			return string.Empty;
		}
	}

	/// <inheritdoc />
	public override void Awake() {
		base.Awake();
		if (!GameManager.IsBatchMode && RectTransform != null) {
			_screenView = new CrackingCartridgeScreenView(RectTransform);
		}
	}

	/// <summary>Updates the server-authoritative probe target ID for IC10 evaluation.</summary>
	internal void SetAuthoritativeProbeTarget(long targetId) {
		long sanitised = targetId > 0 ? targetId : 0;
		Interlocked.Exchange(ref _probeTargetId, sanitised);
		if (sanitised <= 0) {
			_matchState = 0;
		}
	}

	/// <summary>
	/// Thread-safe server-side match evaluation called when an <see cref="AdvancedTablet"/> IC10
	/// reads <c>Setting</c> or <c>Ratio</c>. Uses only volatile/concurrent state and defers MP broadcasts to <see cref="Update"/>.
	/// </summary>
	internal void EvaluateForLogicRead() {
		if (!GameManager.RunSimulation) {
			return;
		}
		long targetId = Interlocked.Read(ref _probeTargetId);
		EvaluateAgainstTargetId(targetId, _cachedOffHandCracker, allowDirectBroadcast: false);
	}

	/// <inheritdoc />
	protected virtual void Update() {
		if (!GameManager.RunSimulation) {
			return;
		}
		AccessCardCracker offHandCracker = FindOtherHandCard() as AccessCardCracker;
		_cachedOffHandCracker = offHandCracker;
		RevalidateServerProbeTarget();
		if (NetworkManager.IsServer && _matchBroadcastPending) {
			_matchBroadcastPending = false;
			if (offHandCracker.IsAlive()) {
				AuthorisedPersonnelNetwork.BroadcastCardData(offHandCracker);
			}
			AuthorisedPersonnelNetwork.BroadcastCartridgeMemory(this);
		}
	}

	/// <summary>Clears the server-side probe target if the tablet is unpowered, stowed, or the target moves out of range or becomes protected.</summary>
	private void RevalidateServerProbeTarget() {
		long targetId = Interlocked.Read(ref _probeTargetId);
		if (targetId <= 0L) {
			return;
		}
		Human holder = Tablet.IsAlive() ? Tablet.RootParentHuman : null;
		if (!Tablet.IsAlive()
			|| !Tablet.OnOff
			|| !Tablet.Powered
			|| !holder.IsAlive()
			|| !ThingLifetime.TryFindAlive(targetId, out Thing target)
			|| !target.HasAccessState
			|| !DeviceLockRegistry.HasMkIILock(target)
			|| !AreaClaimRegistry.CanCrackThing(target)
			|| Vector3.Distance(holder.Position, target.Position) > MaxServerProbeDistance) {
			Interlocked.Exchange(ref _probeTargetId, 0L);
			_matchState = 0;
		}
	}

	/// <inheritdoc />
	public override void OnScreenUpdate() {
		base.OnScreenUpdate();

		Thing target = GetAimedLockedTarget();
		long targetId = target.IsAlive() ? target.ReferenceId : 0L;
		AccessCardMkII otherHandCard = FindOtherHandCard();
		_cachedOffHandCracker = otherHandCard as AccessCardCracker;
		SyncProbeTarget(targetId);
		EvaluateAgainstTargetId(targetId, _cachedOffHandCracker, allowDirectBroadcast: GameManager.RunSimulation);

		if (GameManager.IsBatchMode || _screenView == null || !_screenView.IsReady) {
			return;
		}

		string targetName = target.IsAlive() ? target.DisplayName ?? string.Empty : string.Empty;
		_screenView.UpdateDisplay(
			targetName,
			otherHandCard,
			_attemptsCount,
			_matchState,
			MatchedCode,
			_statusMessage,
			ClonedCode
		);
	}

	/// <summary>Updates the server's probe target directly on the host or sends an edge-triggered target change from clients.</summary>
	private void SyncProbeTarget(long targetId) {
		if (GameManager.RunSimulation) {
			Interlocked.Exchange(ref _probeTargetId, targetId);
			return;
		}

		if (targetId != _lastSentProbeTargetId) {
			_lastSentProbeTargetId = targetId;
			AuthorisedPersonnelNetwork.SendProbeTarget(ReferenceId, targetId);
		}
	}

	/// <inheritdoc />
	public override void OnTabletScanned(Thing thing) {
		base.OnTabletScanned(thing);
		AccessCardMkII otherCard = FindOtherHandCard();
		if (otherCard is AccessCardCracker) {
			if (ClonedCode.IsValid) {
				AuthorisedPersonnelNetwork.RequestCrackingAction(this, CrackingActionKind.WriteToCrackingCard);
				_statusMessage = $"WROTE {ClonedCode}";
			}
		} else if (otherCard != null && otherCard.CardCode.IsValid) {
			AuthorisedPersonnelNetwork.RequestCrackingAction(this, CrackingActionKind.CloneFromOtherHand);
			_statusMessage = $"CLONED {otherCard.CardCode}";
		}
	}

	/// <summary>Applies server-synced cloned code memory on a multiplayer client.</summary>
	internal void ApplySyncedMemory(int codeValue) {
		_clonedCodeValue = codeValue >= AccessCode.MinValue && codeValue <= AccessCode.MaxValue ? codeValue : -1;
	}

	/// <summary>Executes clone/write/clear actions authoritatively on the simulation host.</summary>
	internal void ExecuteActionAuthoritative(CrackingActionKind action) {
		if (!GameManager.RunSimulation) {
			return;
		}

		AccessCardMkII otherCard = FindOtherHandCard();
		switch (action) {
			case CrackingActionKind.CloneFromOtherHand:
				ExecuteCloneAction(otherCard);
				break;

			case CrackingActionKind.WriteToCrackingCard:
				ExecuteWriteAction(otherCard);
				break;

			case CrackingActionKind.ClearMemory:
				ExecuteClearMemoryAction();
				break;
		}
	}

	/// <summary>Copies the valid code from an off-hand MkII card into cartridge memory.</summary>
	private void ExecuteCloneAction(AccessCardMkII otherCard) {
		if (otherCard == null || otherCard is AccessCardCracker || !otherCard.CardCode.IsValid) {
			return;
		}

		_clonedCodeValue = otherCard.CardCode.Value;
		_statusMessage = $"CLONED {ClonedCode}";
		AuthorisedPersonnelNetwork.BroadcastCartridgeMemory(this);
	}

	/// <summary>Writes the stored server-authoritative code onto an off-hand <see cref="AccessCardCracker"/>.</summary>
	private void ExecuteWriteAction(AccessCardMkII otherCard) {
		if (otherCard is not AccessCardCracker cracker) {
			return;
		}

		AccessCode codeToWrite = ClonedCode;
		if (!codeToWrite.IsValid) {
			return;
		}

		cracker.SetCardData(codeToWrite, expiryDay: 0, broadcast: true);
		_statusMessage = $"WROTE {codeToWrite}";
	}

	/// <summary>Resets stored memory, match state, and attempt counters.</summary>
	private void ExecuteClearMemoryAction() {
		_clonedCodeValue = -1;
		_matchedCodeValue = -1;
		_matchState = 0;
		_attemptsCount = 0;
		_statusMessage = "CLEARED";
		AuthorisedPersonnelNetwork.BroadcastCartridgeMemory(this);
	}

	/// <summary>Evaluates <paramref name="cracker"/> against <paramref name="targetId"/> using only thread-safe state when off-thread.</summary>
	private void EvaluateAgainstTargetId(long targetId, AccessCardCracker cracker, bool allowDirectBroadcast) {
		if (targetId <= 0 || ReferenceEquals(cracker, null) || !cracker.CardCode.IsValid) {
			_matchState = 0;
			return;
		}

		AccessCode candidate = cracker.CardCode;
		if (candidate.Value != _lastTriedCodeValue) {
			_lastTriedCodeValue = candidate.Value;
			_attemptsCount++;
		}

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(targetId);
		if (!rule.HasLock) {
			_matchState = 0;
			return;
		}

		int previousCloned = _clonedCodeValue;
		_matchState = ComputeMatchLevel(rule, candidate);
		if (_matchState > 0) {
			_matchedCodeValue = candidate.Value;
			_clonedCodeValue = candidate.Value;
		}

		if (_clonedCodeValue != previousCloned && NetworkManager.IsServer) {
			NotifyServerMatch(cracker, allowDirectBroadcast);
		}
	}

	/// <summary>Evaluates whether <paramref name="candidate"/> matches Admin (2), User (1), or neither (0) on <paramref name="rule"/>.</summary>
	private static int ComputeMatchLevel(DeviceAccessRule rule, AccessCode candidate) {
		if (rule.AdminMask.Matches(candidate)) {
			return 2;
		}
		return rule.UserMask.Matches(candidate) ? 1 : 0;
	}

	/// <summary>Broadcasts a newly cracked match immediately on the main thread or defers it when called off-thread by IC10.</summary>
	private void NotifyServerMatch(AccessCardCracker cracker, bool allowDirectBroadcast) {
		if (allowDirectBroadcast) {
			AuthorisedPersonnelNetwork.BroadcastCardData(cracker);
			AuthorisedPersonnelNetwork.BroadcastCartridgeMemory(this);
		} else {
			_matchBroadcastPending = true;
		}
	}

	/// <summary>Returns the aimed MkII-locked device within probe range, or <c>null</c>.</summary>
	private Thing GetAimedLockedTarget() {
		if (!RootParent.IsAlive() || !RootParent.HasAuthority) {
			return null;
		}
		Thing cursor = CursorManager.CursorThing;
		if (!cursor.IsAlive() || !cursor.HasAccessState || !DeviceLockRegistry.HasMkIILock(cursor) || !AreaClaimRegistry.CanCrackThing(cursor)) {
			return null;
		}
		if (Vector3.Distance(RootParent.Position, cursor.Position) > MaxProbeDistance) {
			return null;
		}
		return cursor;
	}

	/// <summary>Returns a live <see cref="AccessCardMkII"/> held in the player's opposite hand, or <c>null</c>.</summary>
	private AccessCardMkII FindOtherHandCard() {
		Thing other = GetOppositeHandThing();
		return other is AccessCardMkII card && card.IsAlive() ? card : null;
	}

	/// <summary>Returns the <see cref="Thing"/> held in the hand opposite this cartridge's tablet, or <c>null</c>.</summary>
	private Thing GetOppositeHandThing() {
		Human holder = Tablet.IsAlive() ? Tablet.RootParentHuman : null;
		if (!holder.IsAlive()) {
			return null;
		}

		Thing left = holder.LeftHandSlot?.Get();
		Thing right = holder.RightHandSlot?.Get();
		if (left == Tablet) {
			return right;
		}
		return right == Tablet ? left : null;
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData savedData = new CrackingCartridgeSaveData();
		InitialiseSaveData(ref savedData);
		return savedData;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is CrackingCartridgeSaveData data) {
			data.ClonedCodeValue = _clonedCodeValue;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData saveData) {
		base.DeserializeSave(saveData);
		if (saveData is CrackingCartridgeSaveData data) {
			AccessCode loaded = new(data.ClonedCodeValue);
			_clonedCodeValue = loaded.IsValid ? loaded.Value : -1;
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteInt32(_clonedCodeValue);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		AccessCode joined = new(reader.ReadInt32());
		_clonedCodeValue = joined.IsValid ? joined.Value : -1;
	}
}
