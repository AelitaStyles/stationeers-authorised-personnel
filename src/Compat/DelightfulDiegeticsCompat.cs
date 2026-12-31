// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Access;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Compat;

/// <summary>
/// Optional soft integration with <c>DelightfulDiegetics</c>.
/// When installed, extends its diegetic <c>AccessControllerAdapter</c> tablet screen with
/// MkII Admin/User mask readouts and an inline "MKII ID LOCK" button instead of adding a
/// duplicate standalone Access Controller MkII cartridge recipe.
/// </summary>
internal static class DelightfulDiegeticsCompat {
	private const string AdapterTypeName = "DelightfulDiegetics.Cartridges.AccessControllerAdapter";
	private const string AccessApiTypeName = "DelightfulDiegetics.Api.DiegeticAccessApi";

	private static readonly SoftTypeProbe AdapterProbe = new(AdapterTypeName);
	private static readonly SoftTypeProbe AccessApiProbe = new(AccessApiTypeName);
	private static bool _patched;
	private static bool _accessCallbacksRegistered;
	private static FieldInfo _accessField;

	private static readonly ConditionalWeakTable<object, DelightfulDiegeticsStripView> StripByAdapter = new();

	/// <summary>Whether <c>DelightfulDiegetics</c> is currently loaded in the AppDomain.</summary>
	public static bool IsInstalled => AdapterProbe.IsPresent;

	/// <summary>Attempts to patch <c>DelightfulDiegetics</c>'s <c>AccessControllerAdapter</c>, <c>FabricatorIdlePage</c>, and register access callbacks if loaded.</summary>
	public static void TryPatch(Harmony harmony) {
		TryRegisterAccessCallbacks();
		DelightfulDiegeticsCheckpointCompat.TryRegister();
		DelightfulDiegeticsPrinterCompat.TryPatch(harmony);

		if (_patched || harmony == null || GameManager.IsBatchMode) {
			return;
		}

		if (!AdapterProbe.TryGetType(out Type adapterType)) {
			return;
		}

		try {
			if (!TryResolveAdapterMembers(adapterType, out FieldInfo accessField, out MethodInfo buildScreen, out MethodInfo refresh)) {
				AuthorisedPersonnelPlugin.Log?.LogWarning("DelightfulDiegetics AccessControllerAdapter shape changed; skipping soft UI patch.");
				return;
			}

			_accessField = accessField;
			if (!AttachAdapterPatches(harmony, buildScreen, refresh)) {
				return;
			}

			_patched = true;
			AuthorisedPersonnelPlugin.Log?.LogInfo("Integrated AuthorisedPersonnel MkII Access controls into DelightfulDiegetics AccessController.");
		} catch (Exception ex) {
			AuthorisedPersonnelPlugin.Log?.LogWarning($"Failed to patch DelightfulDiegetics compat: {ex.Message}");
		}
	}

	/// <summary>Resets patch state on plugin shutdown so a subsequent reload can re-attach cleanly.</summary>
	public static void Reset() {
		ClearAccessCallbacks();
		DelightfulDiegeticsCheckpointCompat.Reset();
		DelightfulDiegeticsLabellerCompat.Reset();
		DelightfulDiegeticsPrinterCompat.Reset();
		_patched = false;
		_accessCallbacksRegistered = false;
		_accessField = null;
		AdapterProbe.Dispose();
		AccessApiProbe.Dispose();
	}

	/// <summary>Registers AuthorisedPersonnel's MkII Admin/User checks with <c>DelightfulDiegetics.Api.DiegeticAccessApi</c>.</summary>
	private static void TryRegisterAccessCallbacks() {
		if (_accessCallbacksRegistered || !AccessApiProbe.TryGetType(out Type apiType)) {
			return;
		}

		try {
			MethodInfo register = AccessTools.Method(apiType, "RegisterCallbacks", new[] {
				typeof(Func<Thing, bool>),
				typeof(Func<Thing, Thing, bool>),
				typeof(Func<Thing, Thing, bool>)
			});
			if (register == null) {
				return;
			}

			register.Invoke(null, new object[] {
				(Func<Thing, bool>)DeviceLockRegistry.HasMkIILock,
				(Func<Thing, Thing, bool>)DeviceLockRegistry.CanOperate,
				(Func<Thing, Thing, bool>)DeviceLockRegistry.CanAdminister
			});

			MethodInfo registerEditor = AccessTools.Method(apiType, "RegisterMaskEditorCallbacks", new[] {
				typeof(Func<Thing, (string, string)>),
				typeof(Func<Thing, Thing, string, string, string>),
				typeof(Func<Thing, bool, string>),
				typeof(Func<Thing, string>)
			});
			registerEditor?.Invoke(null, new object[] {
				(Func<Thing, (string, string)>)DelightfulDiegeticsStripPresenter.GetDeviceMasks,
				(Func<Thing, Thing, string, string, string>)DelightfulDiegeticsStripPresenter.TrySetDeviceMasks,
				(Func<Thing, bool, string>)DelightfulDiegeticsStripPresenter.GetHeldCardMask,
				(Func<Thing, string>)DelightfulDiegeticsStripPresenter.DescribeDeviceLockSummary
			});

			_accessCallbacksRegistered = true;
			AuthorisedPersonnelPlugin.Log?.LogInfo("Registered AuthorisedPersonnel Admin/User clearance provider with DelightfulDiegetics.");
		} catch (Exception ex) {
			AuthorisedPersonnelPlugin.Log?.LogWarning($"Failed to register DiegeticAccessApi callbacks: {ex.Message}");
		}
	}

	/// <summary>Clears registered access callbacks on shutdown so DelightfulDiegetics reverts cleanly.</summary>
	private static void ClearAccessCallbacks() {
		if (!_accessCallbacksRegistered || !AccessApiProbe.TryGetType(out Type apiType)) {
			return;
		}
		try {
			MethodInfo clear = AccessTools.Method(apiType, "ClearCallbacks", Type.EmptyTypes);
			clear?.Invoke(null, null);
		} catch {
			// Ignore during teardown.
		}
	}

	/// <summary>Resolves the reflection handles required on <c>AccessControllerAdapter</c>.</summary>
	private static bool TryResolveAdapterMembers(
		Type adapterType,
		out FieldInfo accessField,
		out MethodInfo buildScreen,
		out MethodInfo refresh
	) {
		accessField = AccessTools.Field(adapterType, "_access");
		buildScreen = AccessTools.Method(adapterType, "BuildScreen", new[] { typeof(RectTransform) });
		refresh = AccessTools.Method(adapterType, "Refresh");
		return accessField != null && buildScreen != null && refresh != null;
	}

	/// <summary>Attaches Harmony postfixes to <c>BuildScreen</c> and <c>Refresh</c>.</summary>
	private static bool AttachAdapterPatches(Harmony harmony, MethodInfo buildScreen, MethodInfo refresh) {
		bool okBuild = SoftModCompat.TryPatch(
			harmony,
			typeof(DelightfulDiegeticsCompat),
			buildScreen,
			postfix: nameof(BuildScreen_Postfix),
			logWarning: msg => AuthorisedPersonnelPlugin.Log?.LogWarning(msg)
		);
		bool okRefresh = SoftModCompat.TryPatch(
			harmony,
			typeof(DelightfulDiegeticsCompat),
			refresh,
			postfix: nameof(Refresh_Postfix),
			logWarning: msg => AuthorisedPersonnelPlugin.Log?.LogWarning(msg)
		);
		return okBuild && okRefresh;
	}

	/// <summary>Appends the MkII readout and edit button strip to Delightful Diegetics' Access Controller screen.</summary>
	private static void BuildScreen_Postfix(object __instance, RectTransform content) {
		if (__instance == null || content == null || _accessField == null) {
			return;
		}

		AccessController controller = _accessField.GetValue(__instance) as AccessController;
		if (!controller.IsAlive()) {
			return;
		}

		StripByAdapter.Remove(__instance);
		StripByAdapter.Add(
			__instance,
			new DelightfulDiegeticsStripView(content, () => DelightfulDiegeticsStripPresenter.OpenModalForScannedTarget(controller))
		);
	}

	/// <summary>Updates the injected MkII readout and edit button state when the adapter refreshes.</summary>
	private static void Refresh_Postfix(object __instance) {
		if (__instance == null || _accessField == null || !StripByAdapter.TryGetValue(__instance, out DelightfulDiegeticsStripView view)) {
			return;
		}

		AccessController controller = _accessField.GetValue(__instance) as AccessController;
		DelightfulDiegeticsStripPresenter.Refresh(view, controller);
	}
}
