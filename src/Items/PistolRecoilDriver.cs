// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Entities;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Late-execution recoil driver animating sharp camera pitch/yaw kick, roll jolt,
/// physical pistol kickback/muzzle-climb recovery, and reciprocating <c>Slide</c> blowback/lockback
/// on every <see cref="SecurityPistol"/> shot. Headless-safe.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed class PistolRecoilDriver : MonoBehaviour {
	/// <summary>Rearward local X displacement (metres) when the breech slide is fully open.</summary>
	internal const float SlideOpenOffsetX = 0.052f;

	private const float GunKickDuration = 0.24f;
	private const float GunSnapEnd = 0.16f;
	private const float SlideCycleDuration = 0.18f;
	private const float SlideSnapFraction = 0.22f;
	private const float SlideHoldFraction = 0.44f;
	private const float CameraKickDuration = 0.055f;
	private const float CameraRollDuration = 0.18f;

	private static readonly SingletonHost<PistolRecoilDriver> Host = new("AuthorisedPersonnel_PistolRecoilDriver");
	private static readonly System.Random Rng = new();

	/// <summary>Active recoil kickback animation state for a single <see cref="SecurityPistol"/>.</summary>
	private struct GunKickState {
		public SecurityPistol Pistol;
		public Vector3 BaseLocalPos;
		public Quaternion BaseLocalRot;
		public float StartTime;
		public float Strength;
	}

	/// <summary>Active reciprocating slide blowback animation state for a single <see cref="SecurityPistol"/>.</summary>
	private struct SlideCycleState {
		public SecurityPistol Pistol;
		public float StartTime;
		public bool LockOpen;
	}

	private readonly Dictionary<long, GunKickState> _gunKicks = new();
	private readonly Dictionary<long, SlideCycleState> _slideCycles = new();
	private readonly List<long> _keys = new();

	private float _camPitchRemaining;
	private float _camYawRemaining;
	private float _camKickTimeLeft;
	private float _camRollPeak;
	private float _camRollElapsed;
	private bool _camRollActive;

	/// <summary>Triggers physical weapon kickback, slide blowback, and (for the local shooter) camera recoil.</summary>
	public static void TriggerKick(SecurityPistol pistol, Human shooter, float bloom01, bool lockSlideOpen = false) {
		if (GameManager.IsBatchMode || !pistol.IsAlive()) {
			return;
		}

		PistolRecoilDriver driver = Host.GetOrCreate();
		if (driver == null) {
			return;
		}

		float gravityBoost = ResolveGravityRecoilBoost(shooter);
		float strength = Mathf.Clamp(1f + bloom01 * 0.45f, 1f, 1.55f) * gravityBoost;
		driver.EnqueueGunKick(pistol, strength);
		driver.EnqueueSlideCycle(pistol, lockSlideOpen, overwriteActive: true);

		if (shooter.IsAlive() && shooter == Human.LocalHuman) {
			driver.EnqueueCameraKick(strength);
		}
	}

	/// <summary>
	/// Triggers or updates a <c>Slide</c> blowback cycle without camera kick (used for multiplayer
	/// synced shots and updating the lock-open flag after server confirmation).
	/// </summary>
	public static void TriggerSlideCycle(SecurityPistol pistol, bool lockOpen) {
		if (GameManager.IsBatchMode || !pistol.IsAlive()) {
			return;
		}

		PistolRecoilDriver driver = Host.GetOrCreate();
		driver?.EnqueueSlideCycle(pistol, lockOpen, overwriteActive: false);
	}

	/// <summary>Immediately positions <paramref name="pistol"/>'s <c>Slide</c> at its resting closed or locked-open offset.</summary>
	public static void ApplySlideRestingState(SecurityPistol pistol, bool lockedOpen) {
		if (GameManager.IsBatchMode || !pistol.IsAlive()) {
			return;
		}

		PistolRecoilDriver driver = Host.Instance;
		if (driver != null) {
			if (lockedOpen && driver._slideCycles.TryGetValue(pistol.ReferenceId, out SlideCycleState active)) {
				active.LockOpen = true;
				driver._slideCycles[pistol.ReferenceId] = active;
				return;
			}
			driver._slideCycles.Remove(pistol.ReferenceId);
		}

		ApplySlideOffset(pistol, lockedOpen ? SlideOpenOffsetX : 0f);
	}

	/// <summary>Applies realistic handgun dispersion scaled by rapid-fire recoil bloom and Zero-G instability.</summary>
	public static Vector3 ApplySpread(Vector3 direction, Human shooter, float bloom01) {
		float maxDeg = 0.8f + Mathf.Clamp01(bloom01) * 6.2f;
		if (shooter.IsAlive() && (!shooter.GravityEnabled || shooter.GForce < 0.1f)) {
			maxDeg += 2.2f;
		}

		float yaw = (float)(Rng.NextDouble() * 2.0 - 1.0) * maxDeg;
		float pitch = (float)(Rng.NextDouble() * 2.0 - 1.0) * maxDeg;
		return (Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, Vector3.right) * direction).normalized;
	}

	/// <summary>Clears all active recoil and slide animations and destroys the singleton host.</summary>
	public static void Reset() => Host.Destroy();

	/// <summary>Applies camera recoil, weapon kickback, and slide blowback after character and camera updates.</summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode) {
			return;
		}

		float dt = Time.deltaTime;
		TickCameraKick(dt);
		TickGunKicks();
		TickSlideCycles();
	}

	/// <summary>Clears active recoil tables when the singleton driver is destroyed.</summary>
	private void OnDestroy() {
		_gunKicks.Clear();
		_slideCycles.Clear();
		Host.NotifyDestroyed(this);
	}

	/// <summary>Starts or restarts a physical weapon kickback envelope while preserving its resting hand offset.</summary>
	private void EnqueueGunKick(SecurityPistol pistol, float strength) {
		long id = pistol.ReferenceId;
		Vector3 basePos;
		Quaternion baseRot;
		if (_gunKicks.TryGetValue(id, out GunKickState existing)) {
			basePos = existing.BaseLocalPos;
			baseRot = existing.BaseLocalRot;
		} else {
			basePos = pistol.ThingTransformLocalPosition;
			baseRot = Quaternion.Euler(pistol.ThingTransformLocalRotationEuler);
		}

		_gunKicks[id] = new GunKickState {
			Pistol = pistol,
			BaseLocalPos = basePos,
			BaseLocalRot = baseRot,
			StartTime = Time.time,
			Strength = strength
		};
	}

	/// <summary>Starts a slide blowback cycle or updates the lock-open flag on an already-cycling slide.</summary>
	private void EnqueueSlideCycle(SecurityPistol pistol, bool lockOpen, bool overwriteActive) {
		long id = pistol.ReferenceId;
		if (!overwriteActive && _slideCycles.TryGetValue(id, out SlideCycleState existing)) {
			existing.LockOpen = existing.LockOpen || lockOpen;
			_slideCycles[id] = existing;
			return;
		}

		_slideCycles[id] = new SlideCycleState {
			Pistol = pistol,
			StartTime = Time.time,
			LockOpen = lockOpen
		};
	}

	/// <summary>Accumulates vertical pitch kick, horizontal yaw jitter, and roll jolt for the local camera.</summary>
	private void EnqueueCameraKick(float strength) {
		float pitchKick = (4.8f + (float)Rng.NextDouble() * 1.8f) * strength;
		float yawKick = (float)(Rng.NextDouble() * 2.0 - 1.0) * 2.4f * strength;
		_camPitchRemaining += pitchKick;
		_camYawRemaining += yawKick;
		_camKickTimeLeft = CameraKickDuration;

		float rollSign = Rng.NextDouble() < 0.5 ? -1f : 1f;
		_camRollPeak = rollSign * (2.2f + (float)Rng.NextDouble() * 1.2f) * strength;
		_camRollElapsed = 0f;
		_camRollActive = true;
	}

	/// <summary>Applies remaining pitch, yaw, and decaying roll impulse to the local <see cref="CameraController"/>.</summary>
	private void TickCameraKick(float dt) {
		CameraController cam = CameraController.Instance;
		if (cam == null) {
			_camKickTimeLeft = 0f;
			_camRollActive = false;
			return;
		}

		if (_camKickTimeLeft > 0f) {
			float frac = Mathf.Clamp01(dt / Mathf.Max(0.001f, _camKickTimeLeft));
			float dPitch = _camPitchRemaining * frac;
			float dYaw = _camYawRemaining * frac;
			_camPitchRemaining -= dPitch;
			_camYawRemaining -= dYaw;
			_camKickTimeLeft = Mathf.Max(0f, _camKickTimeLeft - dt);

			cam.RotationX = Mathf.Clamp(cam.RotationX + dPitch, cam.CameraTiltMinimum, cam.CameraTiltMaximum);
			cam.RotationY += dYaw;
		}

		if (_camRollActive && cam.MainCameraTransform != null) {
			_camRollElapsed += dt;
			if (_camRollElapsed >= CameraRollDuration) {
				_camRollActive = false;
			} else {
				float t = _camRollElapsed / CameraRollDuration;
				float decay = (1f - t) * (1f - t);
				cam.MainCameraTransform.localRotation *= Quaternion.Euler(0f, 0f, _camRollPeak * decay);
			}
		}
	}

	/// <summary>Advances all active held-pistol recoil kick animations.</summary>
	private void TickGunKicks() {
		if (_gunKicks.Count == 0) {
			return;
		}

		_keys.Clear();
		foreach (long id in _gunKicks.Keys) {
			_keys.Add(id);
		}

		float now = Time.time;
		for (int i = 0; i < _keys.Count; i++) {
			TickSingleGunKick(_keys[i], now);
		}
	}

	/// <summary>Evaluates and applies one pistol's recoil climb and recovery offset, restoring its base pose when done.</summary>
	private void TickSingleGunKick(long id, float now) {
		if (!_gunKicks.TryGetValue(id, out GunKickState state)) {
			return;
		}
		SecurityPistol pistol = state.Pistol;
		if (!pistol.IsAlive() || pistol.ParentSlot == null || !pistol.ParentSlot.IsHandSlot) {
			_gunKicks.Remove(id);
			return;
		}

		float progress = (now - state.StartTime) / GunKickDuration;
		if (progress >= 1f) {
			pistol.ThingTransformLocalPosition = state.BaseLocalPos;
			pistol.ThingTransformLocalRotationEuler = state.BaseLocalRot.eulerAngles;
			_gunKicks.Remove(id);
			return;
		}

		float kick = ComputeKickEnvelope(progress) * state.Strength;
		// Snap barrel sharply up (+Z pitch) and back toward the shooter (+X in pistol local space).
		Vector3 localKick = new(0.045f * kick, 0.012f * kick, 0f);
		Quaternion climb = Quaternion.Euler(0f, 0f, -24f * kick);
		pistol.ThingTransformLocalPosition = state.BaseLocalPos + state.BaseLocalRot * localKick;
		pistol.ThingTransformLocalRotationEuler = (state.BaseLocalRot * climb).eulerAngles;
	}

	/// <summary>Advances all active pistol slide blowback animations.</summary>
	private void TickSlideCycles() {
		if (_slideCycles.Count == 0) {
			return;
		}

		_keys.Clear();
		foreach (long id in _slideCycles.Keys) {
			_keys.Add(id);
		}

		float now = Time.time;
		for (int i = 0; i < _keys.Count; i++) {
			TickSingleSlideCycle(_keys[i], now);
		}
	}

	/// <summary>Evaluates one pistol's slide travel and settles it closed or locked open upon completion.</summary>
	private void TickSingleSlideCycle(long id, float now) {
		if (!_slideCycles.TryGetValue(id, out SlideCycleState state)) {
			return;
		}
		SecurityPistol pistol = state.Pistol;
		if (!pistol.IsAlive()) {
			_slideCycles.Remove(id);
			return;
		}

		bool lockOpen = state.LockOpen || pistol.IsSlideLockedOpen;
		float progress = (now - state.StartTime) / SlideCycleDuration;
		if (progress >= 1f) {
			ApplySlideOffset(pistol, lockOpen ? SlideOpenOffsetX : 0f);
			_slideCycles.Remove(id);
			return;
		}

		float openFraction = ComputeSlideEnvelope(progress, lockOpen);
		ApplySlideOffset(pistol, SlideOpenOffsetX * openFraction);
	}

	/// <summary>Applies a local rearward X displacement to <paramref name="pistol"/>'s movable slide transform.</summary>
	private static void ApplySlideOffset(SecurityPistol pistol, float offsetX) {
		Transform slide = pistol.SlideTransform;
		if (slide != null) {
			slide.localPosition = new Vector3(offsetX, 0f, 0f);
		}
	}

	/// <summary>Computes the sharp-rise, quadratic-recovery kickback envelope in <c>[0, 1]</c>.</summary>
	private static float ComputeKickEnvelope(float progress) {
		if (progress < GunSnapEnd) {
			float t = progress / GunSnapEnd;
			return 1f - (1f - t) * (1f - t);
		}
		float rec = (progress - GunSnapEnd) / (1f - GunSnapEnd);
		return (1f - rec) * (1f - rec);
	}

	/// <summary>Computes the rearward slide displacement fraction in <c>[0, 1]</c>, holding open when empty.</summary>
	private static float ComputeSlideEnvelope(float progress, bool lockOpen) {
		if (progress < SlideSnapFraction) {
			float t = progress / SlideSnapFraction;
			return 1f - (1f - t) * (1f - t);
		}
		if (lockOpen || progress < SlideHoldFraction) {
			return 1f;
		}
		float rec = (progress - SlideHoldFraction) / (1f - SlideHoldFraction);
		return 1f - rec * rec;
	}

	/// <summary>Scales recoil intensity upward when firing airborne, in low gravity, or in Zero-G.</summary>
	private static float ResolveGravityRecoilBoost(Human shooter) {
		if (!shooter.IsAlive()) {
			return 1f;
		}
		if (!shooter.GravityEnabled || shooter.GForce < 0.05f) {
			return 1.35f;
		}
		return !shooter.Grounded || shooter.GForce < 0.5f ? 1.15f : 1f;
	}
}
