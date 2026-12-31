// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.UI;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Structures;

/// <summary>
/// Shared checkpoint runtime driving an Entry <see cref="Door"/>, an Exit <see cref="Door"/>,
/// and a <see cref="SecurityScanner"/> in lockstep for both the Console circuitboard and the
/// headless logic chip.
/// </summary>
internal static class SecurityCheckpointRuntime {
	/// <summary>
	/// Synchronises <paramref name="entryDoor"/> and <paramref name="exitDoor"/> on the simulation host
	/// to match <paramref name="scanner"/>'s current <see cref="SecurityScannerState"/>.
	/// </summary>
	public static void SyncDoorsServer(SecurityScanner scanner, Door entryDoor, Door exitDoor) {
		if (!GameManager.RunSimulation || !scanner.IsAlive() || !scanner.OnOff || !scanner.Powered) {
			return;
		}

		ResolveDoorTargets(scanner.ScanState, out bool entryOpen, out bool exitOpen);
		if (exitDoor.IsAlive() && SecurityCheckpointRegistry.IsExitDoorOverridden(exitDoor.ReferenceId)) {
			exitOpen = true;
		}
		if (entryDoor.IsAlive()) {
			DoorControlHelper.SetDoorState(entryDoor, open: entryOpen, locked: !entryOpen);
		}
		if (exitDoor.IsAlive()) {
			DoorControlHelper.SetDoorState(exitDoor, open: exitOpen, locked: !exitOpen);
		}
	}

	/// <summary>Determines open/closed targets for the Entry and Exit doors from <paramref name="state"/>.</summary>
	public static void ResolveDoorTargets(SecurityScannerState state, out bool entryOpen, out bool exitOpen) {
		switch (state) {
			case SecurityScannerState.Scanning:
				entryOpen = false;
				exitOpen = false;
				break;
			case SecurityScannerState.Clear:
				entryOpen = false;
				exitOpen = true;
				break;
			default:
				entryOpen = true;
				exitOpen = false;
				break;
		}
	}

	/// <summary>Populates <paramref name="output"/> with all alive devices of type <typeparamref name="T"/> on <paramref name="network"/>.</summary>
	public static void CollectNetworkDevices<T>(CableNetwork network, List<T> output) where T : Device {
		output.Clear();
		List<Device> devices = network?.DataDeviceList;
		if (devices == null) {
			return;
		}
		for (int i = 0; i < devices.Count; i++) {
			if (devices[i] is T typed && typed.IsAlive()) {
				output.Add(typed);
			}
		}
	}

	/// <summary>Resolves a linked device by <paramref name="referenceId"/> on <paramref name="network"/>.</summary>
	public static T ResolveLinked<T>(CableNetwork network, long referenceId) where T : Device {
		if (referenceId <= 0L || network?.DataDeviceList == null) {
			return null;
		}
		List<Device> devices = network.DataDeviceList;
		for (int i = 0; i < devices.Count; i++) {
			if (devices[i] is T typed && typed.ReferenceId == referenceId && typed.IsAlive()) {
				return typed;
			}
		}
		return null;
	}

	/// <summary>Returns the canonical IC10 <c>Setting</c> readout for a scanner state (0 = Idle/Scanning, 1 = Clear, 2 = Contraband).</summary>
	public static double GetScannerSettingValue(SecurityScannerState state) => state switch {
		SecurityScannerState.Clear => 1.0,
		SecurityScannerState.Contraband => 2.0,
		_ => 0.0
	};

	/// <summary>Registers an active checkpoint controller.</summary>
	public static void RegisterController(ISecurityCheckpointController controller) =>
		SecurityCheckpointRegistry.Register(controller);

	/// <summary>Unregisters a destroyed or disabled checkpoint controller.</summary>
	public static void UnregisterController(ISecurityCheckpointController controller) =>
		SecurityCheckpointRegistry.Unregister(controller);

	/// <summary>Returns a concise display label for a linked device, or <c>"None"</c> when unlinked.</summary>
	public static string FormatDeviceLabel(Device device) {
		if (!device.IsAlive()) {
			return "None";
		}
		return !string.IsNullOrEmpty(device.CustomName) ? device.CustomName : device.DisplayName;
	}
}

/// <summary>
/// Tracks the Entry and Exit doors actively driven by a checkpoint controller so unlinking a door,
/// losing power, or removing the controller mid-scan unlocks previously locked doors instead of
/// trapping occupants inside the booth.
/// </summary>
internal sealed class CheckpointDoorTracker {
	private long _entryDoorId;
	private long _exitDoorId;

	/// <summary>
	/// Synchronises the linked doors when <paramref name="controllerOnline"/> and all three devices
	/// are ready, releasing any door that is unlinked or when the checkpoint goes offline.
	/// </summary>
	public void SyncServer(bool controllerOnline, SecurityScanner scanner, Door entryDoor, Door exitDoor) {
		if (!GameManager.RunSimulation) {
			return;
		}

		bool canDrive = controllerOnline
			&& scanner.IsAlive()
			&& scanner.OnOff
			&& scanner.Powered
			&& (entryDoor.IsAlive() || exitDoor.IsAlive());
		if (!canDrive) {
			ReleaseServer();
			return;
		}

		long nextEntryId = entryDoor.IsAlive() ? entryDoor.ReferenceId : 0L;
		long nextExitId = exitDoor.IsAlive() ? exitDoor.ReferenceId : 0L;
		ReleaseIfReplaced(_entryDoorId, nextEntryId, nextExitId);
		ReleaseIfReplaced(_exitDoorId, nextEntryId, nextExitId);

		_entryDoorId = nextEntryId;
		_exitDoorId = nextExitId;
		SecurityCheckpointRuntime.SyncDoorsServer(scanner, entryDoor, exitDoor);
	}

	/// <summary>Unlocks any doors previously driven by this controller and clears tracked IDs.</summary>
	public void ReleaseServer() {
		if (_entryDoorId == 0L && _exitDoorId == 0L) {
			return;
		}
		long prevEntry = _entryDoorId;
		long prevExit = _exitDoorId;
		_entryDoorId = 0L;
		_exitDoorId = 0L;

		DoorControlHelper.UnlockDoorById(prevEntry);
		DoorControlHelper.UnlockDoorById(prevExit);
	}

	/// <summary>Unlocks <paramref name="previousId"/> when it is no longer assigned as either Entry or Exit door.</summary>
	private static void ReleaseIfReplaced(long previousId, long nextEntryId, long nextExitId) {
		if (previousId > 0L && previousId != nextEntryId && previousId != nextExitId) {
			DoorControlHelper.UnlockDoorById(previousId);
		}
	}
}

/// <summary>
/// Read-only view of a live checkpoint controller (console circuitboard or wall logic chip)
/// used by diegetic door panel integrations.
/// </summary>
internal interface ISecurityCheckpointController {
	/// <summary>Whether this controller is still alive in the scene.</summary>
	bool IsControllerAlive { get; }

	/// <summary>Whether this controller is currently powered and switched on.</summary>
	bool IsControllerPowered { get; }

	/// <summary>Linked Entry Door reference ID, or <c>0</c>.</summary>
	long LinkedEntryDoorId { get; }

	/// <summary>Linked Exit Door reference ID, or <c>0</c>.</summary>
	long LinkedExitDoorId { get; }

	/// <summary>Resolves the linked <see cref="SecurityScanner"/> on this controller's data network, or <c>null</c>.</summary>
	SecurityScanner ResolveLinkedScanner();
}

/// <summary>
/// Tracks live Security Scanner checkpoint controllers so diegetic door panel integrations
/// can resolve whether a <see cref="Door"/> is governed by a checkpoint on both host and clients.
/// </summary>
internal static class SecurityCheckpointRegistry {
	private const float ExitOverrideDurationSeconds = 8f;

	private static readonly List<ISecurityCheckpointController> Controllers = new();
	private static readonly Dictionary<long, float> ExitOverridesUntil = new();

	/// <summary>Registers an active checkpoint controller (ignored during prefab initialisation).</summary>
	public static void Register(ISecurityCheckpointController controller) {
		if (controller != null && GameManager.GameState != GameState.None && !Controllers.Contains(controller)) {
			Controllers.Add(controller);
		}
	}

	/// <summary>Unregisters a destroyed or disabled checkpoint controller.</summary>
	public static void Unregister(ISecurityCheckpointController controller) {
		if (controller != null) {
			Controllers.Remove(controller);
		}
	}

	/// <summary>Clears all registered controllers and active overrides on world teardown.</summary>
	public static void Clear() {
		Controllers.Clear();
		ExitOverridesUntil.Clear();
	}

	/// <summary>Returns <c>true</c> while a Security Override window is active for <paramref name="doorId"/>.</summary>
	public static bool IsExitDoorOverridden(long doorId) {
		if (doorId <= 0L || !ExitOverridesUntil.TryGetValue(doorId, out float expiresAt)) {
			return false;
		}
		if (Time.time < expiresAt) {
			return true;
		}
		ExitOverridesUntil.Remove(doorId);
		return false;
	}

	/// <summary>
	/// Returns whether <paramref name="actor"/> carries a Security-exempt MkII card on the checkpoint's
	/// data network (or Admin clearance on an MkII-locked exit door) to breach <paramref name="door"/>.
	/// </summary>
	public static bool CanSecurityOverrideExit(Door door, Human actor) {
		if (!actor.IsAlive()
			|| !TryResolveDoor(door, out SecurityScanner scanner, out bool isExitDoor, out bool controllerPowered)
			|| !isExitDoor
			|| !controllerPowered) {
			return false;
		}
		if (SecurityScannerCircuitboardHost.IsSecurityExemptOnNetwork(scanner.DataCable?.CableNetwork, actor)) {
			return true;
		}
		return DeviceLockRegistry.HasMkIILock(door) && DeviceLockRegistry.CanAdminister(door, actor);
	}

	/// <summary>Opens and unlocks a checkpoint exit door for <see cref="ExitOverrideDurationSeconds"/> on the server.</summary>
	public static bool TriggerExitOverrideServer(Door door, Human actor) {
		if (!GameManager.RunSimulation || !CanSecurityOverrideExit(door, actor)) {
			return false;
		}
		ExitOverridesUntil[door.ReferenceId] = Time.time + ExitOverrideDurationSeconds;
		DoorControlHelper.SetDoorState(door, open: true, locked: false);
		return true;
	}

	/// <summary>
	/// Returns <c>true</c> when <paramref name="senderPosition"/> is within <paramref name="maxDistance"/>
	/// of any powered checkpoint Entry or Exit door linked to <paramref name="scanner"/> (including across
	/// Split <see cref="SecurityCheckpointLogicChip"/> networks).
	/// </summary>
	public static bool IsSenderNearLinkedDoor(SecurityScanner scanner, Vector3 senderPosition, float maxDistance) {
		if (!scanner.IsAlive()) {
			return false;
		}
		for (int i = Controllers.Count - 1; i >= 0; i--) {
			ISecurityCheckpointController ctrl = Controllers[i];
			if (ctrl == null || !ctrl.IsControllerAlive) {
				Controllers.RemoveAt(i);
				continue;
			}
			if (!ctrl.IsControllerPowered || !ReferenceEquals(ctrl.ResolveLinkedScanner(), scanner)) {
				continue;
			}
			if (IsDoorWithinRange(ctrl.LinkedEntryDoorId, senderPosition, maxDistance)
				|| IsDoorWithinRange(ctrl.LinkedExitDoorId, senderPosition, maxDistance)) {
				return true;
			}
		}
		return false;
	}

	/// <summary>Returns <c>true</c> when the door referenced by <paramref name="doorId"/> is alive and within <paramref name="maxDistance"/>.</summary>
	private static bool IsDoorWithinRange(long doorId, Vector3 position, float maxDistance) =>
		doorId > 0L
		&& ThingLifetime.TryFindAlive(doorId, out Door door)
		&& Vector3.Distance(position, door.Position) <= maxDistance;

	/// <summary>
	/// Resolves the checkpoint controller governing <paramref name="door"/>, if any.
	/// Returns <c>true</c> when <paramref name="door"/> is linked as the Entry or Exit door
	/// of a live checkpoint that also has a linked <see cref="SecurityScanner"/>.
	/// </summary>
	public static bool TryResolveDoor(
		Door door,
		out SecurityScanner scanner,
		out bool isExitDoor,
		out bool isControllerPowered
	) {
		scanner = null;
		isExitDoor = false;
		isControllerPowered = false;
		if (!door.IsAlive()) {
			return false;
		}

		long doorId = door.ReferenceId;
		for (int i = Controllers.Count - 1; i >= 0; i--) {
			ISecurityCheckpointController ctrl = Controllers[i];
			if (ctrl == null || !ctrl.IsControllerAlive) {
				Controllers.RemoveAt(i);
				continue;
			}
			bool isEntry = ctrl.LinkedEntryDoorId == doorId;
			bool isExit = !isEntry && ctrl.LinkedExitDoorId == doorId;
			if (!isEntry && !isExit) {
				continue;
			}
			SecurityScanner resolved = ctrl.ResolveLinkedScanner();
			if (!resolved.IsAlive()) {
				continue;
			}
			scanner = resolved;
			isExitDoor = isExit;
			isControllerPowered = ctrl.IsControllerPowered;
			return true;
		}
		return false;
	}
}
