// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Electrical;
using HarmonyLib;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Geostationary <c>ODA Relay</c> satellite contact required by <see cref="ClaimMotherboard"/>
/// structures to maintain active area claim protection.
/// </summary>
internal static class OdaRelaySatellite {
	/// <summary>Display callsign shown on Comms Motherboards and Claim Motherboard screens.</summary>
	public const string Callsign = "ODA Relay";

	/// <summary>Minimum contact power floor (W) for the ODA Relay.</summary>
	public const float MinContactWatts = 250f;

	/// <summary>Maximum contact power ceiling (W) for the ODA Relay.</summary>
	public const float MaxContactWatts = 350f;

	private const long RelayReferenceId = -9002L;
	private const uint SeedSalt = 0x517CC1B7u;

	private static readonly GeostationaryRelay Relay = new(
		Callsign,
		RelayReferenceId,
		SeedSalt,
		lockConeDegrees: 12f,
		lockedSignalThreshold: 0.25f,
		minWattsToContact: MinContactWatts,
		maxWattsToContact: MaxContactWatts,
		logInfo: msg => AuthorisedPersonnelPlugin.Log?.LogInfo(msg),
		logWarning: msg => AuthorisedPersonnelPlugin.Log?.LogWarning(msg)
	);

	/// <summary>World-seeded minimum wattage reaching the relay required for contact (250..350 W).</summary>
	public static float MinimumWattsToContact => Relay.MinimumWattsToContact;

	/// <summary>Geostationary satellite azimuth in degrees (0..359).</summary>
	public static float AzimuthDegrees => Relay.AzimuthDegrees;

	/// <summary>Stationeers Satellite Dish <c>Vertical</c> angle in degrees from zenith (0 = straight up, 90 = horizon).</summary>
	public static float VerticalDegrees => Relay.VerticalDegrees;

	/// <summary>Signal strength threshold (0..1) above which a dish is considered locked.</summary>
	public static float LockedSignalThreshold => Relay.LockedSignalThreshold;

	/// <summary>Wires the shared <see cref="GeostationaryRelay"/> lifecycle hooks into <paramref name="lifecycle"/>.</summary>
	public static void RegisterLifecycle(Harmony harmony, ModLifecycle lifecycle) => Relay.RegisterLifecycle(harmony, lifecycle);

	/// <summary>Initialises the deterministic sky bearing for the active world and injects the Comms contact.</summary>
	public static void EnsureInitializedForWorld() => Relay.EnsureInitializedForWorld();

	/// <summary>Evaluates the strongest ODA Relay lock signal (0..1) from any powered <see cref="SatelliteDish"/> on <paramref name="network"/>.</summary>
	public static float EvaluateNetworkSignal(CableNetwork network, out SatelliteDish bestDish, out float bestAngleErrorDeg) =>
		Relay.EvaluateNetworkSignal(network, out bestDish, out bestAngleErrorDeg);

	/// <summary>Clears the active contact reference on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() => Relay.ClearSessionState();
}
