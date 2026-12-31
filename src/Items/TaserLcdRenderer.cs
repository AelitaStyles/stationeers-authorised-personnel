// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Immutable snapshot of the Taser's back-LCD readout state used to skip redundant UI updates.
/// </summary>
internal readonly struct TaserLcdState : IEquatable<TaserLcdState> {
	/// <summary>Whether the taser is switched on and powered.</summary>
	public readonly bool PoweredOn;
	/// <summary>Whether a battery cell is inserted.</summary>
	public readonly bool HasBattery;
	/// <summary>Battery charge percentage (<c>0..100</c>).</summary>
	public readonly int BatteryPercent;
	/// <summary>Internal capacitor charge percentage (<c>0..100</c>).</summary>
	public readonly int CapacitorPercent;
	/// <summary>Whether a probe cartridge is loaded.</summary>
	public readonly bool HasCartridge;
	/// <summary>Remaining probe shots in the loaded cartridge.</summary>
	public readonly int ProbesRemaining;

	/// <summary>Creates a new immutable LCD readout snapshot.</summary>
	public TaserLcdState(bool poweredOn, bool hasBattery, int batteryPercent, int capacitorPercent, bool hasCartridge, int probesRemaining) {
		PoweredOn = poweredOn;
		HasBattery = hasBattery;
		BatteryPercent = batteryPercent;
		CapacitorPercent = capacitorPercent;
		HasCartridge = hasCartridge;
		ProbesRemaining = probesRemaining;
	}

	/// <inheritdoc />
	public bool Equals(TaserLcdState other) =>
		PoweredOn == other.PoweredOn
		&& HasBattery == other.HasBattery
		&& BatteryPercent == other.BatteryPercent
		&& CapacitorPercent == other.CapacitorPercent
		&& HasCartridge == other.HasCartridge
		&& ProbesRemaining == other.ProbesRemaining;

	/// <inheritdoc />
	public override bool Equals(object obj) => obj is TaserLcdState other && Equals(other);

	/// <inheritdoc />
	public override int GetHashCode() {
		unchecked {
			int hash = PoweredOn ? 1 : 0;
			hash = (hash * 397) ^ (HasBattery ? 1 : 0);
			hash = (hash * 397) ^ BatteryPercent;
			hash = (hash * 397) ^ CapacitorPercent;
			hash = (hash * 397) ^ (HasCartridge ? 1 : 0);
			hash = (hash * 397) ^ ProbesRemaining;
			return hash;
		}
	}
}

/// <summary>
/// Resolves the flush <see cref="ScreenSurfacePose"/> of the Taser's rear LCD submesh in host-local space.
/// </summary>
internal static class TaserLcdSurfaceResolver {
	private const float SurfaceOffsetMeters = 0.0012f;
	private const float MarginMeters = 0.0015f;

	/// <summary>Computes a flush <see cref="ScreenSurfacePose"/> from <paramref name="taser"/>'s LCD submesh quad.</summary>
	public static bool TryResolvePose(Taser taser, out ScreenSurfacePose pose) {
		pose = default;
		MeshFilter mf = ComponentLookup.FindInSelfOrChildren<MeshFilter>(taser);
		if (mf == null || mf.sharedMesh == null || mf.sharedMesh.subMeshCount <= Taser.LcdMaterialIndex) {
			return false;
		}

		Matrix4x4 meshToHost = taser.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
		return ScreenSurfaceMeshResolver.TryResolveSingleSubmeshQuad(
			mf.sharedMesh,
			Taser.LcdMaterialIndex,
			meshToHost,
			SurfaceOffsetMeters,
			MarginMeters,
			out pose
		);
	}
}

/// <summary>Built widget references for <see cref="TaserLcdRenderer"/>.</summary>
internal readonly struct TaserLcdWidgets {
	/// <summary>Segmented battery icon bars.</summary>
	public readonly Image[] BatterySegments;
	/// <summary>Numeric battery percentage label.</summary>
	public readonly TextMeshProUGUI BatteryLabel;
	/// <summary>Background plate behind the hero status label (filled dark ink when READY).</summary>
	public readonly Image StatusBannerBg;
	/// <summary>Hero status label (READY, CHG %, EMPTY, NO CART, or LOW BAT).</summary>
	public readonly TextMeshProUGUI StatusLabel;
	/// <summary>Capacitor charge bar fill rect.</summary>
	public readonly RectTransform CapacitorFill;
	/// <summary>Container row for probe pips, hidden when no cartridge is loaded.</summary>
	public readonly GameObject ProbePipRow;
	/// <summary>Individual chunky probe count pip indicators.</summary>
	public readonly Image[] ProbePips;

	/// <summary>Initialises the LCD widget reference bundle.</summary>
	public TaserLcdWidgets(
		Image[] batterySegments,
		TextMeshProUGUI batteryLabel,
		Image statusBannerBg,
		TextMeshProUGUI statusLabel,
		RectTransform capacitorFill,
		GameObject probePipRow,
		Image[] probePips
	) {
		BatterySegments = batterySegments;
		BatteryLabel = batteryLabel;
		StatusBannerBg = statusBannerBg;
		StatusLabel = statusLabel;
		CapacitorFill = capacitorFill;
		ProbePipRow = probePipRow;
		ProbePips = probePips;
	}
}

/// <summary>Builds the monochrome LCD uGUI hierarchy using <see cref="MonochromeLcdBuilder"/>.</summary>
internal static class TaserLcdLayout {
	/// <summary>Builds the full-height monochrome CID widget hierarchy inside <paramref name="content"/>.</summary>
	public static TaserLcdWidgets Build(RectTransform content) {
		GameObject surface = MonochromeLcdBuilder.CreateSurface(
			content,
			"TaserLcdSurface",
			padding: new RectOffset(6, 6, 9, 7),
			spacing: 7f,
			alignment: TextAnchor.UpperCenter
		);

		BuildBatteryRow(surface.transform, out Image[] batterySegments, out TextMeshProUGUI batteryLabel);
		BuildStatusBanner(surface.transform, out Image statusBannerBg, out TextMeshProUGUI statusLabel);
		RectTransform capacitorFill = MonochromeLcdBuilder.CreateBar(surface.transform, "CapacitorBar", height: 14f);
		BuildProbeSection(surface.transform, out GameObject probePipRow, out Image[] probePips);

		return new TaserLcdWidgets(batterySegments, batteryLabel, statusBannerBg, statusLabel, capacitorFill, probePipRow, probePips);
	}

	/// <summary>Creates the top battery bar icon and right-aligned percentage label row.</summary>
	private static void BuildBatteryRow(Transform parent, out Image[] segments, out TextMeshProUGUI label) {
		GameObject row = ScreenBuilder.CreateRow(parent, "BatteryRow", height: 20f, spacing: 4f);
		(_, segments) = MonochromeLcdBuilder.CreateSegmentedBattery(row.transform, segmentCount: 4, bodyWidth: 32f, bodyHeight: 16f);
		label = MonochromeLcdBuilder.CreateLabel(row.transform, "100%", 16f, alignment: TextAlignmentOptions.MidlineRight, autoSize: true, minFontSize: 11f);
		UiPrimitives.SetFixedHeight(label, 20f, flexibleWidth: 1f);
	}

	/// <summary>Creates the central status banner plate that inverts to dark ink when charged and ready.</summary>
	private static void BuildStatusBanner(Transform parent, out Image bannerBg, out TextMeshProUGUI label) {
		GameObject box = UiPrimitives.CreateChild(parent, "StatusBanner", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
		bannerBg = box.GetComponent<Image>();
		bannerBg.color = Color.clear;
		bannerBg.raycastTarget = false;
		LayoutElement le = box.GetComponent<LayoutElement>();
		le.preferredHeight = 32f;
		le.minHeight = 32f;
		le.flexibleWidth = 1f;

		label = MonochromeLcdBuilder.CreateLabel(
			box.transform, "READY", 22f, muted: false, alignment: TextAlignmentOptions.Center, autoSize: true, minFontSize: 13f);
		RectTransform lrt = label.rectTransform;
		lrt.anchorMin = Vector2.zero;
		lrt.anchorMax = Vector2.one;
		lrt.offsetMin = new Vector2(3f, 1f);
		lrt.offsetMax = new Vector2(-3f, -1f);
	}

	/// <summary>Creates the bottom row of five probe-shot indicator pips.</summary>
	private static void BuildProbeSection(Transform parent, out GameObject pipRow, out Image[] pips) {
		pipRow = ScreenBuilder.CreateRow(parent, "ProbePipRow", height: 22f, spacing: 4f);
		pips = new Image[TaserCartridge.MaxShots];
		for (int i = 0; i < pips.Length; i++) {
			GameObject pip = UiPrimitives.CreateChild(pipRow.transform, $"Pip{i}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
			Image img = pip.GetComponent<Image>();
			img.color = ScreenTheme.LcdInk;
			img.raycastTarget = false;
			LayoutElement le = pip.GetComponent<LayoutElement>();
			le.flexibleWidth = 1f;
			le.preferredHeight = 20f;
			pips[i] = img;
		}
	}
}

/// <summary>
/// WorldSpace monochrome LCD mounted onto the rear <c>ColorGreen</c> screen face of a <see cref="Taser"/>
/// using <see cref="MonochromeLcdBuilder"/> and <see cref="MonochromeLcdBacklight"/> from <c>Stationeers.UiKit</c>.
/// </summary>
internal sealed class TaserLcdRenderer : IDisposable {
	private readonly DeviceScreenHost _host;
	private readonly MonochromeLcdBacklight _backlight;
	private readonly TaserLcdWidgets _w;

	private TaserLcdState _lastState;
	private bool _hasRendered;

	/// <summary>Attempts to mount a UIKit monochrome LCD onto <paramref name="taser"/>'s rear LCD submesh.</summary>
	public static TaserLcdRenderer TryCreate(Taser taser) {
		if (UiPrimitives.IsHeadless || !taser.IsAlive()) {
			return null;
		}
		if (!TaserLcdSurfaceResolver.TryResolvePose(taser, out ScreenSurfacePose pose)) {
			return null;
		}

		DeviceScreenHost host = MonochromeLcdBuilder.CreateHost(
			taser.transform,
			name: "TaserRearLcd",
			referenceHeight: 126f,
			dynamicPixelsPerUnit: 24f,
			interactive: false
		);
		if (host == null || !host.IsValid) {
			return null;
		}

		host.ApplyPose(pose);
		MonochromeLcdBacklight backlight = MonochromeLcdBacklight.TryAttach(taser.transform, startLit: false);
		return new TaserLcdRenderer(host, backlight);
	}

	/// <summary>Initialises the LCD renderer with its mounted <see cref="DeviceScreenHost"/> and backlight controller.</summary>
	private TaserLcdRenderer(DeviceScreenHost host, MonochromeLcdBacklight backlight) {
		_host = host;
		_backlight = backlight;
		_w = TaserLcdLayout.Build(host.Content);
		_host.SetActive(false);
	}

	/// <summary>Updates the LCD widgets and backlight emission if <paramref name="state"/> changed.</summary>
	public void Update(in TaserLcdState state) {
		if (_host == null || !_host.IsValid) {
			return;
		}
		if (_hasRendered && _lastState.Equals(state)) {
			return;
		}

		_hasRendered = true;
		_lastState = state;

		_backlight?.SetLit(state.PoweredOn);
		_host.SetActive(state.PoweredOn);
		if (!state.PoweredOn) {
			return;
		}

		UpdateBattery(in state);
		UpdateCapacitor(in state);
		UpdateProbes(in state);
	}

	/// <inheritdoc />
	public void Dispose() {
		_backlight?.Dispose();
		_host?.Destroy();
	}

	/// <summary>Updates the battery icon segments and numeric percentage readout.</summary>
	private void UpdateBattery(in TaserLcdState state) {
		MonochromeLcdBuilder.UpdateSegmentedBattery(_w.BatterySegments, state.BatteryPercent / 100f, state.HasBattery);
		UiPrimitives.SetTextIfChanged(_w.BatteryLabel, state.HasBattery ? $"{state.BatteryPercent}%" : "NONE");
	}

	/// <summary>Updates the capacitor charge bar and inverted hero status banner.</summary>
	private void UpdateCapacitor(in TaserLcdState state) {
		ResolveHeroStatus(in state, out string status, out bool isReady);
		UiPrimitives.SetTextIfChanged(_w.StatusLabel, status);
		_w.StatusBannerBg.color = isReady ? ScreenTheme.LcdInk : Color.clear;
		_w.StatusLabel.color = isReady ? ScreenTheme.LcdBacklightGreen : ScreenTheme.LcdInk;
		_w.CapacitorFill.anchorMax = new Vector2(Mathf.Clamp01(state.CapacitorPercent / 100f), 1f);
	}

	/// <summary>Resolves the priority hero status label (battery, cartridge, charge, or READY) from <paramref name="state"/>.</summary>
	private static void ResolveHeroStatus(in TaserLcdState state, out string status, out bool isReady) {
		isReady = false;
		if (!state.HasBattery || state.BatteryPercent <= 0) {
			status = "LOW BAT";
			return;
		}
		if (!state.HasCartridge) {
			status = "NO CART";
			return;
		}
		if (state.ProbesRemaining <= 0) {
			status = "EMPTY";
			return;
		}
		if (state.CapacitorPercent < 100) {
			status = $"CHG {state.CapacitorPercent}%";
			return;
		}
		status = "READY";
		isReady = true;
	}

	/// <summary>Shows or hides the probe pip row and tints active vs spent probe indicators.</summary>
	private void UpdateProbes(in TaserLcdState state) {
		if (_w.ProbePipRow.activeSelf != state.HasCartridge) {
			_w.ProbePipRow.SetActive(state.HasCartridge);
		}
		if (!state.HasCartridge) {
			return;
		}

		for (int i = 0; i < _w.ProbePips.Length; i++) {
			_w.ProbePips[i].color = i < state.ProbesRemaining ? ScreenTheme.LcdInk : ScreenTheme.LcdInkTrack;
		}
	}
}
