// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Printer;
using AuthorisedPersonnel.UI;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Compat;

/// <summary>
/// Pure uGUI status strip and edit button rendered inside <c>DelightfulDiegetics</c>'
/// diegetic <c>AccessControllerAdapter</c> screen.
/// </summary>
internal sealed class DelightfulDiegeticsStripView {
	private readonly TextMeshProUGUI _summaryLabel;
	private readonly Button _editButton;
	private readonly TextMeshProUGUI _editButtonLabel;

	/// <summary>Whether the underlying uGUI controls are still alive.</summary>
	public bool IsReady => _summaryLabel != null && _editButton != null;

	/// <summary>Creates and appends the MkII strip beneath <paramref name="content"/>.</summary>
	public DelightfulDiegeticsStripView(RectTransform content, Action onEditClicked) {
		GameObject strip = UiPrimitives.CreateChild(
			content,
			"AuthorisedPersonnelMkIIStrip",
			typeof(RectTransform),
			typeof(Image),
			typeof(HorizontalLayoutGroup),
			typeof(LayoutElement)
		);
		UiPrimitives.ConfigureSlicedImage(strip.GetComponent<Image>(), ScreenAssets.FramedWell, Color.white, raycastTarget: false);
		UiPrimitives.ConfigureHorizontalLayout(
			strip.GetComponent<HorizontalLayoutGroup>(),
			spacing: 6f,
			padding: new RectOffset(8, 8, 5, 5),
			expandWidth: false,
			expandHeight: false,
			alignment: TextAnchor.MiddleLeft
		);
		UiPrimitives.SetFixedHeight(strip.GetComponent<LayoutElement>(), 34f, flexibleWidth: 1f);

		_summaryLabel = UiPrimitives.CreateLabel(strip.transform, "MKII: UNLOCKED", 10.5f, ScreenTheme.TextMuted, FontStyles.Bold);
		_summaryLabel.enableWordWrapping = false;
		LayoutElement sumLe = _summaryLabel.gameObject.AddComponent<LayoutElement>();
		sumLe.flexibleWidth = 1f;
		sumLe.preferredHeight = 22f;

		_editButton = ScreenButtonBuilder.Create(strip.transform, "MKII LOCK", onEditClicked, width: 88f, height: 24f);
		_editButtonLabel = _editButton.GetComponentInChildren<TextMeshProUGUI>();
	}

	/// <summary>Applies summary text, colour, and button state to the strip.</summary>
	public void SetState(string summary, Color color, bool interactable, string buttonText) {
		_summaryLabel.text = summary;
		_summaryLabel.color = color;
		_editButton.interactable = interactable;
		if (_editButtonLabel != null) {
			_editButtonLabel.text = buttonText;
		}
	}
}

/// <summary>
/// Maps an <see cref="AccessController"/>'s scanned target into <see cref="DelightfulDiegeticsStripView"/>
/// readouts and opens the matching AuthorisedPersonnel configuration modal on click.
/// </summary>
internal static class DelightfulDiegeticsStripPresenter {
	/// <summary>Updates <paramref name="view"/> for <paramref name="controller"/>'s currently scanned target.</summary>
	public static void Refresh(DelightfulDiegeticsStripView view, AccessController controller) {
		if (view == null || !view.IsReady || !controller.IsAlive()) {
			return;
		}

		Thing target = controller.ScannedThing;
		if (!target.IsAlive()) {
			view.SetState("MKII: NONE", ScreenTheme.TextMuted, interactable: false, "MKII LOCK");
			return;
		}

		if (target is SecurityPrinter printer) {
			SecurityPrinterCardConfig cfg = SecurityPrinterConfigStore.Get(printer.ReferenceId);
			view.SetState($"ID: {cfg.Code}", ScreenTheme.TextPrimary, interactable: true, "ENCODE");
			return;
		}

		if (!target.HasAccessState) {
			view.SetState("MKII: N/A", ScreenTheme.TextMuted, interactable: false, "MKII LOCK");
			return;
		}

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(target);
		string summary = rule.HasLock ? $"A:{rule.AdminMask} U:{rule.UserMask}" : "MKII: OPEN";
		Color color = rule.HasLock ? UiTheme.AccentOrange : ScreenTheme.TextMuted;
		view.SetState(summary, color, interactable: true, "MKII LOCK");
	}

	/// <summary>Opens the appropriate AuthorisedPersonnel modal for <paramref name="controller"/>'s scanned target.</summary>
	public static void OpenModalForScannedTarget(AccessController controller) {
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
			DeviceLockModal.Show(target, controller.Tablet.IsAlive() ? controller.Tablet.RootParentHuman : null);
		}
	}

	/// <summary>Reads the current Admin and User masks on <paramref name="target"/> for diegetic editors.</summary>
	public static (string AdminMask, string UserMask) GetDeviceMasks(Thing target) {
		if (!target.IsAlive() || !target.HasAccessState) {
			return (string.Empty, string.Empty);
		}
		DeviceAccessRule rule = DeviceLockRegistry.GetRule(target);
		return (
			rule.AdminMask.IsSet ? rule.AdminMask.ToString() : string.Empty,
			rule.UserMask.IsSet ? rule.UserMask.ToString() : string.Empty
		);
	}

	/// <summary>Validates and submits updated Admin/User masks for <paramref name="target"/>, returning an error string or <c>null</c>.</summary>
	public static string TrySetDeviceMasks(Thing target, Thing actor, string adminMaskText, string userMaskText) {
		if (!target.IsAlive() || !target.HasAccessState) {
			return "NOT LOCKABLE";
		}
		if (!DeviceLockRegistry.CanAdminister(target, actor)) {
			return "ADMIN ONLY";
		}
		if (!AccessMask.TryParse(adminMaskText, out AccessMask adminMask)) {
			return "INVALID ADMIN MASK";
		}
		if (!AccessMask.TryParse(userMaskText, out AccessMask userMask)) {
			return "INVALID USER MASK";
		}
		AuthorisedPersonnelNetwork.RequestSetDeviceRule(target, actor as Human, new DeviceAccessRule(adminMask, userMask));
		return null;
	}

	/// <summary>Builds a mask string from the first valid MkII card carried by <paramref name="actor"/>.</summary>
	public static string GetHeldCardMask(Thing actor, bool issuerWildcard) {
		if (actor is not Human human || !human.IsAlive()) {
			return null;
		}
		List<AccessCode> codes = DeviceLockRegistry.CollectValidCodes(human);
		if (codes.Count == 0) {
			return null;
		}
		AccessCode first = codes[0];
		AccessMask mask = issuerWildcard ? AccessMask.FromIssuer(first.Issuer) : AccessMask.FromCode(first);
		return mask.ToString();
	}

	/// <summary>Returns a compact access summary for Delightful Diegetics door and console buttons.</summary>
	public static string DescribeDeviceLockSummary(Thing target) {
		if (!target.IsAlive() || !target.HasAccessState) {
			return string.Empty;
		}
		DeviceAccessRule rule = DeviceLockRegistry.GetRule(target);
		if (!rule.HasLock) {
			return string.Empty;
		}
		return rule.AdminMask.IsSet ? rule.AdminMask.ToString() : rule.UserMask.ToString();
	}
}
