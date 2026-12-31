// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using UnityEngine;

using Stationeers.ModKit;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Atmospheric ignition and pressure-scaled acoustic helpers for tools, weapons, and electrical hazards.
/// </summary>
public static class AtmosphereEffectsHelper {
	/// <summary>
	/// Sparks the local atmosphere at <paramref name="worldPos"/> with <paramref name="energyJoules"/>
	/// of thermal energy when above the Armstrong limit, cloning a global cell if needed.
	/// </summary>
	public static Atmosphere SparkAtmosphereAt(Thing source, Vector3 worldPos, double energyJoules = 500.0) {
		AtmosphericsController controller = source?.GridController?.AtmosphericsController ?? AtmosphericsController.World;
		if (controller == null) {
			return null;
		}

		Atmosphere atmo = ResolveSparkableAtmosphere(controller, new WorldGrid(worldPos));
		if (atmo != null && atmo.IsAboveArmstrong()) {
			atmo.Sparked = true;
			atmo.GasMixture.AddEnergy(new MoleEnergy(energyJoules));
		}
		return atmo;
	}

	/// <summary>
	/// Returns an audible volume multiplier based on local atmospheric pressure at <paramref name="worldPos"/>.
	/// </summary>
	public static float GetAcousticVolumeScale(Vector3 worldPos, float vacuumFloor = 0.20f, float fullVolumeKpa = 20f) {
		try {
			WorldGrid worldGrid = new(worldPos);
			Atmosphere atmo = AtmosphericsController.World?.GetAtmosphereLocal(worldGrid)
				?? AtmosphericsController.ReadonlyGlobalAtmosphere(worldGrid.Value);
			if (atmo == null) {
				return vacuumFloor;
			}
			float pressureKpa = atmo.PressureGasses.ToFloat();
			if (pressureKpa <= 0.5f) {
				return vacuumFloor;
			}
			return Mathf.Lerp(Mathf.Max(vacuumFloor, 0.25f), 1f, Mathf.Clamp01(pressureKpa / Mathf.Max(1f, fullVolumeKpa)));
		} catch {
			return 1f;
		}
	}

	private static Atmosphere ResolveSparkableAtmosphere(AtmosphericsController controller, WorldGrid worldGrid) {
		Atmosphere atmo = controller.GetAtmosphereLocal(worldGrid);
		if (atmo != null && atmo.Mode != AtmosphereHelper.AtmosphereMode.Global) {
			return atmo;
		}
		Atmosphere globalAtmo = AtmosphericsController.ReadonlyGlobalAtmosphere(worldGrid.Value);
		return globalAtmo != null && globalAtmo.IsAboveArmstrong()
			? controller.CloneGlobalAtmosphere(worldGrid, 0L)
			: null;
	}
}
