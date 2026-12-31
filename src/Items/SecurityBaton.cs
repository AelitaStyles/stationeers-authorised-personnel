// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Restraints;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Unpowered non-lethal security baton that fits in toolbelt slots.
/// Deals high <see cref="DamageUpdateType.Stun"/> to incapacitate a target in 3 strikes
/// alongside light <see cref="DamageUpdateType.Brute"/> trauma (only lethal under sustained beating).
/// </summary>
public class SecurityBaton : ManualTool {
	/// <summary>Stun trauma applied per strike (~3 hits to incapacitate).</summary>
	public const float StrikeStunDamage = 38f;

	/// <summary>Light blunt trauma applied per strike (non-lethal unless repeated).</summary>
	public const float StrikeBruteDamage = 7f;

	/// <summary>Minimum interval in seconds between consecutive strikes.</summary>
	public const float SwingCooldownSeconds = 0.65f;

	/// <summary>Maximum melee reach in metres for primary-use baton swings.</summary>
	public const float SwingRangeMeters = 2.0f;

	private const float SwingSphereRadiusMeters = 0.18f;

	private float _nextSwingTime;

	/// <inheritdoc />
	public override int EquipSoundHash => Crowbar.EquipCrowbarHash;

	/// <inheritdoc />
	public override int UnEquipSoundHash => Crowbar.UnEquipCrowbarHash;

	/// <summary>Whether this baton is currently recovering from a recent strike.</summary>
	public bool IsOnCooldown => Time.time < _nextSwingTime;

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
	}

	/// <inheritdoc />
	public override void SetHandPosition(bool leftHand) {
		base.SetHandPosition(leftHand);
		// ItemCrowbar's straight shaft sits ~3.5 cm behind origin (+X); tuck our centred grip back into the palm under the crossguard.
		Quaternion baseRot = Quaternion.Euler(ThingTransformLocalRotationEuler);
		float palmSign = leftHand ? -1f : 1f;
		ThingTransformLocalPosition += baseRot * new Vector3(0.034f, -0.024f, 0.015f * palmSign);
	}

	/// <inheritdoc />
	public override void OnUsePrimary(Vector3 targetLocation, Quaternion targetRotation, ulong steamId, bool authoringMode) {
		base.OnUsePrimary(targetLocation, targetRotation, steamId, authoringMode);
		Human holder = RootParentHuman;
		if (IsOnCooldown || HandcuffManager.IsCuffed(holder)) {
			return;
		}

		_nextSwingTime = Time.time + SwingCooldownSeconds;
		TriggerSwingAnimation(holder);
		TryHitAlongSwingArc(holder, targetLocation);
	}

	/// <summary>Applies a non-lethal baton strike to <paramref name="target"/> and starts the swing cooldown.</summary>
	public void ExecuteStrike(Human target) {
		Human holder = RootParentHuman;
		if (HandcuffManager.IsCuffed(holder)) {
			return;
		}
		_nextSwingTime = Time.time + SwingCooldownSeconds;
		TriggerSwingAnimation(holder);
		if (!target.IsAlive()
			|| !AreaClaimRegistry.CanUseWeaponAt(target.Position, holder)
			|| (holder.IsAlive() && !AreaClaimRegistry.CanUseWeaponAt(holder.Position, holder))) {
			return;
		}

		if (GameManager.RunSimulation) {
			target.DamageState.Damage(ChangeDamageType.Increment, StrikeStunDamage, DamageUpdateType.Stun);
			target.DamageState.Damage(ChangeDamageType.Increment, StrikeBruteDamage, DamageUpdateType.Brute);
		}

		SecurityBatonAudio.PlayImpactFallback(target);
	}

	/// <summary>Starts the third-person and first-person baton swing IK animation on the holding arm.</summary>
	private void TriggerSwingAnimation(Human holder) {
		if (!holder.IsAlive()) {
			return;
		}
		bool isLeft = ParentSlot != null && ParentSlot == holder.LeftHandSlot;
		SecurityBatonSwingDriver.TriggerSwing(holder, isLeft);
	}

	/// <summary>Sphere-casts along the holder's aim arc to strike another <see cref="Human"/> or play a surface thud.</summary>
	private void TryHitAlongSwingArc(Human holder, Vector3 targetLocation) {
		if (!holder.IsAlive()) {
			return;
		}
		Vector3 origin = holder.HeadBone != null ? holder.HeadBone.position : holder.Position + Vector3.up * 1.55f;
		Vector3 dir = WeaponEnvironmentHelper.ResolveAimDirection(this, origin, targetLocation);
		if (!Physics.SphereCast(origin, SwingSphereRadiusMeters, dir, out RaycastHit hit, SwingRangeMeters, ~0, QueryTriggerInteraction.Ignore)) {
			return;
		}

		Human hitHuman = hit.collider != null ? hit.collider.GetComponentInParent<Human>() : null;
		if (hitHuman.IsAlive() && hitHuman != holder) {
			if (!AreaClaimRegistry.CanUseWeaponAt(hitHuman.Position, holder)
				|| !AreaClaimRegistry.CanUseWeaponAt(holder.Position, holder)) {
				return;
			}
			if (GameManager.RunSimulation) {
				ExecuteStrike(hitHuman);
			} else if (NetworkManager.IsClient) {
				BatonNetwork.SendStrikeRequest(this, hitHuman);
				SecurityBatonAudio.PlayImpactFallback(hitHuman);
			}
			return;
		}

		if (hitHuman != holder) {
			SecurityBatonAudio.PlaySurfaceHit(hit.point);
		}
	}
}
