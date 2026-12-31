// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Compat;

/// <summary>
/// Soft integration with <c>DelightfulDiegetics.Api.DiegeticLabellerApi</c> for opening
/// the handheld diegetic Labeller picker when assigning a Claim ID to a <c>ClaimFlag</c>.
/// </summary>
internal static class DelightfulDiegeticsLabellerCompat {
	private const string ApiTypeName = "DelightfulDiegetics.Api.DiegeticLabellerApi";
	private static readonly SoftTypeProbe ApiProbe = new(ApiTypeName);
	private static MethodInfo _tryOpenPickerMethod;
	private static bool _resolved;

	/// <summary>Attempts to open Delightful Diegetics' diegetic Labeller option picker.</summary>
	public static bool TryOpenOptionPicker(
		Labeller labeller,
		string title,
		IReadOnlyList<(long Id, string Label, bool IsSelected)> options,
		Action<long> onCommit
	) {
		if (GameManager.IsBatchMode || labeller == null || options == null || options.Count == 0) {
			return false;
		}

		EnsureResolved();
		if (_tryOpenPickerMethod == null) {
			return false;
		}

		try {
			object result = _tryOpenPickerMethod.Invoke(null, new object[] { labeller, title, options, onCommit });
			return result is true;
		} catch {
			return false;
		}
	}

	/// <summary>Resets cached reflection handles on plugin shutdown.</summary>
	public static void Reset() {
		_resolved = false;
		_tryOpenPickerMethod = null;
		ApiProbe.Dispose();
	}

	/// <summary>Lazily resolves <c>DiegeticLabellerApi.TryOpenOptionPicker</c> without permanently caching absent probes.</summary>
	private static void EnsureResolved() {
		if (_resolved) {
			return;
		}
		if (!ApiProbe.TryGetType(out Type apiType)) {
			return;
		}
		_resolved = true;
		_tryOpenPickerMethod = AccessTools.Method(apiType, "TryOpenOptionPicker", new[] {
			typeof(Labeller),
			typeof(string),
			typeof(IReadOnlyList<(long, string, bool)>),
			typeof(Action<long>)
		});
	}
}
