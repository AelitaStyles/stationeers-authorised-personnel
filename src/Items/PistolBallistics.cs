// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using AuthorisedPersonnel.Claims;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Authoritative ballistic solver for <see cref="SecurityPistol"/>: multi-bounce metal ricochets,
/// surface/glass/entity damage, atmospheric muzzle and bounce spark ignition, and Zero-G recoil knockback.
/// </summary>
internal static class PistolBallistics {
	private const int MaxRicochets = 5;
	private const float SegmentMaxRange = 45f;
	private const float GrazingDotThreshold = 0.78f;
	private const float MinRicochetEnergy = 0.20f;
	private const float RicochetEnergyRetention = 0.76f;

	private const float HumanBruteDamage = 55f;
	private const float HumanStunDamage = 24f;
	private const float SuitPunctureDamage = 45f;

	private const float GlassSurfaceDamage = 135f;
	private const float PressurisedTargetDamage = 135f;
	private const float SolidSurfaceDamage = 55f;

	private const double MuzzleSparkJoules = 2500.0;
	private const double RicochetSparkJoules = 650.0;
	private const double ImpactSparkJoules = 400.0;

	private static readonly System.Random ScatterRng = new();

	/// <summary>Applies Newton's-third-law recoil impulse to <paramref name="shooter"/>, amplified in Zero-G and low-G.</summary>
	public static void ApplyRecoilKnockback(Human shooter, Vector3 fireDirection) {
		if (!shooter.IsAlive() || shooter.ActiveRigidbody == null) {
			return;
		}

		float kickSpeed;
		if (!shooter.GravityEnabled || shooter.GForce < 0.05f) {
			kickSpeed = 4.8f; // Strong Zero-G drift impulse
		} else if (!shooter.Grounded || shooter.GForce < 0.5f) {
			kickSpeed = 1.9f; // Noticeable lunar/Martian or airborne kick
		} else {
			kickSpeed = 0.65f; // Grounded 1G recoil
		}

		shooter.ActiveRigidbody.AddForce(-fireDirection.normalized * kickSpeed, ForceMode.VelocityChange);
	}

	/// <summary>Simulates a fired round with up to <see cref="MaxRicochets"/> bounces, applying damage and sparks.</summary>
	public static void SimulateShot(
		SecurityPistol pistol,
		Vector3 muzzleOrigin,
		Vector3 initialDir,
		out Vector3[] tracePoints,
		out byte[] impactKinds
	) {
		List<Vector3> points = new(MaxRicochets + 2) { muzzleOrigin };
		List<byte> kinds = new(MaxRicochets + 1);

		// Gunpowder muzzle flash ignites flammable atmospheres at the barrel.
		WeaponEnvironmentHelper.SparkAtmosphereAt(pistol, muzzleOrigin, MuzzleSparkJoules);
		Human shooter = pistol.RootParentHuman;

		Vector3 segOrigin = muzzleOrigin;
		Vector3 segDir = initialDir.normalized;
		float energy = 1f;

		for (int bounce = 0; bounce <= MaxRicochets; bounce++) {
			if (!TryFindHit(pistol, shooter, bounce == 0, segOrigin, segDir, out RaycastHit hit)) {
				points.Add(segOrigin + segDir * SegmentMaxRange);
				kinds.Add((byte)BulletImpactKind.None);
				break;
			}

			points.Add(hit.point);
			bool hitProtected = !AreaClaimRegistry.CanUseWeaponAt(hit.point, shooter);
			if (HandleHumanHit(hit.collider, energy, hitProtected)) {
				kinds.Add((byte)BulletImpactKind.Flesh);
				break;
			}

			Thing hitThing = hit.collider.GetComponentInParent<Thing>();
			bool isGlass = IsGlassSurface(hitThing, hit.collider);
			if (!hitProtected) {
				DamageSurface(hitThing, isGlass, energy);
			}

			bool canRicochet = !isGlass
				&& bounce < MaxRicochets
				&& energy > MinRicochetEnergy
				&& Mathf.Abs(Vector3.Dot(segDir, hit.normal)) < GrazingDotThreshold;

			if (canRicochet) {
				kinds.Add((byte)BulletImpactKind.Ricochet);
				SparkImpact(pistol, in hit, hitProtected, RicochetSparkJoules);
				segDir = ComputeRicochetDirection(segDir, hit.normal);
				segOrigin = hit.point + hit.normal * 0.025f;
				energy *= RicochetEnergyRetention;
				continue;
			}

			kinds.Add((byte)(isGlass ? BulletImpactKind.Glass : BulletImpactKind.Metal));
			if (!isGlass) {
				SparkImpact(pistol, in hit, hitProtected, ImpactSparkJoules);
			}
			break;
		}

		tracePoints = points.ToArray();
		impactKinds = kinds.ToArray();
	}

	/// <summary>Ignites flammable atmospheres at an unprotected ballistic impact point.</summary>
	private static void SparkImpact(SecurityPistol pistol, in RaycastHit hit, bool hitProtected, double joules) {
		if (!hitProtected) {
			WeaponEnvironmentHelper.SparkAtmosphereAt(pistol, hit.point + hit.normal * 0.05f, joules);
		}
	}

	/// <summary>Raycasts a ballistic segment, ignoring triggers, the firing pistol, and optionally the shooter on the initial segment.</summary>
	private static bool TryFindHit(
		SecurityPistol pistol,
		Human shooter,
		bool ignoreShooter,
		Vector3 origin,
		Vector3 dir,
		out RaycastHit bestHit
	) {
		bestHit = default;
		RaycastHit[] hits = Physics.RaycastAll(origin, dir, SegmentMaxRange);
		if (hits == null || hits.Length == 0) {
			return false;
		}

		Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
		for (int i = 0; i < hits.Length; i++) {
			Collider col = hits[i].collider;
			if (col == null || col.isTrigger || col.GetComponentInParent<SecurityPistol>() == pistol) {
				continue;
			}
			if (ignoreShooter && shooter != null && col.GetComponentInParent<Human>() == shooter) {
				continue;
			}
			bestHit = hits[i];
			return true;
		}
		return false;
	}

	/// <summary>Stops the bullet on a living <see cref="Human"/>, applying damage only outside protected claims.</summary>
	private static bool HandleHumanHit(Collider col, float energy, bool hitProtected) =>
		hitProtected
			? col.GetComponentInParent<Human>().IsAlive()
			: TryHitHuman(col, energy);

	/// <summary>
	/// Applies ballistic brute, stun, and suit-puncture damage when <paramref name="col"/> belongs to a live <see cref="Human"/>.
	/// External mods (such as Mayday Medical) soft-patch this method by name using parameters <c>col</c> and <c>energy</c>.
	/// </summary>
	private static bool TryHitHuman(Collider col, float energy) {
		Human human = col.GetComponentInParent<Human>();
		if (!human.IsAlive()) {
			return false;
		}
		human.DamageState.Damage(ChangeDamageType.Increment, HumanBruteDamage * energy, DamageUpdateType.Brute);
		human.DamageState.Damage(ChangeDamageType.Increment, HumanStunDamage * energy, DamageUpdateType.Stun);
		PuncturePressureGear(human, energy);
		return true;
	}

	/// <summary>Applies kinetic puncture damage to the struck player's worn EVA suit and helmet.</summary>
	private static void PuncturePressureGear(Human human, float energy) {
		float gearDmg = SuitPunctureDamage * energy;
		Thing suit = human.SuitSlot?.Get();
		if (suit.IsAlive() && !suit.Indestructable && suit.DamageState != null) {
			suit.DamageState.Damage(ChangeDamageType.Increment, gearDmg, DamageUpdateType.Brute);
		}
		Thing helmet = human.HelmetSlot?.Get();
		if (helmet.IsAlive() && !helmet.Indestructable && helmet.DamageState != null) {
			helmet.DamageState.Damage(ChangeDamageType.Increment, gearDmg * 0.7f, DamageUpdateType.Brute);
		}
	}

	/// <summary>Applies ballistic surface damage scaled by material class (glass, pressurised vessel, or solid metal).</summary>
	private static void DamageSurface(Thing target, bool isGlass, float energy) {
		if (!target.IsAlive() || target.Indestructable || target.DamageState == null) {
			return;
		}
		float baseDmg = SolidSurfaceDamage;
		if (isGlass) {
			baseDmg = GlassSurfaceDamage;
		} else if (IsPressurisedHazard(target)) {
			baseDmg = PressurisedTargetDamage;
		}
		target.DamageState.Damage(ChangeDamageType.Increment, baseDmg * energy, DamageUpdateType.Brute);
	}

	/// <summary>Returns <c>true</c> for pipes, tanks, and canisters that take elevated rupture damage from gunfire.</summary>
	private static bool IsPressurisedHazard(Thing target) {
		if (target is Pipe or GasCanister) {
			return true;
		}
		string name = target.PrefabName;
		if (string.IsNullOrEmpty(name)) {
			return false;
		}
		return name.IndexOf("Tank", StringComparison.OrdinalIgnoreCase) >= 0
			|| name.IndexOf("Canister", StringComparison.OrdinalIgnoreCase) >= 0
			|| name.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	/// <summary>Returns <c>true</c> when the struck thing or collider represents a glass or window surface.</summary>
	private static bool IsGlassSurface(Thing thing, Collider col) {
		string name = thing != null ? thing.PrefabName : col?.gameObject.name;
		if (string.IsNullOrEmpty(name)) {
			return false;
		}
		return name.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0
			|| name.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	/// <summary>Reflects an incoming bullet direction across <paramref name="normal"/> with slight surface-roughness scatter.</summary>
	private static Vector3 ComputeRicochetDirection(Vector3 incoming, Vector3 normal) {
		Vector3 reflected = Vector3.Reflect(incoming, normal);
		Vector3 scatter = new(
			(float)(ScatterRng.NextDouble() - 0.5) * 0.06f,
			(float)(ScatterRng.NextDouble() - 0.5) * 0.06f,
			(float)(ScatterRng.NextDouble() - 0.5) * 0.06f
		);
		Vector3 result = (reflected + scatter).normalized;
		return Vector3.Dot(result, normal) < 0.02f ? reflected.normalized : result;
	}
}
