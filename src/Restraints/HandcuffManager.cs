// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Items;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Prefabs;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using UnityEngine;

namespace AuthorisedPersonnel.Restraints;

/// <summary>Active handcuff state for a single restrained <see cref="Human"/>.</summary>
internal struct HandcuffRecord {
	/// <summary>Reference ID of the escorting <see cref="Human"/>, or <c>0</c> if unescorted.</summary>
	public long EscortHumanId;

	/// <summary><see cref="Time.time"/> timestamp when the target may begin slipping free.</summary>
	public float EscapeReadyAt;

	/// <summary>Deterministic per-session seed used for manual frisk concealment rolls.</summary>
	public int FriskSeed;

	/// <summary>True once an X-Ray Security Scanner has swept this restrained player, defeating manual frisk concealment.</summary>
	public bool RevealedByScanner;
}

/// <summary>
/// Authoritative runtime state for handcuffed players: timed cuffing, movement slowdown,
/// escort/hold following, 1 to 5 minute slip-out timer, and multiplayer synchronisation.
/// </summary>
internal static class HandcuffManager {
	/// <summary>Hold duration (seconds) required to apply handcuffs to a target.</summary>
	public const float CuffApplyDurationSeconds = 2.4f;

	/// <summary>Hold duration (seconds) required for another player to remove handcuffs.</summary>
	public const float UncuffDurationSeconds = 1.5f;

	/// <summary>Hold duration (seconds) on Right-Click required to frisk a cuffed player.</summary>
	public const float FriskDurationSeconds = 1.5f;

	/// <summary>Maximum distance (metres) allowed while applying handcuffs or toggling escort.</summary>
	public const float MaxApplyDistanceMeters = 2.2f;

	/// <summary>Ground movement speed multiplier while cuffed and unescorted.</summary>
	public const float CuffedSpeedScale = 0.36f;

	/// <summary>Distance (metres) in front of the escorting player where the cuffed target is led.</summary>
	public const float EscortFollowDistanceMeters = 1.15f;

	/// <summary>Hold duration (seconds) on Space to slip out of cuffs once the timer elapses.</summary>
	public const float SlipHoldDurationSeconds = 2.0f;

	private const float MinEscapeDelaySeconds = 60f;
	private const float MaxEscapeDelaySeconds = 300f;
	private const float DebugEscapeDelaySeconds = 15f;
	private const float EscortBreakDistanceMeters = 6.0f;
	private const int MaxJoinEntries = 1024;

	private static readonly System.Random Rng = new();
	private static readonly Dictionary<long, HandcuffRecord> Active = new();
	private static readonly List<long> TempIds = new();

	/// <summary>Whether any player in the current session is handcuffed.</summary>
	public static bool HasAnyCuffed => Active.Count > 0;

	/// <summary>Returns <c>true</c> when <paramref name="human"/> is currently handcuffed.</summary>
	public static bool IsCuffed(Human human) => human.IsAlive() && Active.ContainsKey(human.ReferenceId);

	/// <summary>Returns <c>true</c> when <paramref name="humanId"/> is currently handcuffed.</summary>
	public static bool IsCuffed(long humanId) => humanId > 0L && Active.ContainsKey(humanId);

	/// <summary>Gets the active <see cref="HandcuffRecord"/> for <paramref name="human"/>.</summary>
	public static bool TryGetRecord(Human human, out HandcuffRecord record) {
		if (!human.IsAlive()) {
			record = default;
			return false;
		}
		return Active.TryGetValue(human.ReferenceId, out record);
	}

	/// <summary>Returns <c>true</c> when <paramref name="human"/> is alive, cuffed, and their slip-out timer has elapsed.</summary>
	public static bool CanSlipFree(Human human) =>
		human.IsAlive()
		&& !human.IsDead
		&& TryGetRecord(human, out HandcuffRecord record)
		&& Time.time >= record.EscapeReadyAt;

	/// <summary>Copies all currently cuffed human reference IDs into <paramref name="output"/>.</summary>
	public static void CopyCuffedIds(List<long> output) {
		output.Clear();
		foreach (long id in Active.Keys) {
			output.Add(id);
		}
	}

	/// <summary>Requests applying <paramref name="cuffs"/> to <paramref name="target"/> (SP or MP client).</summary>
	public static void RequestCuff(Human target, Handcuffs cuffs) {
		if (!target.IsAlive() || !cuffs.IsAlive()) {
			return;
		}
		if (GameManager.RunSimulation) {
			CuffServer(target, cuffs);
		} else if (NetworkManager.IsClient) {
			new HandcuffActionMessage {
				TargetHumanId = target.ReferenceId,
				CuffsItemId = cuffs.ReferenceId,
				Action = (byte)HandcuffActionKind.Cuff
			}.SendToHost();
		}
	}

	/// <summary>Requests self-cuffing for debug testing when <see cref="AuthorisedPersonnelConfig.DebugAllowSelfCuff"/> is enabled.</summary>
	public static void RequestSelfCuff(Human self, Handcuffs cuffs) {
		if (!AuthorisedPersonnelConfig.DebugAllowSelfCuff || !self.IsAlive() || !cuffs.IsAlive()) {
			return;
		}
		if (GameManager.RunSimulation) {
			CuffServer(self, cuffs);
		} else if (NetworkManager.IsClient) {
			new HandcuffActionMessage {
				TargetHumanId = self.ReferenceId,
				CuffsItemId = cuffs.ReferenceId,
				Action = (byte)HandcuffActionKind.SelfCuff
			}.SendToHost();
		}
	}

	/// <summary>Requests toggling escort hold on a cuffed <paramref name="target"/>.</summary>
	public static void RequestToggleEscort(Human target, Human escort) {
		if (!target.IsAlive() || !escort.IsAlive()) {
			return;
		}
		if (GameManager.RunSimulation) {
			ToggleEscortServer(target, escort);
		} else if (NetworkManager.IsClient) {
			new HandcuffActionMessage {
				TargetHumanId = target.ReferenceId,
				Action = (byte)HandcuffActionKind.ToggleEscort
			}.SendToHost();
		}
	}

	/// <summary>Requests removing cuffs from <paramref name="target"/>.</summary>
	public static void RequestUncuff(Human target) {
		if (!target.IsAlive()) {
			return;
		}
		if (GameManager.RunSimulation) {
			UncuffServer(target);
		} else if (NetworkManager.IsClient) {
			new HandcuffActionMessage {
				TargetHumanId = target.ReferenceId,
				Action = (byte)HandcuffActionKind.Uncuff
			}.SendToHost();
		}
	}

	/// <summary>Requests slipping out of cuffs once the escape timer has elapsed.</summary>
	public static void RequestSlipFree(Human self) {
		if (!self.IsAlive() || !CanSlipFree(self)) {
			return;
		}
		if (GameManager.RunSimulation) {
			TrySlipFreeServer(self);
		} else if (NetworkManager.IsClient) {
			new HandcuffActionMessage {
				TargetHumanId = self.ReferenceId,
				Action = (byte)HandcuffActionKind.SlipFree
			}.SendToHost();
		}
	}

	/// <summary>Authoritatively cuffs <paramref name="target"/> and consumes <paramref name="cuffs"/>.</summary>
	public static void CuffServer(Human target, Handcuffs cuffs) {
		if (!GameManager.RunSimulation || !target.IsAlive() || target.IsDead || IsCuffed(target)) {
			return;
		}
		if (cuffs.IsAlive()) {
			OnServer.Destroy(cuffs);
		}
		HandcuffDropHelper.DropHeldItemsSafely(target);

		ReleaseAnyEscortedBy(target.ReferenceId);

		float escapeDelay = AuthorisedPersonnelConfig.DebugAllowSelfCuff
			? DebugEscapeDelaySeconds
			: MinEscapeDelaySeconds + (float)(Rng.NextDouble() * (MaxEscapeDelaySeconds - MinEscapeDelaySeconds));

		Active[target.ReferenceId] = new HandcuffRecord {
			EscortHumanId = 0L,
			EscapeReadyAt = Time.time + escapeDelay,
			FriskSeed = Rng.Next(1, int.MaxValue),
			RevealedByScanner = false
		};

		HandcuffIkDriver.EnsureAttached();
		BroadcastState(target.ReferenceId, isCuffed: true, escortId: 0L, secondsUntilEscape: escapeDelay);
	}

	/// <summary>Authoritatively toggles escort hold on <paramref name="target"/> by <paramref name="escort"/>.</summary>
	public static void ToggleEscortServer(Human target, Human escort) {
		if (!GameManager.RunSimulation || !target.IsAlive() || !escort.IsAlive() || target == escort || IsCuffed(escort)) {
			return;
		}
		if (!Active.TryGetValue(target.ReferenceId, out HandcuffRecord rec)) {
			return;
		}

		if (rec.EscortHumanId == escort.ReferenceId) {
			rec.EscortHumanId = 0L;
		} else {
			if (Vector3.Distance(target.Position, escort.Position) > MaxApplyDistanceMeters + 0.6f) {
				return;
			}
			ReleaseAnyEscortedBy(escort.ReferenceId);
			rec.EscortHumanId = escort.ReferenceId;
		}

		Active[target.ReferenceId] = rec;
		float remaining = Mathf.Max(0f, rec.EscapeReadyAt - Time.time);
		BroadcastState(target.ReferenceId, isCuffed: true, rec.EscortHumanId, remaining);
	}

	/// <summary>Authoritatively slips <paramref name="target"/> free if their escape timer has elapsed.</summary>
	public static void TrySlipFreeServer(Human target) {
		if (!GameManager.RunSimulation || !CanSlipFree(target)) {
			return;
		}
		UncuffServer(target);
	}

	/// <summary>Authoritatively uncuffs <paramref name="target"/> and drops reusable <see cref="Handcuffs"/>.</summary>
	public static void UncuffServer(Human target) {
		if (!GameManager.RunSimulation || !target.IsAlive()) {
			return;
		}
		if (!Active.Remove(target.ReferenceId)) {
			return;
		}
		HandcuffFriskClient.NotifyTargetUncuffed(target.ReferenceId);

		HandcuffDropHelper.SpawnDroppedCuffs(target);
		BroadcastState(target.ReferenceId, isCuffed: false, escortId: 0L, secondsUntilEscape: 0f);
	}

	/// <summary>Marks a cuffed <paramref name="target"/> as scanned by an X-Ray Security Scanner so follow-up frisks find concealed items.</summary>
	public static void NotifyScannerCheckedServer(Human target) {
		if (!GameManager.RunSimulation || !target.IsAlive()) {
			return;
		}
		if (Active.TryGetValue(target.ReferenceId, out HandcuffRecord rec) && !rec.RevealedByScanner) {
			rec.RevealedByScanner = true;
			Active[target.ReferenceId] = rec;
		}
	}

	/// <summary>Applies a state update received from the server on a multiplayer client.</summary>
	public static void ApplySyncedState(long targetHumanId, bool isCuffed, long escortId, float secondsUntilEscape) {
		if (targetHumanId <= 0L) {
			return;
		}
		if (!isCuffed) {
			Active.Remove(targetHumanId);
			HandcuffFriskClient.NotifyTargetUncuffed(targetHumanId);
			return;
		}

		Active[targetHumanId] = new HandcuffRecord {
			EscortHumanId = escortId > 0L ? escortId : 0L,
			EscapeReadyAt = Time.time + Mathf.Max(0f, secondsUntilEscape)
		};
		HandcuffIkDriver.EnsureAttached();
	}

	/// <summary>Periodically cleans up dead targets or broken escorts on the simulation host.</summary>
	public static void TickServer() {
		if (!GameManager.RunSimulation || Active.Count == 0) {
			return;
		}
		CopyCuffedIds(TempIds);
		for (int i = 0; i < TempIds.Count; i++) {
			ValidateActiveRecord(TempIds[i]);
		}
	}

	/// <summary>Serialises all active handcuff records into the multiplayer join suffix.</summary>
	public static void SerializeJoinSnapshot(RocketBinaryWriter writer) =>
		HandcuffJoinSnapshotHelper.Serialize(writer, Active);

	/// <summary>Deserialises active handcuff records from the multiplayer join stream.</summary>
	public static void DeserializeJoinSnapshot(RocketBinaryReader reader) {
		Active.Clear();
		HandcuffJoinSnapshotHelper.Deserialize(reader, MaxJoinEntries, static (id, escortId, remaining) =>
			ApplySyncedState(id, isCuffed: true, escortId, remaining)
		);
	}

	/// <summary>Returns <c>false</c> when jump input should be suppressed for <paramref name="controller"/>.</summary>
	public static bool ShouldAllowJump(MovementController controller) => HandcuffJumpGuard.ShouldAllowJump(controller);

	/// <summary>Clears all session handcuff state and visuals on world teardown.</summary>
	public static void Reset() {
		Active.Clear();
		HandcuffFriskClient.Reset();
		HandcuffJumpGuard.Reset();
		HandcuffIkDriver.Reset();
	}

	/// <summary>Checks whether a cuffed target died or drifted out of escort tether distance and updates state accordingly.</summary>
	private static void ValidateActiveRecord(long targetId) {
		if (!Active.TryGetValue(targetId, out HandcuffRecord rec)) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(targetId, out Human target) || target.IsDead) {
			Active.Remove(targetId);
			HandcuffFriskClient.NotifyTargetUncuffed(targetId);
			if (target.IsAlive()) {
				HandcuffDropHelper.SpawnDroppedCuffs(target);
			}
			BroadcastState(targetId, isCuffed: false, escortId: 0L, secondsUntilEscape: 0f);
			return;
		}
		if (rec.EscortHumanId <= 0L) {
			return;
		}
		if (!ThingLifetime.TryFindAlive(rec.EscortHumanId, out Human escort)
			|| escort.IsDead
			|| IsCuffed(escort)
			|| Vector3.Distance(target.Position, escort.Position) > EscortBreakDistanceMeters) {
			rec.EscortHumanId = 0L;
			Active[targetId] = rec;
			float remaining = Mathf.Max(0f, rec.EscapeReadyAt - Time.time);
			BroadcastState(targetId, isCuffed: true, escortId: 0L, secondsUntilEscape: remaining);
		}
	}

	/// <summary>Releases any restrained players currently escorted by <paramref name="escortId"/>.</summary>
	private static void ReleaseAnyEscortedBy(long escortId) {
		CopyCuffedIds(TempIds);
		for (int i = 0; i < TempIds.Count; i++) {
			long id = TempIds[i];
			if (Active.TryGetValue(id, out HandcuffRecord rec) && rec.EscortHumanId == escortId) {
				rec.EscortHumanId = 0L;
				Active[id] = rec;
				BroadcastState(id, isCuffed: true, escortId: 0L, Mathf.Max(0f, rec.EscapeReadyAt - Time.time));
			}
		}
	}

	/// <summary>Broadcasts a restraint state update from the simulation host to all multiplayer clients.</summary>
	private static void BroadcastState(long targetId, bool isCuffed, long escortId, float secondsUntilEscape) =>
		HandcuffStateMessage.Broadcast(targetId, isCuffed, escortId, secondsUntilEscape);
}

/// <summary>
/// Computes safe floor-drop positions outside a <see cref="Human"/>'s capsule collider so dropped
/// held items, confiscated frisk items, and uncuffed handcuffs never pop the player upward.
/// </summary>
internal static class HandcuffDropHelper {
	/// <summary>Returns a drop position cleanly in front of <paramref name="target"/> (or to the side if flush against a wall).</summary>
	public static Vector3 ResolveSafeDropPosition(Human target, int spreadIndex = 0) {
		Vector3 flatForward = Vector3.ProjectOnPlane(target.EntityRotation * Vector3.forward, Vector3.up);
		if (flatForward.sqrMagnitude < 0.001f) {
			flatForward = Vector3.ProjectOnPlane(target.transform.forward, Vector3.up);
		}
		flatForward = flatForward.sqrMagnitude > 0.001f ? flatForward.normalized : Vector3.forward;
		Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward).normalized;

		float capsuleRadius = target.MasterCollider != null ? target.MasterCollider.radius : 0.32f;
		float desiredForward = capsuleRadius + 0.30f;
		float lateralFan = ComputeLateralFan(spreadIndex);
		Vector3 origin = target.Position + Vector3.up * 0.45f;

		if (Physics.Raycast(origin, flatForward, out RaycastHit hit, desiredForward + 0.12f, ~0, QueryTriggerInteraction.Ignore)) {
			float safeForward = Mathf.Max(0f, hit.distance - 0.12f);
			if (safeForward < capsuleRadius + 0.10f) {
				float sideSign = spreadIndex % 2 == 0 ? 1f : -1f;
				return origin + flatRight * (sideSign * (capsuleRadius + 0.28f));
			}
			return origin + flatForward * safeForward + flatRight * lateralFan;
		}

		return origin + flatForward * desiredForward + flatRight * lateralFan;
	}

	/// <summary>Drops any items held in <paramref name="target"/>'s hands cleanly in front of their capsule.</summary>
	public static void DropHeldItemsSafely(Human target) {
		int spread = 0;
		DropHandSlot(target, target.LeftHandSlot, ref spread);
		DropHandSlot(target, target.RightHandSlot, ref spread);
	}

	/// <summary>Spawns a reusable <see cref="Handcuffs"/> item cleanly in front of <paramref name="target"/>.</summary>
	public static void SpawnDroppedCuffs(Human target) {
		Handcuffs prefab = Prefab.Find<Handcuffs>(HandcuffsPrefabs.HandcuffsName);
		if (prefab != null) {
			OnServer.Create<Handcuffs>(prefab, ResolveSafeDropPosition(target), Quaternion.identity);
		}
	}

	private static float ComputeLateralFan(int spreadIndex) {
		if (spreadIndex <= 0) {
			return 0f;
		}
		float sign = spreadIndex % 2 == 1 ? 1f : -1f;
		float offset = Mathf.Min(0.36f, ((spreadIndex + 1) / 2) * 0.14f);
		return sign * offset;
	}

	private static void DropHandSlot(Human target, Slot slot, ref int spread) {
		DynamicThing held = slot?.Get();
		if (held.IsAlive()) {
			OnServer.MoveToWorld(held, ResolveSafeDropPosition(target, spread++), held.ThingTransformRotation);
		}
	}
}

/// <summary>Binary join-snapshot serialiser for <see cref="HandcuffManager"/>.</summary>
internal static class HandcuffJoinSnapshotHelper {
	public static void Serialize(RocketBinaryWriter writer, Dictionary<long, HandcuffRecord> active) {
		BinaryIoHelper.WriteIdPairs(writer, active, static (w, rec) => {
			w.WriteInt64(rec.EscortHumanId);
			w.WriteSingle(Mathf.Max(0f, rec.EscapeReadyAt - Time.time));
		});
	}

	public static void Deserialize(RocketBinaryReader reader, int maxEntries, Action<long, long, float> onEntry) {
		BinaryIoHelper.ReadIdPairs(
			reader,
			maxEntries,
			static r => (EscortId: r.ReadInt64(), Remaining: r.ReadSingle()),
			(id, item) => onEntry(id, item.EscortId, item.Remaining)
		);
	}
}
