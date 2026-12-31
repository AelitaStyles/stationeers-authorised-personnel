// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Prefabs;
using AuthorisedPersonnel.Structures;
using HarmonyLib;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;

namespace AuthorisedPersonnel.Compat;

/// <summary>
/// Soft integration with <c>DelightfulDiegetics.Api.DiegeticDoorApi</c> that turns Entry and Exit
/// doors linked to a Security Scanner checkpoint into live portrait checkpoint displays.
/// </summary>
internal static class DelightfulDiegeticsCheckpointCompat {
	private const string DoorApiTypeName = "DelightfulDiegetics.Api.DiegeticDoorApi";
	private const string ProviderId = "AuthorisedPersonnel.SecurityCheckpoint";

	// DoorIconKind ordinal values in DelightfulDiegetics.Doors.DoorIconKind
	private const int IconNone = -1;
	private const int IconForbidden = 4;
	private const int IconArrowIn = 5;

	private static readonly SoftTypeProbe DoorApiProbe = new(DoorApiTypeName);
	private static bool _registered;

	/// <summary>Registers the checkpoint door page provider with Delightful Diegetics if loaded.</summary>
	public static void TryRegister() {
		if (_registered || GameManager.IsBatchMode || !DoorApiProbe.TryGetType(out Type apiType)) {
			return;
		}

		try {
			MethodInfo register = AccessTools.Method(apiType, "RegisterCustomDoorController", new[] {
				typeof(string),
				typeof(Func<Door, bool>),
				typeof(Func<Door, bool>),
				typeof(Func<Door, bool, (string, float, int, string, int, bool, int, Texture2D)>),
				typeof(Func<Door, bool, string>)
			});
			if (register == null) {
				return;
			}

			register.Invoke(null, new object[] {
				ProviderId,
				(Func<Door, bool>)IsDoorControlled,
				(Func<Door, bool>)IsControllerPowered,
				(Func<Door, bool, (string, float, int, string, int, bool, int, Texture2D)>)DescribeDoorSide,
				(Func<Door, bool, string>)HandlePrimaryClick
			});

			_registered = true;
			AuthorisedPersonnelPlugin.Log?.LogInfo("Registered Security Scanner checkpoint door panels with DelightfulDiegetics.");
		} catch (Exception ex) {
			AuthorisedPersonnelPlugin.Log?.LogWarning($"Failed to register checkpoint door panels with DelightfulDiegetics: {ex.Message}");
		}
	}

	/// <summary>Unregisters the provider and releases cached icon textures on shutdown.</summary>
	public static void Reset() {
		if (_registered && DoorApiProbe.TryGetType(out Type apiType)) {
			try {
				MethodInfo unregister = AccessTools.Method(apiType, "UnregisterCustomDoorController", new[] { typeof(string) });
				unregister?.Invoke(null, new object[] { ProviderId });
			} catch {
				// Ignore during teardown.
			}
		}
		_registered = false;
		DoorApiProbe.Dispose();
	}

	/// <summary>Returns <c>true</c> when <paramref name="door"/> is governed by an active Security Scanner checkpoint.</summary>
	private static bool IsDoorControlled(Door door) =>
		SecurityCheckpointRegistry.TryResolveDoor(door, out _, out _, out _);

	/// <summary>Returns <c>true</c> when the checkpoint controller governing <paramref name="door"/> is powered on.</summary>
	private static bool IsControllerPowered(Door door) =>
		SecurityCheckpointRegistry.TryResolveDoor(door, out _, out _, out bool powered) && powered;

	/// <summary>Builds the diegetic door-panel display tuple for either the booth interior or exterior face of <paramref name="door"/>.</summary>
	private static (string, float, int, string, int, bool, int, Texture2D) DescribeDoorSide(Door door, bool isInside) {
		if (!SecurityCheckpointRegistry.TryResolveDoor(door, out SecurityScanner scanner, out bool isExitDoor, out bool controllerPowered)) {
			return (string.Empty, -1f, (int)ScreenVariant.Neutral, "OFF", (int)ScreenVariant.Neutral, false, IconNone, null);
		}

		bool online = controllerPowered && scanner.IsAlive() && scanner.OnOff && scanner.Powered;
		if (!online) {
			return (string.Empty, -1f, (int)ScreenVariant.Neutral, "OFF", (int)ScreenVariant.Neutral, false, IconNone, null);
		}

		SecurityScannerState state = scanner.ScanState;
		float gaugeFill = state == SecurityScannerState.Scanning ? scanner.ScanProgress01 : -1f;

		if (isInside) {
			return DescribeInsideSide(state, gaugeFill);
		}
		if (isExitDoor) {
			return state == SecurityScannerState.Contraband
				? (string.Empty, -1f, (int)ScreenVariant.Danger, "CONTRABAND", (int)ScreenVariant.Danger, true, IconForbidden, null)
				: (string.Empty, -1f, (int)ScreenVariant.Warning, "NO\nENTRY", (int)ScreenVariant.Warning, true, IconForbidden, null);
		}
		return DescribeOutsideEntrySide(state, gaugeFill);
	}

	/// <summary>Describes the booth-interior door panel showing SCAN, SCANNING, CLEAR, or CONTRABAND.</summary>
	private static (string, float, int, string, int, bool, int, Texture2D) DescribeInsideSide(
		SecurityScannerState state,
		float gaugeFill
	) {
		return state switch {
			SecurityScannerState.Scanning => (string.Empty, gaugeFill, (int)ScreenVariant.Warning, "SCANNING", (int)ScreenVariant.Warning, false, IconNone, null),
			SecurityScannerState.Clear => (string.Empty, -1f, (int)ScreenVariant.Success, "CLEAR", (int)ScreenVariant.Success, false, IconNone, null),
			SecurityScannerState.Contraband => (string.Empty, -1f, (int)ScreenVariant.Danger, "CONTRABAND", (int)ScreenVariant.Danger, false, IconForbidden, null),
			_ => (string.Empty, -1f, (int)ScreenVariant.Neutral, "SCAN", (int)ScreenVariant.Light, true, IconNone, GetSecurityCheckIcon())
		};
	}

	/// <summary>Describes the exterior Entry door panel showing SECURITY CHECK, PLEASE WAIT, or CONTRABAND.</summary>
	private static (string, float, int, string, int, bool, int, Texture2D) DescribeOutsideEntrySide(
		SecurityScannerState state,
		float gaugeFill
	) {
		return state switch {
			SecurityScannerState.Scanning =>
				(string.Empty, gaugeFill, (int)ScreenVariant.Warning, "PLEASE\nWAIT", (int)ScreenVariant.Warning, false, IconNone, null),
			SecurityScannerState.Clear =>
				(string.Empty, -1f, (int)ScreenVariant.Warning, "PLEASE\nWAIT", (int)ScreenVariant.Warning, false, IconNone, null),
			SecurityScannerState.Contraband =>
				(string.Empty, -1f, (int)ScreenVariant.Danger, "CONTRABAND", (int)ScreenVariant.Danger, false, IconForbidden, null),
			_ =>
				(string.Empty, -1f, (int)ScreenVariant.Neutral, "SECURITY\nCHECK", (int)ScreenVariant.Neutral, false, IconArrowIn, GetSecurityCheckIcon())
		};
	}

	/// <summary>Handles clicking the diegetic checkpoint door button to start a scan (inside) or request Exit override (outside).</summary>
	private static string HandlePrimaryClick(Door door, bool isInside) {
		if (!SecurityCheckpointRegistry.TryResolveDoor(door, out SecurityScanner scanner, out bool isExitDoor, out bool controllerPowered)) {
			return null;
		}
		if (!isInside) {
			return isExitDoor
				? SecurityCheckpointNetwork.RequestExitOverride(door, InventoryManager.ParentHuman)
				: null;
		}
		if (!controllerPowered || !scanner.IsAlive() || !scanner.OnOff || !scanner.Powered) {
			return "OFFLINE";
		}
		if (scanner.ScanState != SecurityScannerState.Idle) {
			return null;
		}
		scanner.RequestRemoteScan();
		return null;
	}

	/// <summary>Loads the embedded ISO security-check icon texture for checkpoint door panels.</summary>
	private static Texture2D GetSecurityCheckIcon() =>
		EquipmentTextureHelper.LoadTexture("Icon_IsoTf037");
}
