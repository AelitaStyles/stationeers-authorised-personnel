// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Entities;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Late-execution IK driver animating a melee swing arc on a <see cref="Human"/>'s holding arm
/// when swinging a <see cref="SecurityBaton"/>.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed class SecurityBatonSwingDriver : MonoBehaviour {
	private const float SwingDurationSeconds = 0.30f;

	private static readonly SingletonHost<SecurityBatonSwingDriver> Host = new("AuthorisedPersonnel_BatonSwingDriver");

	/// <summary>Tracks active baton swing parameters for a single <see cref="Human"/>.</summary>
	private struct SwingState {
		public bool IsLeftHand;
		public float StartTime;
	}

	private readonly Dictionary<long, SwingState> _swings = new();
	private readonly List<long> _keys = new();

	/// <summary>Starts a baton swing animation for <paramref name="human"/> on the specified hand.</summary>
	public static void TriggerSwing(Human human, bool isLeftHand) {
		if (GameManager.IsBatchMode || !human.IsAlive()) {
			return;
		}
		SecurityBatonSwingDriver driver = Host.GetOrCreate();
		if (driver != null) {
			driver._swings[human.ReferenceId] = new SwingState {
				IsLeftHand = isLeftHand,
				StartTime = Time.time
			};
		}
	}

	/// <summary>Clears all active swing animations and destroys the singleton host.</summary>
	public static void Reset() => Host.Destroy();

	/// <summary>Advances all active baton swing animations after animator evaluation.</summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode || _swings.Count == 0) {
			return;
		}

		_keys.Clear();
		foreach (long id in _swings.Keys) {
			_keys.Add(id);
		}

		float now = Time.time;
		for (int i = 0; i < _keys.Count; i++) {
			TickSwing(_keys[i], now);
		}
	}

	/// <summary>Clears active swing entries when the singleton driver is destroyed.</summary>
	private void OnDestroy() {
		_swings.Clear();
		Host.NotifyDestroyed(this);
	}

	/// <summary>Steps one player's baton swing timer and removes completed or invalid entries.</summary>
	private void TickSwing(long humanId, float now) {
		if (!_swings.TryGetValue(humanId, out SwingState state)) {
			return;
		}
		float elapsed = now - state.StartTime;
		if (elapsed >= SwingDurationSeconds || !ThingLifetime.TryFindAlive(humanId, out Human human) || human.IsDead) {
			_swings.Remove(humanId);
			return;
		}

		ApplySwingPose(human, state.IsLeftHand, Mathf.Clamp01(elapsed / SwingDurationSeconds));
	}

	/// <summary>Solves two-bone IK along the baton's windup-to-strike arc for <paramref name="human"/>.</summary>
	private static void ApplySwingPose(Human human, bool isLeftHand, float progress) {
		Animator anim = human.Animator;
		if (anim == null) {
			return;
		}

		Transform shoulder = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
		if (shoulder == null) {
			return;
		}

		ResolveAimFrame(human, out Vector3 forward, out Vector3 right, out Vector3 up);
		float side = isLeftHand ? -1f : 1f;
		ComputeArcTarget(progress, out Vector3 localOffset, out float blend);

		Vector3 targetPos = shoulder.position
			+ forward * localOffset.z
			+ right * (localOffset.x * side)
			+ up * localOffset.y;
		Vector3 elbowHint = (right * (0.65f * side) - up * 0.70f - forward * 0.25f).normalized;

		HandheldInspectIk.SolveArmToPoint(human, isLeftHand, targetPos, elbowHint, blend: blend);
	}

	/// <summary>Resolves the camera or entity-facing basis used to orient the baton swing arc.</summary>
	private static void ResolveAimFrame(Human human, out Vector3 forward, out Vector3 right, out Vector3 up) {
		Transform cam = human == Human.LocalHuman && Camera.main != null ? Camera.main.transform : null;
		if (cam != null) {
			forward = cam.forward;
			right = cam.right;
			up = cam.up;
			return;
		}

		forward = human.EntityRotation * Vector3.forward;
		if (forward.sqrMagnitude < 0.001f) {
			forward = human.transform.forward;
		}
		forward.Normalize();
		up = Vector3.up;
		right = Vector3.Cross(up, forward).normalized;
	}

	/// <summary>Evaluates shoulder-local hand offset and IK blend weight across windup, strike, and recovery phases.</summary>
	private static void ComputeArcTarget(float progress, out Vector3 offset, out float blend) {
		Vector3 windup = new(0.24f, 0.22f, 0.16f);
		Vector3 strike = new(-0.18f, -0.14f, 0.44f);

		if (progress < 0.22f) {
			float t = progress / 0.22f;
			offset = windup;
			blend = Mathf.SmoothStep(0f, 1f, t);
			return;
		}
		if (progress < 0.62f) {
			float t = (progress - 0.22f) / 0.40f;
			offset = Vector3.Lerp(windup, strike, t * t);
			blend = 1f;
			return;
		}

		float recover = (progress - 0.62f) / 0.38f;
		offset = strike;
		blend = 1f - Mathf.SmoothStep(0f, 1f, recover);
	}
}
