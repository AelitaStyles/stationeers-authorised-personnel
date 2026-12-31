// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Prefabs;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Restraints;

/// <summary>
/// Late-execution driver posing both arms of every cuffed <see cref="Human"/>, updating wrist
/// cuff visuals, and handling the local player's Space-hold slip-out interaction once unlocked.
/// </summary>
[DefaultExecutionOrder(10000)]
internal sealed class HandcuffIkDriver : MonoBehaviour {
	private static readonly SingletonHost<HandcuffIkDriver> Host = new("AuthorisedPersonnel_HandcuffIkDriver");

	private readonly List<long> _cuffedIds = new();
	private readonly HandcuffVisualPool _visuals = new();
	private readonly ScreenHudPrompt _prompt = new("AuthorisedPersonnel_SlipPromptCanvas");

	private float _slipHoldElapsed;

	/// <summary>Creates the singleton driver host if not already active (no-op on headless servers).</summary>
	public static void EnsureAttached() {
		if (!GameManager.IsBatchMode) {
			Host.GetOrCreate();
		}
	}

	/// <summary>Destroys all visual cuff instances, prompt UI, and the singleton host.</summary>
	public static void Reset() => Host.Destroy();

	private void Update() {
		if (!GameManager.IsBatchMode) {
			TickLocalSlipEscape();
		}
	}

	private void LateUpdate() {
		if (GameManager.IsBatchMode) {
			return;
		}
		HandcuffManager.CopyCuffedIds(_cuffedIds);
		_visuals.PruneStale();

		for (int i = 0; i < _cuffedIds.Count; i++) {
			long id = _cuffedIds[i];
			if (ThingLifetime.TryFindAlive(id, out Human human) && !human.IsDead) {
				Animator anim = human.Animator;
				if (anim != null) {
					HandcuffArmPoser.Apply(human, anim, out Vector3 centre, out Vector3 right, out Vector3 up);
					_visuals.UpdatePose(id, human, anim, centre, right, -up);
				}
			} else {
				_visuals.Hide(id);
			}
		}
	}

	private void OnDestroy() {
		_visuals.Clear();
		_prompt.Destroy();
		Host.NotifyDestroyed(this);
	}

	private void TickLocalSlipEscape() {
		Human local = Human.LocalHuman;
		if (!HandcuffManager.CanSlipFree(local)) {
			_slipHoldElapsed = 0f;
			_prompt.Hide();
			return;
		}

		if (KeyManager.InputState != KeyInputState.Typing && Input.GetKey(KeyCode.Space)) {
			_slipHoldElapsed += Time.unscaledDeltaTime;
			int pct = Mathf.Clamp(Mathf.RoundToInt((_slipHoldElapsed / HandcuffManager.SlipHoldDurationSeconds) * 100f), 0, 100);
			_prompt.Show($"Slipping cuffs... {pct}%");
			if (_slipHoldElapsed >= HandcuffManager.SlipHoldDurationSeconds) {
				_slipHoldElapsed = 0f;
				_prompt.Hide();
				HandcuffJumpGuard.SuppressUntilSpaceReleased();
				HandcuffManager.RequestSlipFree(local);
			}
		} else {
			_slipHoldElapsed = 0f;
			_prompt.Show("Hold Space to slip cuffs");
		}
	}
}

/// <summary>
/// Tracks local jump suppression while handcuffed and until the Space/Ascend key held to slip
/// cuffs is released, preventing an unintended hop on the frame cuffs come off.
/// </summary>
internal static class HandcuffJumpGuard {
	private static bool _suppressUntilSpaceReleased;

	public static void SuppressUntilSpaceReleased() => _suppressUntilSpaceReleased = true;

	public static void Reset() => _suppressUntilSpaceReleased = false;

	public static bool ShouldAllowJump(MovementController controller) {
		if (controller == null) {
			return true;
		}
		if (HandcuffManager.HasAnyCuffed && HandcuffManager.IsCuffed(controller.parentEntity)) {
			return false;
		}
		if (_suppressUntilSpaceReleased && controller.parentEntity == Human.LocalHuman) {
			if (Input.GetKey(KeyCode.Space) || KeyManager.GetButton(KeyMap.Ascend)) {
				return false;
			}
			_suppressUntilSpaceReleased = false;
		}
		return true;
	}
}

/// <summary>
/// Solves rear-back (bare-backed) or low front-waist (dorsal pack equipped) arm IK, parallel
/// non-crossing wrist alignment, and relaxed half-fist finger posture for a cuffed <see cref="Human"/>.
/// </summary>
internal static class HandcuffArmPoser {
	// Matches WornCuffScale.x (0.68) * unscaled ring centre (0.09084 m) = 0.0618 m at 8 mm above the wrist.
	private const float HalfWristSpacing = 0.0593f;
	private const float MaxArmReachRatio = 0.90f;

	public static void Apply(
		Human human,
		Animator anim,
		out Vector3 cuffCentre,
		out Vector3 right,
		out Vector3 up
	) {
		ResolveBodyFrame(human, anim, out Vector3 pelvisAnchor, out Vector3 forward, out right, out up);
		bool frontWaist = HasDorsalPack(human);

		Vector3 rawCentre = frontWaist
			? pelvisAnchor + forward * 0.21f - up * 0.045f
			: pelvisAnchor - forward * 0.19f + up * 0.025f;

		// Clamp centre strictly on the sagittal midline plane so left/right wrist spacing stays locked
		// to the exact cuff ring centre spacing rather than widening toward the shoulders.
		cuffCentre = ClampMidlineCentreReach(anim, rawCentre, right);
		Vector3 leftWrist = cuffCentre - right * HalfWristSpacing;
		Vector3 rightWrist = cuffCentre + right * HalfWristSpacing;

		Vector3 leftElbowHint = frontWaist
			? (-right * 0.78f - forward * 0.55f - up * 0.18f).normalized
			: (-forward * 0.72f - right * 0.65f + up * 0.10f).normalized;
		Vector3 rightElbowHint = frontWaist
			? (right * 0.78f - forward * 0.55f - up * 0.18f).normalized
			: (-forward * 0.72f + right * 0.65f + up * 0.10f).normalized;

		Vector3 leftPalmOut = frontWaist
			? (right * 0.85f - forward * 0.52f).normalized
			: (right * 0.86f - forward * 0.51f).normalized;
		Vector3 rightPalmOut = frontWaist
			? (-right * 0.85f - forward * 0.52f).normalized
			: (-right * 0.86f - forward * 0.51f).normalized;

		SolveCuffedArm(human, anim, isLeftHand: true, leftWrist, leftElbowHint, leftPalmOut, right, up);
		SolveCuffedArm(human, anim, isLeftHand: false, rightWrist, rightElbowHint, rightPalmOut, right, up);
	}

	private static bool HasDorsalPack(Human human) {
		if (human.BackpackSlot?.Get() != null) {
			return true;
		}
		if (human.SuitSlot?.Get() is SuitBase suit && suit.BackSlot?.Get() != null) {
			return true;
		}
		return human.TryGetJetpack(out Jetpack jetpack) && jetpack != null;
	}

	private static void ResolveBodyFrame(
		Human human,
		Animator anim,
		out Vector3 pelvisAnchor,
		out Vector3 forward,
		out Vector3 right,
		out Vector3 up
	) {
		Transform pelvis = anim.GetBoneTransform(HumanBodyBones.Hips)
			?? anim.GetBoneTransform(HumanBodyBones.Spine)
			?? anim.GetBoneTransform(HumanBodyBones.Chest)
			?? human.transform;

		up = Vector3.up;
		forward = Vector3.ProjectOnPlane(human.EntityRotation * Vector3.forward, up);
		if (forward.sqrMagnitude < 0.001f) {
			forward = Vector3.ProjectOnPlane(pelvis.forward, up);
		}
		if (forward.sqrMagnitude < 0.001f) {
			forward = Vector3.forward;
		}
		forward.Normalize();
		right = Vector3.Cross(up, forward).normalized;
		pelvisAnchor = pelvis.position;
	}

	private static Vector3 ClampMidlineCentreReach(Animator anim, Vector3 rawCentre, Vector3 right) {
		Transform lUpper = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
		Transform lLower = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
		Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
		Transform rUpper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
		if (lUpper == null || lLower == null || lHand == null || rUpper == null) {
			return rawCentre;
		}

		float armReach = Vector3.Distance(lUpper.position, lLower.position) + Vector3.Distance(lLower.position, lHand.position);
		if (armReach < 0.1f) {
			return rawCentre;
		}

		Vector3 shouldersMid = (lUpper.position + rUpper.position) * 0.5f;
		float shoulderHalfSpan = Vector3.Distance(lUpper.position, rUpper.position) * 0.5f;
		float lateralBridge = Mathf.Max(0f, shoulderHalfSpan - HalfWristSpacing);
		float maxArmDist = armReach * MaxArmReachRatio;
		float maxSagittalSq = Mathf.Max(0.01f, maxArmDist * maxArmDist - lateralBridge * lateralBridge);

		Vector3 sagittalOffset = Vector3.ProjectOnPlane(rawCentre - shouldersMid, right);
		if (sagittalOffset.sqrMagnitude <= maxSagittalSq) {
			return shouldersMid + sagittalOffset;
		}
		return shouldersMid + sagittalOffset.normalized * Mathf.Sqrt(maxSagittalSq);
	}

	private static void SolveCuffedArm(
		Human human,
		Animator anim,
		bool isLeftHand,
		Vector3 targetWristPos,
		Vector3 elbowHint,
		Vector3 desiredPalmOut,
		Vector3 bodyRight,
		Vector3 bodyUp
	) {
		Transform upperArm = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
		Transform lowerArm = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
		Transform hand = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
		if (upperArm == null || lowerArm == null || hand == null) {
			return;
		}

		bool hasHandFrame = HandBoneFrameHelper.TryCaptureFrameToBone(anim, lowerArm, hand, isLeftHand, out Quaternion frameToBone);
		Quaternion? approxWristRot = null;
		if (hasHandFrame) {
			Vector3 approxDir = HandBoneFrameHelper.ComputeParallelHandDirection(
				(targetWristPos - upperArm.position).normalized,
				isLeftHand,
				bodyRight,
				bodyUp
			);
			approxWristRot = HandBoneFrameHelper.BuildHandWorldRotation(approxDir, desiredPalmOut, frameToBone, out _);
		}

		if (!HandheldInspectIk.SolveArmToPoint(human, isLeftHand, targetWristPos, elbowHint, approxWristRot)) {
			return;
		}

		if (!hasHandFrame) {
			return;
		}

		Vector3 solvedForearmDir = hand.position - lowerArm.position;
		if (solvedForearmDir.sqrMagnitude <= 0.0001f) {
			return;
		}

		Vector3 handDir = HandBoneFrameHelper.ComputeParallelHandDirection(
			solvedForearmDir.normalized,
			isLeftHand,
			bodyRight,
			bodyUp
		);
		hand.rotation = HandBoneFrameHelper.BuildHandWorldRotation(handDir, desiredPalmOut, frameToBone, out Vector3 resolvedPalmOut);

		Slot handSlot = isLeftHand ? human.LeftHandSlot : human.RightHandSlot;
		if (handSlot?.Get() == null) {
			HandFingerRelaxer.ApplyRelaxedCurl(anim, isLeftHand, handDir, resolvedPalmOut);
		}
	}
}

/// <summary>
/// Captures a humanoid hand bone's anatomical basis (wrist-to-knuckles forward and palm normal)
/// from its child finger joints so IK wrist rotations align cleanly below the rigid cuffs
/// without crossing across the midline.
/// </summary>
internal static class HandBoneFrameHelper {
	public static bool TryCaptureFrameToBone(
		Animator anim,
		Transform lowerArm,
		Transform hand,
		bool isLeftHand,
		out Quaternion frameToBone
	) {
		frameToBone = Quaternion.identity;
		Transform middleProx = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal)
			?? anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);

		Vector3 handDir = middleProx != null ? middleProx.position - hand.position : hand.position - lowerArm.position;
		if (handDir.sqrMagnitude < 0.00001f) {
			return false;
		}
		handDir.Normalize();

		Transform indexProx = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
		Transform littleProx = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);

		Vector3 rawPalm;
		if (indexProx != null && littleProx != null) {
			Vector3 indexToLittle = littleProx.position - indexProx.position;
			Vector3 cross = Vector3.Cross(handDir, indexToLittle);
			rawPalm = isLeftHand ? cross : -cross;
		} else {
			rawPalm = hand.up;
		}

		Vector3 palmOut = Vector3.ProjectOnPlane(rawPalm, handDir);
		if (palmOut.sqrMagnitude < 0.00001f) {
			return false;
		}

		Quaternion anatomicalFrame = Quaternion.LookRotation(handDir, palmOut.normalized);
		frameToBone = Quaternion.Inverse(anatomicalFrame) * hand.rotation;
		return true;
	}

	/// <summary>
	/// Preserves the forearm's sagittal pitch while removing its inward lateral slant so the two
	/// cuffed hands hang parallel side-by-side under gravity instead of crossing through each other.
	/// </summary>
	public static Vector3 ComputeParallelHandDirection(
		Vector3 forearmDir,
		bool isLeftHand,
		Vector3 bodyRight,
		Vector3 bodyUp
	) {
		float side = isLeftHand ? -1f : 1f;
		Vector3 sagittal = Vector3.ProjectOnPlane(forearmDir, bodyRight);
		if (sagittal.sqrMagnitude < 0.0001f) {
			sagittal = -bodyUp;
		} else {
			sagittal.Normalize();
		}

		Vector3 gravityRelaxed = Vector3.Slerp(sagittal, -bodyUp, 0.45f);
		return (gravityRelaxed + bodyRight * (0.06f * side)).normalized;
	}

	public static Quaternion BuildHandWorldRotation(
		Vector3 desiredHandDir,
		Vector3 desiredPalmOut,
		Quaternion frameToBone,
		out Vector3 resolvedPalmOut
	) {
		Vector3 palmOrtho = Vector3.ProjectOnPlane(desiredPalmOut, desiredHandDir);
		if (palmOrtho.sqrMagnitude < 0.0001f) {
			Vector3 fallback = Mathf.Abs(Vector3.Dot(desiredHandDir, Vector3.up)) < 0.9f ? Vector3.up : Vector3.forward;
			palmOrtho = Vector3.ProjectOnPlane(fallback, desiredHandDir);
		}
		resolvedPalmOut = palmOrtho.normalized;
		return Quaternion.LookRotation(desiredHandDir, resolvedPalmOut) * frameToBone;
	}
}

/// <summary>
/// Curls empty handcuffed fingers into a compact, relaxed resting half-fist and tucks splayed
/// thumbs alongside the index fingers so long uncurled idle fingers do not dangle below the cuffs.
/// </summary>
internal static class HandFingerRelaxer {
	private static readonly HumanBodyBones[] LeftFingers = {
		HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
		HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
		HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
		HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal
	};

	private static readonly HumanBodyBones[] RightFingers = {
		HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
		HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
		HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
		HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal
	};

	public static void ApplyRelaxedCurl(Animator anim, bool isLeftHand, Vector3 handDir, Vector3 palmOut) {
		Vector3 curlAxis = Vector3.Cross(handDir, palmOut);
		if (curlAxis.sqrMagnitude < 0.0001f) {
			return;
		}
		curlAxis.Normalize();

		Vector3 thumbToLittle = ((isLeftHand ? 1f : -1f) * Vector3.Cross(palmOut, handDir)).normalized;
		HumanBodyBones[] table = isLeftHand ? LeftFingers : RightFingers;

		for (int f = 0; f < 4; f++) {
			int baseIdx = f * 3;
			float cascadeDeg = f * 4.5f;
			float fan = (f - 1.5f) * 0.025f;
			Vector3 baseDir = (handDir + thumbToLittle * fan).normalized;

			CurlFingerChain(
				anim.GetBoneTransform(table[baseIdx]),
				anim.GetBoneTransform(table[baseIdx + 1]),
				anim.GetBoneTransform(table[baseIdx + 2]),
				baseDir,
				curlAxis,
				mcpDeg: 38f + cascadeDeg,
				pipTotalDeg: 100f + cascadeDeg * 1.4f,
				dipTotalDeg: 142f + cascadeDeg * 1.4f
			);
		}

		RelaxThumb(anim, isLeftHand, handDir, palmOut, thumbToLittle);
	}

	private static void CurlFingerChain(
		Transform prox,
		Transform inter,
		Transform dist,
		Vector3 baseDir,
		Vector3 curlAxis,
		float mcpDeg,
		float pipTotalDeg,
		float dipTotalDeg
	) {
		if (prox == null || inter == null) {
			return;
		}

		Vector3 proxTarget = Quaternion.AngleAxis(mcpDeg, curlAxis) * baseDir;
		AlignSegment(prox, inter, proxTarget);

		if (dist == null) {
			return;
		}

		Vector3 interTarget = Quaternion.AngleAxis(pipTotalDeg, curlAxis) * baseDir;
		AlignSegment(inter, dist, interTarget);

		Vector3 distTarget = Quaternion.AngleAxis(dipTotalDeg, curlAxis) * baseDir;
		dist.rotation = Quaternion.FromToRotation(interTarget, distTarget) * dist.rotation;
	}

	private static void RelaxThumb(
		Animator anim,
		bool isLeftHand,
		Vector3 handDir,
		Vector3 palmOut,
		Vector3 thumbToLittle
	) {
		Transform prox = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
		Transform inter = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate);
		Transform dist = anim.GetBoneTransform(isLeftHand ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal);
		if (prox == null || inter == null) {
			return;
		}

		Vector3 proxTarget = (handDir * 0.84f + palmOut * 0.42f + thumbToLittle * 0.22f).normalized;
		AlignSegment(prox, inter, proxTarget);

		if (dist == null) {
			return;
		}

		Vector3 interTarget = (handDir * 0.62f + palmOut * 0.56f + thumbToLittle * 0.54f).normalized;
		AlignSegment(inter, dist, interTarget);

		Vector3 distTarget = (handDir * 0.42f + palmOut * 0.60f + thumbToLittle * 0.68f).normalized;
		dist.rotation = Quaternion.FromToRotation(interTarget, distTarget) * dist.rotation;
	}

	private static void AlignSegment(Transform bone, Transform childBone, Vector3 targetDir) {
		Vector3 curDir = childBone.position - bone.position;
		if (curDir.sqrMagnitude > 0.000001f) {
			bone.rotation = Quaternion.FromToRotation(curDir.normalized, targetDir) * bone.rotation;
		}
	}
}

/// <summary>Manages pooled visual <c>Handcuffs</c> meshes placed around cuffed players' wrists.</summary>
internal sealed class HandcuffVisualPool {
	private const float CuffWristUpForearmOffset = 0.008f;
	private static readonly Vector3 WornCuffScale = new(0.68f, 0.85f, 0.68f);

	private readonly Dictionary<long, GameObject> _visuals = new();
	private readonly List<long> _staleIds = new();

	/// <summary>Positions and aligns the cuff mesh for <paramref name="id"/> around the solved forearms.</summary>
	public void UpdatePose(
		long id,
		Human human,
		Animator anim,
		Vector3 fallbackCentre,
		Vector3 fallbackRight,
		Vector3 fallbackBoreDir
	) {
		GameObject visual = GetOrCreate(id);
		if (visual == null) {
			return;
		}

		Transform lh = anim.GetBoneTransform(HumanBodyBones.LeftHand);
		Transform rh = anim.GetBoneTransform(HumanBodyBones.RightHand);
		Transform le = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
		Transform re = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);

		Vector3 leftForearm = ResolveForearmDir(le, lh, fallbackBoreDir);
		Vector3 rightForearm = ResolveForearmDir(re, rh, fallbackBoreDir);

		Vector3 leftCuffPos = lh != null ? lh.position - leftForearm * CuffWristUpForearmOffset : fallbackCentre - fallbackRight * 0.0618f;
		Vector3 rightCuffPos = rh != null ? rh.position - rightForearm * CuffWristUpForearmOffset : fallbackCentre + fallbackRight * 0.0618f;

		Vector3 pos = (leftCuffPos + rightCuffPos) * 0.5f;
		Vector3 wristAxis = (rightCuffPos - leftCuffPos).sqrMagnitude > 0.0001f
			? (rightCuffPos - leftCuffPos).normalized
			: fallbackRight;

		Vector3 boreAxis = Vector3.ProjectOnPlane(leftForearm + rightForearm, wristAxis);
		if (boreAxis.sqrMagnitude < 0.0001f) {
			boreAxis = Vector3.ProjectOnPlane(fallbackBoreDir, wristAxis);
		}
		if (boreAxis.sqrMagnitude < 0.0001f) {
			boreAxis = Vector3.down;
		}
		boreAxis.Normalize();

		// Local +X runs left-to-right across the two rings; local +Y is the bore axis along the forearms;
		// therefore local +Z = (+X x +Y) wraps perpendicular across the wrist thickness.
		Vector3 zAxis = Vector3.Cross(wristAxis, boreAxis);
		if (zAxis.sqrMagnitude < 0.0001f) {
			zAxis = Vector3.forward;
		}

		int targetLayer = ResolveVisualLayer(human, lh);
		if (visual.layer != targetLayer) {
			visual.layer = targetLayer;
		}

		visual.SetActive(true);
		visual.transform.localScale = WornCuffScale;
		visual.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(zAxis.normalized, boreAxis));
	}

	private static Vector3 ResolveForearmDir(Transform lowerArm, Transform hand, Vector3 fallback) {
		if (lowerArm != null && hand != null) {
			Vector3 delta = hand.position - lowerArm.position;
			if (delta.sqrMagnitude > 0.0001f) {
				return delta.normalized;
			}
		}
		return fallback;
	}

	private static int ResolveVisualLayer(Human human, Transform leftHand) {
		Transform handSlotTf = human?.LeftHandSlot?.Location;
		if (handSlotTf != null) {
			return handSlotTf.gameObject.layer;
		}
		return leftHand != null ? leftHand.gameObject.layer : 0;
	}

	/// <summary>Hides the cuff visual for <paramref name="id"/> if currently pooled.</summary>
	public void Hide(long id) {
		if (_visuals.TryGetValue(id, out GameObject existing) && existing != null && existing.activeSelf) {
			existing.SetActive(false);
		}
	}

	/// <summary>Destroys cuff visuals for players who are no longer handcuffed.</summary>
	public void PruneStale() {
		_staleIds.Clear();
		Dictionary<long, GameObject>.KeyCollection.Enumerator e = _visuals.Keys.GetEnumerator();
		while (e.MoveNext()) {
			if (!HandcuffManager.IsCuffed(e.Current)) {
				_staleIds.Add(e.Current);
			}
		}
		for (int i = 0; i < _staleIds.Count; i++) {
			long id = _staleIds[i];
			if (_visuals.TryGetValue(id, out GameObject go) && go != null) {
				Object.Destroy(go);
			}
			_visuals.Remove(id);
		}
	}

	/// <summary>Destroys all pooled cuff visuals.</summary>
	public void Clear() {
		Dictionary<long, GameObject>.ValueCollection.Enumerator e = _visuals.Values.GetEnumerator();
		while (e.MoveNext()) {
			if (e.Current != null) {
				Object.Destroy(e.Current);
			}
		}
		_visuals.Clear();
	}

	private GameObject GetOrCreate(long id) {
		if (_visuals.TryGetValue(id, out GameObject existing) && existing != null) {
			return existing;
		}

		Mesh mesh = EquipmentTextureHelper.LoadMesh("Handcuffs");
		if (mesh == null) {
			return null;
		}

		GameObject go = new($"HandcuffsVisual_{id}");
		go.transform.localScale = WornCuffScale;
		go.AddComponent<MeshFilter>().sharedMesh = mesh;
		MeshRenderer mr = go.AddComponent<MeshRenderer>();
		Material mat = HandcuffsPrefabs.GetOrCreateSteelMaterial();
		if (mat != null) {
			mr.sharedMaterial = mat;
		}
		_visuals[id] = go;
		return go;
	}
}
