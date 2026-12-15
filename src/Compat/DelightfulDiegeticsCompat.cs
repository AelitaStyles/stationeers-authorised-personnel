// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Bureaucracy.Access;
using Bureaucracy.Printer;
using Bureaucracy.UI;
using HarmonyLib;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Bureaucracy.Compat;

/// <summary>
/// Optional soft integration with <c>DelightfulDiegetics</c>.
/// When installed, extends its diegetic <c>AccessControllerAdapter</c> tablet screen with
/// MkII Admin/User mask readouts and an inline "MKII ID LOCK" button instead of adding a
/// duplicate standalone Access Controller MkII cartridge recipe.
/// </summary>
internal static class DelightfulDiegeticsCompat {
	private const string AdapterTypeName = "DelightfulDiegetics.Cartridges.AccessControllerAdapter";

	private static readonly AssemblyProbe Probe = new();
	private static bool _isInstalled;
	private static bool _patched;
	private static FieldInfo _accessField;

	private sealed class MkIIStripUi {
		public TextMeshProUGUI SummaryLabel;
		public Button EditButton;
		public TextMeshProUGUI EditButtonLabel;
	}

	private static readonly ConditionalWeakTable<object, MkIIStripUi> StripByAdapter = new();

	/// <summary>Whether <c>DelightfulDiegetics</c> is currently loaded in the AppDomain.</summary>
	public static bool IsInstalled {
		get {
			Probe.ProbeIfNeeded(() => {
				_isInstalled = SoftModCompat.TryFindType(AdapterTypeName, out _);
			});
			return _isInstalled;
		}
	}

	/// <summary>Attempts to patch <c>DelightfulDiegetics</c>'s <c>AccessControllerAdapter</c> if loaded.</summary>
	public static void TryPatch(Harmony harmony) {
		if (_patched || harmony == null || GameManager.IsBatchMode) {
			return;
		}

		if (!SoftModCompat.TryFindType(AdapterTypeName, out Type adapterType)) {
			return;
		}

		try {
			_accessField = AccessTools.Field(adapterType, "_access");
			MethodInfo buildScreen = AccessTools.Method(adapterType, "BuildScreen", new[] { typeof(RectTransform) });
			MethodInfo refresh = AccessTools.Method(adapterType, "Refresh");

			if (_accessField == null || buildScreen == null || refresh == null) {
				BureaucracyPlugin.Log?.LogWarning("DelightfulDiegetics AccessControllerAdapter shape changed; skipping soft UI patch.");
				return;
			}

			bool okBuild = SoftModCompat.TryPatch(
				harmony,
				typeof(DelightfulDiegeticsCompat),
				buildScreen,
				postfix: nameof(BuildScreen_Postfix),
				logWarning: msg => BureaucracyPlugin.Log?.LogWarning(msg)
			);
			bool okRefresh = SoftModCompat.TryPatch(
				harmony,
				typeof(DelightfulDiegeticsCompat),
				refresh,
				postfix: nameof(Refresh_Postfix),
				logWarning: msg => BureaucracyPlugin.Log?.LogWarning(msg)
			);
			if (!okBuild || !okRefresh) {
				return;
			}

			_patched = true;
			_isInstalled = true;
			BureaucracyPlugin.Log?.LogInfo("Integrated Bureaucracy MkII Access controls into DelightfulDiegetics AccessController.");
		} catch (Exception ex) {
			BureaucracyPlugin.Log?.LogWarning($"Failed to patch DelightfulDiegetics compat: {ex.Message}");
		}
	}

	private static void BuildScreen_Postfix(object __instance, RectTransform content) {
		if (__instance == null || content == null || _accessField == null) {
			return;
		}

		AccessController controller = _accessField.GetValue(__instance) as AccessController;
		if (controller == null) {
			return;
		}

		GameObject strip = UiPrimitives.CreateChild(
			content, "BureaucracyMkIIStrip", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureSlicedImage(strip.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			strip.GetComponent<HorizontalLayoutGroup>(), spacing: 6f, padding: new RectOffset(8, 8, 5, 5), expandWidth: false, expandHeight: false, alignment: TextAnchor.MiddleLeft);
		UiPrimitives.SetFixedHeight(strip.GetComponent<LayoutElement>(), 34f, flexibleWidth: 1f);

		TextMeshProUGUI summary = UiPrimitives.CreateLabel(strip.transform, "MKII: UNLOCKED", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		summary.enableWordWrapping = false;
		LayoutElement sumLe = summary.gameObject.AddComponent<LayoutElement>();
		sumLe.flexibleWidth = 1f;
		sumLe.preferredHeight = 22f;

		Button editBtn = ScreenButtonBuilder.Create(strip.transform, "MKII LOCK", () => OnEditClicked(controller), width: 88f, height: 24f);
		TextMeshProUGUI editLbl = editBtn.GetComponentInChildren<TextMeshProUGUI>();

		StripByAdapter.Remove(__instance);
		StripByAdapter.Add(__instance, new MkIIStripUi {
			SummaryLabel = summary,
			EditButton = editBtn,
			EditButtonLabel = editLbl
		});
	}

	private static void Refresh_Postfix(object __instance) {
		if (__instance == null || _accessField == null || !StripByAdapter.TryGetValue(__instance, out MkIIStripUi ui)) {
			return;
		}

		AccessController controller = _accessField.GetValue(__instance) as AccessController;
		if (controller == null) {
			return;
		}

		Thing target = controller.ScannedThing;
		if (!target.IsAlive()) {
			ui.SummaryLabel.text = "MKII: NO TARGET";
			ui.SummaryLabel.color = ScreenTheme.TextMuted;
			ui.EditButton.interactable = false;
			if (ui.EditButtonLabel != null) {
				ui.EditButtonLabel.text = "MKII LOCK";
			}
			return;
		}

		if (target is SecurityPrinter printer) {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
			ui.SummaryLabel.text = $"STAMP: {cfg.Code}";
			ui.SummaryLabel.color = ScreenTheme.VariantSuccess;
			ui.EditButton.interactable = true;
			if (ui.EditButtonLabel != null) {
				ui.EditButtonLabel.text = "CARD CFG";
			}
			return;
		}

		if (!target.HasAccessState) {
			ui.SummaryLabel.text = "MKII: N/A";
			ui.SummaryLabel.color = ScreenTheme.TextMuted;
			ui.EditButton.interactable = false;
			if (ui.EditButtonLabel != null) {
				ui.EditButtonLabel.text = "MKII LOCK";
			}
			return;
		}

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(target);
		if (!rule.HasLock) {
			ui.SummaryLabel.text = "MKII: OPEN";
			ui.SummaryLabel.color = ScreenTheme.TextMuted;
		} else {
			ui.SummaryLabel.text = $"A:{rule.AdminMask} U:{rule.UserMask}";
			ui.SummaryLabel.color = UiTheme.AccentOrange;
		}

		ui.EditButton.interactable = true;
		if (ui.EditButtonLabel != null) {
			ui.EditButtonLabel.text = "MKII LOCK";
		}
	}

	private static void OnEditClicked(AccessController controller) {
		if (!controller.IsAlive()) {
			return;
		}
		Thing target = controller.ScannedThing;
		if (!target.IsAlive()) {
			return;
		}

		if (target is SecurityPrinter printer) {
			SecurityPrinterConfigModal.Show(printer);
			return;
		}

		if (target.HasAccessState) {
			DeviceLockModal.Show(target, controller.Tablet?.RootParentHuman);
		}
	}
}
