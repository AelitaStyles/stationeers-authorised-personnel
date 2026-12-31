// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Restraints;
using CharacterCustomisation;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Shared aim, atmospheric ignition, acoustic pressure scaling, and environmental hazard helpers
/// for <see cref="Taser"/> and <see cref="SecurityPistol"/>.
/// </summary>
internal static class WeaponEnvironmentHelper {
	private const double ArcSparkEnergyJoules = 500.0;
	private const float ConductiveWaterMoles = 0.5f;
	private const float WaterShortStunDamage = 65f;
	private const float RobotBatterySurgeDrainJoules = 3000f;

	/// <summary>Resolves the normalised aim direction from <paramref name="origin"/> toward the shooter's crosshair target.</summary>
	public static Vector3 ResolveAimDirection(DynamicThing weapon, Vector3 origin, Vector3 fallbackTarget) {
		Human holder = weapon.IsAlive() ? weapon.RootParentHuman : null;
		Vector3 aimTarget = holder.IsAlive() && holder.AimIk != null
			? holder.AimIk.position
			: fallbackTarget;
		Vector3 dir = aimTarget - origin;
		return dir.sqrMagnitude < 0.0001f ? -weapon.ThingTransform.right : dir.normalized;
	}

	/// <summary>Runs all authoritative simulation-side environmental effects for a <see cref="Taser"/> discharge.</summary>
	public static void ApplyTaserDischargeEffects(Taser taser, Vector3 origin, Vector3 hitPoint, Human hitHuman) {
		if (!GameManager.RunSimulation || !taser.IsAlive()) {
			return;
		}

		Atmosphere originAtmo = SparkAtmosphereAt(taser, origin);
		if ((hitPoint - origin).sqrMagnitude > 0.25f && AreaClaimRegistry.CanUseWeaponAt(hitPoint, taser.RootParentHuman)) {
			SparkAtmosphereAt(taser, hitPoint);
		}

		Human shooter = taser.RootParentHuman;
		if (shooter.IsAlive() && HasConductiveWater(originAtmo)) {
			shooter.DamageState.Damage(ChangeDamageType.Increment, WaterShortStunDamage, DamageUpdateType.Stun);
			shooter.DamageState.Damage(ChangeDamageType.Increment, Taser.HitBurnDamage, DamageUpdateType.Burn);
		}

		if (hitHuman.IsAlive() && hitHuman.SpeciesClass == SpeciesClass.Robot) {
			ApplyRobotSurge(hitHuman);
		}
	}

	/// <summary>Returns <c>true</c> if <paramref name="holder"/> is unrestrained and weapon use is permitted at <paramref name="worldPos"/>.</summary>
	public static bool CanFireWeapon(Human holder, Vector3 worldPos) =>
		!HandcuffManager.IsCuffed(holder) && AreaClaimRegistry.CanUseWeaponAt(worldPos, holder);

	/// <summary>Returns an audible volume multiplier based on local atmospheric pressure (muffled in vacuum).</summary>
	public static float GetAcousticVolumeScale(Vector3 worldPos) =>
		AtmosphereEffectsHelper.GetAcousticVolumeScale(worldPos);

	/// <summary>Sparks the local atmosphere at <paramref name="worldPos"/> with <paramref name="energyJoules"/> of thermal energy.</summary>
	public static Atmosphere SparkAtmosphereAt(Thing source, Vector3 worldPos, double energyJoules = ArcSparkEnergyJoules) =>
		AtmosphereEffectsHelper.SparkAtmosphereAt(source, worldPos, energyJoules);

	/// <summary>Returns whether <paramref name="atmo"/> contains enough liquid water to conduct a taser arc.</summary>
	private static bool HasConductiveWater(Atmosphere atmo) =>
		atmo != null && atmo.GasMixture.Water.Quantity.ToFloat() >= ConductiveWaterMoles;

	/// <summary>Drains suit battery charge from a struck robot.</summary>
	private static void ApplyRobotSurge(Human robot) {
		BatteryCell cell = (robot.Suit as SuitBase)?.Battery;
		if (cell.IsAlive() && cell.PowerStored > 0f) {
			cell.PowerStored = Mathf.Max(0f, cell.PowerStored - RobotBatterySurgeDrainJoules);
		}
	}
}
