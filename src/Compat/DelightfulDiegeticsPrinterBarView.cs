// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Items;
using AuthorisedPersonnel.Printer;
using HarmonyLib;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Compat;

/// <summary>
/// Pure uGUI borderless strip placed on <c>DelightfulDiegetics</c>' <c>FabricatorIdlePage</c>
/// paired with the sibling diegetic <see cref="DelightfulDiegeticsCardEncoderPage"/>.
/// </summary>
internal sealed class DelightfulDiegeticsPrinterBarView {
	private readonly GameObject _idleRoot;
	private readonly GameObject _stripRoot;
	private readonly TextMeshProUGUI _summaryLabel;
	private readonly Button _encodeButton;
	private readonly DelightfulDiegeticsCardEncoderPage _encoderPage;

	private string _lastSummary;
	private bool _lastInteractable;
	private bool _stateBound;

	/// <summary>Whether the underlying uGUI controls are still alive.</summary>
	public bool IsReady => _idleRoot != null && _stripRoot != null && _summaryLabel != null && _encodeButton != null && _encoderPage.IsReady;

	/// <summary>Whether the inline diegetic encoder page is currently open on this screen.</summary>
	public bool IsEncoderOpen => _encoderPage != null && _encoderPage.IsOpen;

	/// <summary>Currently bound Security Printer for button callbacks.</summary>
	public SecurityPrinter BoundPrinter { get; set; }

	/// <summary>Builds the borderless contextual strip inside <paramref name="idleRoot"/> and the sibling encoder page.</summary>
	public DelightfulDiegeticsPrinterBarView(GameObject idleRoot, Action onEncodeClicked, Action onEncoderClosed) {
		_idleRoot = idleRoot;

		_stripRoot = UiPrimitives.CreateChild(
			idleRoot.transform,
			"AuthorisedPersonnelPrinterStrip",
			typeof(RectTransform),
			typeof(HorizontalLayoutGroup),
			typeof(LayoutElement)
		);

		int insertIndex = Math.Max(0, idleRoot.transform.childCount - 2);
		_stripRoot.transform.SetSiblingIndex(insertIndex);

		UiPrimitives.ConfigureHorizontalLayout(
			_stripRoot.GetComponent<HorizontalLayoutGroup>(),
			spacing: 6f,
			padding: new RectOffset(0, 0, 0, 0),
			expandWidth: false,
			expandHeight: false,
			alignment: TextAnchor.MiddleLeft
		);
		UiPrimitives.SetFixedHeight(_stripRoot.GetComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		_summaryLabel = UiPrimitives.CreateLabel(_stripRoot.transform, "00-0001  ·  Permanent", 11.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		_summaryLabel.enableWordWrapping = false;
		LayoutElement sumLe = _summaryLabel.gameObject.AddComponent<LayoutElement>();
		sumLe.flexibleWidth = 1f;
		sumLe.preferredHeight = 20f;

		_encodeButton = ScreenButtonBuilder.Create(_stripRoot.transform, "Encode", onEncodeClicked, height: 24f, width: 66f, variant: ScreenVariant.Neutral);
		TextMeshProUGUI btnLabel = _encodeButton.GetComponentInChildren<TextMeshProUGUI>(true);
		if (btnLabel != null) {
			btnLabel.fontSize = 12f;
		}

		_encoderPage = new DelightfulDiegeticsCardEncoderPage(idleRoot.transform.parent, onEncoderClosed);
	}

	/// <summary>Shows or hides the contextual strip on the Idle page.</summary>
	public void SetStripVisible(bool visible) {
		if (_stripRoot != null && _stripRoot.activeSelf != visible) {
			_stripRoot.SetActive(visible);
		}
	}

	/// <summary>Shows or hides the host Idle page root.</summary>
	public void SetIdleVisible(bool visible) {
		if (_idleRoot != null && _idleRoot.activeSelf != visible) {
			_idleRoot.SetActive(visible);
		}
	}

	/// <summary>Updates strip text, colour, and button interactability only when state changes.</summary>
	public void SetStripState(string summary, Color color, bool interactable) {
		if (_stateBound && interactable == _lastInteractable && string.Equals(summary, _lastSummary, StringComparison.Ordinal)) {
			return;
		}
		_stateBound = true;
		_lastSummary = summary;
		_lastInteractable = interactable;

		_summaryLabel.text = summary;
		_summaryLabel.color = color;
		_encodeButton.interactable = interactable;
	}

	/// <summary>Invalidates cached strip state so the next refresh updates labels immediately.</summary>
	public void InvalidateState() => _stateBound = false;

	/// <summary>Opens the inline diegetic encoder page for <paramref name="printer"/>.</summary>
	public void OpenEncoder(SecurityPrinter printer) {
		SetIdleVisible(false);
		_encoderPage.Open(printer);
	}

	/// <summary>Validates that the open encoder page is still powered and authorised.</summary>
	public void ValidateEncoder(SecurityPrinter printer) => _encoderPage.ValidateOpenState(printer);

	/// <summary>Hides the encoder page silently when Delightful Diegetics switches away from Idle mode.</summary>
	public void HideEncoderSilently() => _encoderPage.HideSilently();
}

/// <summary>
/// Coordinates <see cref="DelightfulDiegeticsPrinterBarView"/> visibility, contextual recipe filtering,
/// and inline diegetic encoder transitions for <see cref="SecurityPrinter"/> monitors.
/// </summary>
internal static class DelightfulDiegeticsPrinterBarPresenter {
	/// <summary>Updates <paramref name="view"/> on each Idle screen refresh.</summary>
	public static void Refresh(DelightfulDiegeticsPrinterBarView view, SecurityPrinter printer) {
		if (view == null || !view.IsReady) {
			return;
		}
		if (view.IsEncoderOpen) {
			view.SetIdleVisible(false);
			view.ValidateEncoder(printer);
			return;
		}

		bool show = ShouldShowStrip(printer);
		view.SetStripVisible(show);
		if (!show) {
			view.BoundPrinter = null;
			return;
		}

		view.BoundPrinter = printer;
		ApplyStripSummary(view, printer);
	}

	/// <summary>Handles Delightful Diegetics toggling <c>FabricatorIdlePage</c> visibility.</summary>
	public static void OnIdleSetActive(DelightfulDiegeticsPrinterBarView view, bool active) {
		if (view == null || !view.IsReady || !view.IsEncoderOpen) {
			return;
		}
		if (!active) {
			view.HideEncoderSilently();
		} else {
			view.SetIdleVisible(false);
		}
	}

	/// <summary>Opens the inline diegetic encoder page when the user taps <c>Encode</c>.</summary>
	public static void OpenEncoder(DelightfulDiegeticsPrinterBarView view) {
		SecurityPrinter printer = view?.BoundPrinter;
		if (view == null || !view.IsReady || !printer.IsAlive() || !CanLocalOperate(printer)) {
			return;
		}
		view.OpenEncoder(printer);
	}

	/// <summary>Restores the Idle page after closing the inline diegetic encoder page.</summary>
	public static void OnEncoderClosed(DelightfulDiegeticsPrinterBarView view) {
		if (view == null || !view.IsReady) {
			return;
		}
		view.SetIdleVisible(true);
		view.InvalidateState();
		if (view.BoundPrinter.IsAlive()) {
			Refresh(view, view.BoundPrinter);
		}
	}

	/// <summary>Updates the contextual badge summary text or locked notice on the printer's Idle strip.</summary>
	private static void ApplyStripSummary(DelightfulDiegeticsPrinterBarView view, SecurityPrinter printer) {
		bool canOperate = CanLocalOperate(printer);
		string summary = canOperate
			? SecurityPrinterEncoderFormatter.FormatIdleStripSummary(SecurityPrinterConfigStore.Get(printer.ReferenceId), (int)WorldManager.DaysPast)
			: "LOCKED";
		Color color = canOperate ? ScreenTheme.TextPrimary : ScreenTheme.VariantWarning;
		view.SetStripState(summary, color, canOperate);
	}

	/// <summary>Returns <c>true</c> when <paramref name="printer"/>'s selected recipe is an <see cref="AccessCardMkII"/>.</summary>
	private static bool ShouldShowStrip(SecurityPrinter printer) {
		if (!printer.IsAlive()) {
			return false;
		}
		DynamicThing product = printer.GetProduct(printer.CurrentIndex) ?? printer.CurrentProduct;
		return product is AccessCardMkII and not AccessCardCracker;
	}

	/// <summary>Returns <c>true</c> when the local player is authorised to operate <paramref name="printer"/>.</summary>
	private static bool CanLocalOperate(SecurityPrinter printer) =>
		!DeviceLockRegistry.HasMkIILock(printer) || DeviceLockRegistry.CanOperate(printer, Human.LocalHuman);
}

/// <summary>
/// Soft Harmony integration with <c>DelightfulDiegetics.Fabricators.FabricatorIdlePage</c>
/// that mounts <see cref="DelightfulDiegeticsPrinterBarView"/> and its inline diegetic
/// <see cref="DelightfulDiegeticsCardEncoderPage"/> on Security Printer screens.
/// </summary>
internal static class DelightfulDiegeticsPrinterCompat {
	private const string IdlePageTypeName = "DelightfulDiegetics.Fabricators.FabricatorIdlePage";

	private static readonly SoftTypeProbe IdlePageProbe = new(IdlePageTypeName);
	private static readonly ConditionalWeakTable<object, DelightfulDiegeticsPrinterBarView> BarByPage = new();

	private static bool _patched;
	private static FieldInfo _widgetsField;
	private static FieldInfo _rootField;

	/// <summary>Attaches postfixes to <c>FabricatorIdlePage.Refresh</c> and <c>SetActive</c> when Delightful Diegetics is loaded.</summary>
	public static void TryPatch(Harmony harmony) {
		if (_patched || harmony == null || GameManager.IsBatchMode) {
			return;
		}

		if (!IdlePageProbe.TryGetType(out Type idlePageType)) {
			return;
		}

		try {
			AttachPatches(harmony, idlePageType);
		} catch (Exception ex) {
			AuthorisedPersonnelPlugin.Log?.LogWarning($"Failed to patch DelightfulDiegetics Security Printer screen: {ex.Message}");
		}
	}

	/// <summary>Resets patch state on plugin shutdown.</summary>
	public static void Reset() {
		_patched = false;
		_widgetsField = null;
		_rootField = null;
		IdlePageProbe.Dispose();
	}

	/// <summary>Resolves required <c>FabricatorIdlePage</c> members and patches its Refresh and SetActive hooks.</summary>
	private static void AttachPatches(Harmony harmony, Type idlePageType) {
		if (!TryResolveMembers(idlePageType, out FieldInfo widgetsField, out FieldInfo rootField, out MethodInfo refreshMethod, out MethodInfo setActiveMethod)) {
			AuthorisedPersonnelPlugin.Log?.LogWarning("DelightfulDiegetics FabricatorIdlePage shape changed; skipping Security Printer diegetic encoder.");
			return;
		}

		_widgetsField = widgetsField;
		_rootField = rootField;

		bool okRefresh = SoftModCompat.TryPatch(
			harmony, typeof(DelightfulDiegeticsPrinterCompat), refreshMethod,
			postfix: nameof(Refresh_Postfix), logWarning: msg => AuthorisedPersonnelPlugin.Log?.LogWarning(msg));
		bool okSetActive = SoftModCompat.TryPatch(
			harmony, typeof(DelightfulDiegeticsPrinterCompat), setActiveMethod,
			postfix: nameof(SetActive_Postfix), logWarning: msg => AuthorisedPersonnelPlugin.Log?.LogWarning(msg));

		if (okRefresh && okSetActive) {
			_patched = true;
			AuthorisedPersonnelPlugin.Log?.LogInfo("Integrated diegetic Badge Encoder into DelightfulDiegetics Security Printer screen.");
		}
	}

	/// <summary>Reflects the widget container and lifecycle methods on Delightful Diegetics' <c>FabricatorIdlePage</c>.</summary>
	private static bool TryResolveMembers(
		Type idlePageType,
		out FieldInfo widgetsField,
		out FieldInfo rootField,
		out MethodInfo refreshMethod,
		out MethodInfo setActiveMethod
	) {
		widgetsField = AccessTools.Field(idlePageType, "_widgets");
		rootField = widgetsField != null ? AccessTools.Field(widgetsField.FieldType, "Root") : null;
		refreshMethod = AccessTools.Method(idlePageType, "Refresh", new[] { typeof(SimpleFabricatorBase), typeof(string) });
		setActiveMethod = AccessTools.Method(idlePageType, "SetActive", new[] { typeof(bool) });
		return widgetsField != null && rootField != null && refreshMethod != null && setActiveMethod != null;
	}

	/// <summary>Mounts or updates the contextual Badge Encoder strip when a Security Printer's Idle page refreshes.</summary>
	private static void Refresh_Postfix(object __instance, SimpleFabricatorBase fabricator) {
		if (__instance == null || _widgetsField == null || _rootField == null) {
			return;
		}

		if (fabricator is not SecurityPrinter printer) {
			if (BarByPage.TryGetValue(__instance, out DelightfulDiegeticsPrinterBarView existingBar)) {
				DelightfulDiegeticsPrinterBarPresenter.Refresh(existingBar, null);
			}
			return;
		}

		DelightfulDiegeticsPrinterBarView bar = GetOrCreateBar(__instance);
		DelightfulDiegeticsPrinterBarPresenter.Refresh(bar, printer);
	}

	/// <summary>Synchronises inline encoder visibility when Delightful Diegetics toggles <c>FabricatorIdlePage</c>.</summary>
	private static void SetActive_Postfix(object __instance, bool active) {
		if (__instance != null && BarByPage.TryGetValue(__instance, out DelightfulDiegeticsPrinterBarView bar)) {
			DelightfulDiegeticsPrinterBarPresenter.OnIdleSetActive(bar, active);
		}
	}

	/// <summary>Returns or creates the <see cref="DelightfulDiegeticsPrinterBarView"/> attached to <paramref name="idlePage"/>.</summary>
	private static DelightfulDiegeticsPrinterBarView GetOrCreateBar(object idlePage) {
		if (BarByPage.TryGetValue(idlePage, out DelightfulDiegeticsPrinterBarView existing) && existing.IsReady) {
			return existing;
		}

		object boxedWidgets = _widgetsField.GetValue(idlePage);
		GameObject root = boxedWidgets != null ? _rootField.GetValue(boxedWidgets) as GameObject : null;
		if (root == null) {
			return null;
		}

		DelightfulDiegeticsPrinterBarView created = null;
		created = new DelightfulDiegeticsPrinterBarView(
			root,
			() => DelightfulDiegeticsPrinterBarPresenter.OpenEncoder(created),
			() => DelightfulDiegeticsPrinterBarPresenter.OnEncoderClosed(created)
		);
		BarByPage.Remove(idlePage);
		BarByPage.Add(idlePage, created);
		return created;
	}
}
