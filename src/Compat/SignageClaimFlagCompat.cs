// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Prefabs;
using HarmonyLib;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Compat;

/// <summary>
/// Soft integration with <c>Signage.Api.SignageApi</c> mounting a flush full-banner canvas inside
/// the ODA flag frame on <see cref="ClaimFlag"/> structures (icon + optional text or full-bleed
/// picture with no signage arrows) and sharing each banner design across all flags in the same claim.
/// </summary>
internal static class SignageClaimFlagCompat {
	private const string SignageApiTypeName = "Signage.Api.SignageApi";

	private static readonly SoftTypeProbe ApiProbe = new(SignageApiTypeName);
	private static readonly List<ClaimFlag> SiblingBuffer = new();

	private static MethodInfo _openEditorMethod;
	private static MethodInfo _hasDesignMethod;
	private static MethodInfo _copyDesignMethod;
	private static MethodInfo _clearDesignMethod;
	private static bool _registered;
	private static bool _propagating;

	/// <summary>Returns <c>true</c> when Signage's banner API is registered and available for Claim Flags.</summary>
	public static bool IsAvailable => _registered && _openEditorMethod != null;

	/// <summary>Registers <see cref="ClaimFlag"/> with <c>SignageApi.RegisterBannerStructure</c> if Signage is loaded.</summary>
	public static void TryRegister() {
		if (_registered || !ApiProbe.TryGetType(out Type apiType)) {
			return;
		}

		try {
			if (!InvokeBannerRegistration(apiType)) {
				AuthorisedPersonnelPlugin.Log?.LogWarning("Signage is loaded but lacks SignageApi.RegisterBannerStructure; skipping ClaimFlag banner integration.");
				return;
			}

			_openEditorMethod = AccessTools.Method(apiType, "OpenEditor", new[] { typeof(Component) });
			_hasDesignMethod = AccessTools.Method(apiType, "HasDesign", new[] { typeof(Component) });
			_copyDesignMethod = AccessTools.Method(apiType, "CopyDesign", new[] { typeof(Component), typeof(Component), typeof(bool) });
			_clearDesignMethod = AccessTools.Method(apiType, "ClearDesign", new[] { typeof(Component), typeof(bool) });

			_registered = true;
			AuthorisedPersonnelPlugin.Log?.LogInfo("Registered ClaimFlag shared full-banner canvas (no arrows) with SignageApi.");
		} catch (Exception ex) {
			AuthorisedPersonnelPlugin.Log?.LogWarning($"Failed to register ClaimFlag with SignageApi: {ex.Message}");
		}
	}

	/// <summary>Opens Signage's banner editor (icon + text / icon only / picture) for <paramref name="flag"/> if available.</summary>
	public static bool TryOpenBannerEditor(ClaimFlag flag) {
		if (!IsAvailable || GameManager.IsBatchMode || !flag.IsAlive()) {
			return false;
		}
		try {
			return _openEditorMethod.Invoke(null, new object[] { flag }) is bool opened && opened;
		} catch (Exception ex) {
			AuthorisedPersonnelPlugin.Log?.LogWarning($"Failed to open Signage banner editor for ClaimFlag: {ex.Message}");
			return false;
		}
	}

	/// <summary>
	/// Synchronises <paramref name="flag"/>'s banner design and paint swatch when its Claim ID changes
	/// during live gameplay, inheriting the claim's shared design or clearing when unassigned.
	/// </summary>
	public static void SyncAssignedFlagDesign(ClaimFlag flag, int previousClaimId) {
		if (_propagating || !flag.IsAlive()) {
			return;
		}

		bool broadcast = GameManager.RunSimulation;
		_propagating = true;
		try {
			if (flag.ClaimId <= 0) {
				InvokeClearDesign(flag, broadcast);
				return;
			}

			ClaimFlag donor = FindClaimDesignDonor(flag);
			if (donor != null) {
				InvokeCopyDesign(donor, flag, broadcast);
				SyncPaintSwatchIfHost(donor, flag);
			} else if (previousClaimId > 0) {
				InvokeClearDesign(flag, broadcast);
			}
		} finally {
			_propagating = false;
		}
	}

	/// <summary>Propagates a spray-paint colour change on a <see cref="ClaimFlag"/> to all sibling flags in the same claim.</summary>
	public static void OnFlagColorChanged(Thing thing) {
		if (_propagating
			|| !GameManager.RunSimulation
			|| GameManager.GameState != GameState.Running
			|| thing is not ClaimFlag source
			|| !source.IsAlive()
			|| source.ClaimId <= 0) {
			return;
		}

		_propagating = true;
		try {
			CollectClaimSiblings(source, SiblingBuffer);
			for (int i = 0; i < SiblingBuffer.Count; i++) {
				SyncPaintSwatchIfHost(source, SiblingBuffer[i]);
			}
		} finally {
			_propagating = false;
		}
	}

	/// <summary>Releases cached banner meshes, base material, and probe state on shutdown.</summary>
	public static void Reset() {
		_registered = false;
		_propagating = false;
		_openEditorMethod = null;
		_hasDesignMethod = null;
		_copyDesignMethod = null;
		_clearDesignMethod = null;
		SiblingBuffer.Clear();
		ApiProbe.Dispose();
		ClaimFlagBannerMesh.Reset();
	}

	/// <summary>Invokes Signage's v3 banner registration overload (no arrows + design callback), falling back to v2 if older.</summary>
	private static bool InvokeBannerRegistration(Type apiType) {
		Func<Component, MeshRenderer> rendererFn = ClaimFlagBannerMesh.EnsureRenderer;
		Func<Component, int> matIdxFn = _ => 0;
		Func<Component, float> aspectFn = ClaimFlagBannerMesh.ResolveAspect;

		MethodInfo v3 = AccessTools.Method(apiType, "RegisterBannerStructure", new[] {
			typeof(Type),
			typeof(Func<Component, MeshRenderer>),
			typeof(Func<Component, int>),
			typeof(Func<Component, float>),
			typeof(bool),
			typeof(Action<Component>)
		});
		if (v3 != null) {
			v3.Invoke(null, new object[] {
				typeof(ClaimFlag),
				rendererFn,
				matIdxFn,
				aspectFn,
				false,
				(Action<Component>)OnFlagDesignChanged
			});
			return true;
		}

		MethodInfo v2 = AccessTools.Method(apiType, "RegisterBannerStructure", new[] {
			typeof(Type),
			typeof(Func<Component, MeshRenderer>),
			typeof(Func<Component, int>),
			typeof(Func<Component, float>)
		});
		if (v2 == null) {
			return false;
		}
		v2.Invoke(null, new object[] { typeof(ClaimFlag), rendererFn, matIdxFn, aspectFn });
		return true;
	}

	/// <summary>Propagates a banner design edit on one <see cref="ClaimFlag"/> to every other flag in the same claim.</summary>
	private static void OnFlagDesignChanged(Component comp) {
		if (_propagating || comp is not ClaimFlag source || !source.IsAlive() || source.ClaimId <= 0) {
			return;
		}

		bool broadcast = GameManager.RunSimulation;
		_propagating = true;
		try {
			CollectClaimSiblings(source, SiblingBuffer);
			for (int i = 0; i < SiblingBuffer.Count; i++) {
				ClaimFlag sibling = SiblingBuffer[i];
				InvokeCopyDesign(source, sibling, broadcast);
				SyncPaintSwatchIfHost(source, sibling);
			}
		} finally {
			_propagating = false;
		}
	}

	/// <summary>Finds the best sibling <see cref="ClaimFlag"/> in <paramref name="flag"/>'s claim to copy a shared design from.</summary>
	private static ClaimFlag FindClaimDesignDonor(ClaimFlag flag) {
		CollectClaimSiblings(flag, SiblingBuffer);
		ClaimFlag fallback = null;
		for (int i = 0; i < SiblingBuffer.Count; i++) {
			ClaimFlag candidate = SiblingBuffer[i];
			if (InvokeHasDesign(candidate)) {
				return candidate;
			}
			if (fallback == null || PrefabTextureHelper.GetCustomColorIndex(candidate) >= 0) {
				fallback = candidate;
			}
		}
		return fallback;
	}

	/// <summary>Collects all other live placed <see cref="ClaimFlag"/>s sharing <paramref name="source"/>'s Claim ID.</summary>
	private static void CollectClaimSiblings(ClaimFlag source, List<ClaimFlag> output) {
		AreaClaimRegistry.CollectPlacedFlags(output, exclude: source);
		int targetClaimId = source.ClaimId;
		for (int i = output.Count - 1; i >= 0; i--) {
			if (output[i].ClaimId != targetClaimId) {
				output.RemoveAt(i);
			}
		}
	}

	/// <summary>Copies primary paint colour from <paramref name="source"/> to <paramref name="target"/> authoritatively on the host.</summary>
	private static void SyncPaintSwatchIfHost(ClaimFlag source, ClaimFlag target) {
		if (!GameManager.RunSimulation || !source.IsAlive() || !target.IsAlive()) {
			return;
		}
		int srcColor = PrefabTextureHelper.GetCustomColorIndex(source);
		int dstColor = PrefabTextureHelper.GetCustomColorIndex(target);
		if (srcColor != dstColor) {
			OnServer.SetCustomColor(target, srcColor);
		}
	}

	private static bool InvokeHasDesign(ClaimFlag flag) =>
		_hasDesignMethod != null && _hasDesignMethod.Invoke(null, new object[] { flag }) is true;

	private static void InvokeCopyDesign(ClaimFlag source, ClaimFlag target, bool broadcast) {
		if (_copyDesignMethod != null) {
			_copyDesignMethod.Invoke(null, new object[] { source, target, broadcast });
		}
	}

	private static void InvokeClearDesign(ClaimFlag target, bool broadcast) {
		if (_clearDesignMethod != null) {
			_clearDesignMethod.Invoke(null, new object[] { target, broadcast });
		}
	}
}

/// <summary>
/// Adapts <see cref="ClaimFlag"/> prefab height variants to <see cref="OdaBannerMeshHelper"/>.
/// </summary>
internal static class ClaimFlagBannerMesh {
	private const string BannerChildName = "ClaimFlagBannerCanvas";

	/// <summary>Ensures the flush double-sided banner canvas child exists on <paramref name="comp"/> and returns its renderer.</summary>
	public static MeshRenderer EnsureRenderer(Component comp) {
		if (GameManager.IsBatchMode || comp is not ClaimFlag flag || flag.IsCursor) {
			return null;
		}
		return OdaBannerMeshHelper.EnsureBannerRenderer(flag.transform, BannerChildName, ResolveVariantKey(flag.PrefabName));
	}

	/// <summary>Returns the exact width-to-height aspect ratio of <paramref name="comp"/>'s inner banner canvas.</summary>
	public static float ResolveAspect(Component comp) {
		string prefabName = comp is ClaimFlag flag ? flag.PrefabName : ClaimPrefabs.ClaimFlagName;
		return OdaBannerMeshHelper.ComputeAspect(ResolveVariantKey(prefabName));
	}

	/// <summary>Destroys cached procedural banner meshes and the shared base material.</summary>
	public static void Reset() => OdaBannerMeshHelper.Reset();

	private static string ResolveVariantKey(string prefabName) => prefabName switch {
		ClaimPrefabs.ClaimFlag6mName => "6m",
		ClaimPrefabs.ClaimFlag8mName => "8m",
		ClaimPrefabs.ClaimFlag10mName => "10m",
		_ => "4m"
	};
}
