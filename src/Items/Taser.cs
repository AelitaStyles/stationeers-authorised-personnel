// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Claims;
using AuthorisedPersonnel.Networking;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Save data for <see cref="Taser"/>.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;TaserSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(TaserSaveData))]
public class TaserSaveData : DynamicThingSaveData {
	/// <summary>Stored capacitor charge fraction (<c>0..1</c>).</summary>
	[XmlElement]
	public float CapacitorCharge { get; set; }
}

/// <summary>
/// Battery-powered non-lethal security taser with a 5-shot replaceable <see cref="TaserCartridge"/>,
/// an internal capacitor that charges between shots, and a live back-mounted monochrome LCD.
/// </summary>
public class Taser : PowerTool {
	/// <summary>Submesh index on the Taser mesh mapped to the back LCD quad.</summary>
	internal const int LcdMaterialIndex = 1;

	/// <summary>Maximum effective probe tether range in metres.</summary>
	public const float MaxRangeMeters = 12f;

	/// <summary>Stun applied on a direct hit (instant incapacitation).</summary>
	public const float HitStunDamage = 105f;

	/// <summary>Minor probe-entry burn sting applied on hit.</summary>
	public const float HitBurnDamage = 3f;

	/// <summary>Energy drawn per 0.5 s power tick while charging the capacitor (600 W -> 1500 J / 2.5 s).</summary>
	public const float ChargeEnergyPerTick = 300f;

	/// <summary>Charge fraction gained per 0.5 s power tick (5 ticks = 2.5 s full charge).</summary>
	public const float ChargeStepPerTick = 0.20f;

	/// <summary>Charge fraction bled off per 0.5 s tick when switched off or unpowered.</summary>
	public const float BleedStepPerTick = 0.06f;

	private static readonly Vector3 MuzzleCenterLocalOffset = new(-0.2726f, 0.1445f, 0f);
	private static readonly Vector3 MuzzleLeftLocalOffset = new(-0.2726f, 0.1445f, -0.017f);
	private static readonly Vector3 MuzzleRightLocalOffset = new(-0.2726f, 0.1445f, 0.017f);

	private volatile float _capacitorCharge;
	private float _nextClientRequestTime;

	private TaserClientVisuals _visuals;

	/// <summary>Front cartridge slot holding a 5-shot <see cref="TaserCartridge"/>.</summary>
	public Slot CartridgeSlot => Slots != null && Slots.Count > 1 ? Slots[1] : null;

	/// <summary>Currently loaded <see cref="TaserCartridge"/>, or <c>null</c> if empty.</summary>
	public TaserCartridge Cartridge => CartridgeSlot?.Get<TaserCartridge>();

	/// <summary>Current capacitor charge fraction (<c>0..1</c>).</summary>
	public float CapacitorCharge => _capacitorCharge;

	/// <summary>Whether the internal capacitor is fully charged and ready to discharge.</summary>
	public bool IsCapacitorReady => _capacitorCharge >= 0.99f;

	/// <summary>Whether the taser is powered on, charged, and loaded with at least one probe.</summary>
	public bool CanFire => OnOff && Powered && IsCapacitorReady && Cartridge.IsAlive() && Cartridge.HasShots;

	/// <summary>Whether the taser should actively charge its capacitor (powered on with a non-empty battery and live cartridge).</summary>
	private bool ShouldChargeCapacitor =>
		OnOff && Powered && Battery.IsAlive() && !Battery.IsEmpty && Cartridge.IsAlive() && Cartridge.HasShots;

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		UsedPowerPassive = 2.5f;
		UsedPowerActive = 0f;
		base.Awake();
	}

	/// <inheritdoc />
	public override void OnDestroy() {
		_visuals?.Dispose();
		_visuals = null;
		base.OnDestroy();
	}

	/// <inheritdoc />
	public override void OnPowerTick() {
		base.OnPowerTick();
		if (!GameManager.RunSimulation) {
			return;
		}

		if (ShouldChargeCapacitor) {
			ChargeCapacitorTick();
		} else if (_capacitorCharge > 0f) {
			_capacitorCharge = Mathf.Max(0f, _capacitorCharge - BleedStepPerTick);
		}
	}

	/// <summary>Updates the back-mounted LCD and plays queued capacitor-ready audio on the main thread.</summary>
	protected virtual void Update() {
		if (GameManager.IsBatchMode) {
			return;
		}

		if (!GameManager.RunSimulation) {
			SimulateClientCapacitor(Time.deltaTime);
		}

		_visuals ??= new TaserClientVisuals(this);
		bool isCharging = ShouldChargeCapacitor && _capacitorCharge < 0.99f;
		_visuals.Tick(Time.deltaTime, isCharging, _capacitorCharge);
	}

	/// <inheritdoc />
	public override void OnUsePrimary(Vector3 targetLocation, Quaternion targetRotation, ulong steamId, bool authoringMode) {
		base.OnUsePrimary(targetLocation, targetRotation, steamId, authoringMode);
		if (!CanFire) {
			return;
		}

		Vector3 origin = MuzzleInWorld();
		if (!WeaponEnvironmentHelper.CanFireWeapon(RootParentHuman, origin)) {
			return;
		}
		Vector3 dir = WeaponEnvironmentHelper.ResolveAimDirection(this, origin, targetLocation);

		if (GameManager.RunSimulation) {
			ExecuteFireServer(origin, dir);
		} else if (NetworkManager.IsClient && Time.time >= _nextClientRequestTime) {
			_nextClientRequestTime = Time.time + 0.25f;
			TaserNetwork.SendFireRequest(this, origin, dir);
		}
	}

	/// <summary>Authoritatively fires the taser on the simulation host, consumes a probe, discharges the capacitor, and broadcasts VFX/state.</summary>
	internal void ExecuteFireServer(Vector3 origin, Vector3 direction) {
		if (!GameManager.RunSimulation
			|| !CanFire
			|| !WeaponEnvironmentHelper.CanFireWeapon(RootParentHuman, origin)) {
			return;
		}

		TaserCartridge cart = Cartridge;
		if (!cart.IsAlive() || !cart.ConsumeShot()) {
			return;
		}

		_capacitorCharge = 0f;
		_visuals?.ForceLcdRefresh();

		Vector3 hitPoint = TaserRuntimeHelper.ResolveAndApplyProbeHit(this, origin, direction.normalized);
		GetProbeMuzzlesInWorld(out Vector3 leftMuzzle, out Vector3 rightMuzzle);
		TaserEffects.PlayFireEffect(leftMuzzle, rightMuzzle, hitPoint);
		TaserNetwork.BroadcastFireResult(this, origin, hitPoint, cart.ShotsRemaining, _capacitorCharge);
	}

	/// <summary>Applies a host-broadcast taser discharge on a multiplayer client.</summary>
	internal void ApplySyncedFire(Vector3 origin, Vector3 hitPoint, int shotsRemaining, float capacitorCharge) {
		_capacitorCharge = Mathf.Clamp01(capacitorCharge);
		if (Cartridge.IsAlive()) {
			Cartridge.ApplySyncedShots(shotsRemaining);
		}
		_visuals?.ForceLcdRefresh();
		GetProbeMuzzlesInWorld(out Vector3 leftMuzzle, out Vector3 rightMuzzle);
		TaserEffects.PlayFireEffect(leftMuzzle, rightMuzzle, hitPoint);
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText() ?? new StringBuilder();
		int capPct = Mathf.RoundToInt(_capacitorCharge * 100f);
		sb.AppendLine(IsCapacitorReady ? "Capacitor: Ready" : $"Capacitor: {capPct}%");
		TaserCartridge cart = Cartridge;
		sb.AppendLine(cart.IsAlive() ? $"Probes: {cart.ShotsRemaining}/{TaserCartridge.MaxShots}" : "No cartridge");
		return sb;
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData data = new TaserSaveData();
		InitialiseSaveData(ref data);
		return data;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is TaserSaveData taserData) {
			taserData.CapacitorCharge = _capacitorCharge;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData saveData) {
		base.DeserializeSave(saveData);
		if (saveData is TaserSaveData taserData) {
			_capacitorCharge = Mathf.Clamp01(taserData.CapacitorCharge);
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteSingle(_capacitorCharge);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		_capacitorCharge = Mathf.Clamp01(reader.ReadSingle());
	}

	/// <summary>Computes the world-space midpoint between the Taser cartridge's two probe ports.</summary>
	public Vector3 MuzzleInWorld() => ThingTransform.TransformPoint(MuzzleCenterLocalOffset);

	/// <summary>Computes the world-space positions of the Taser cartridge's left and right probe ports.</summary>
	public void GetProbeMuzzlesInWorld(out Vector3 leftMuzzle, out Vector3 rightMuzzle) {
		leftMuzzle = ThingTransform.TransformPoint(MuzzleLeftLocalOffset);
		rightMuzzle = ThingTransform.TransformPoint(MuzzleRightLocalOffset);
	}

	/// <summary>Draws energy from the inserted battery cell to charge the internal capacitor on a 0.5 s power tick.</summary>
	private void ChargeCapacitorTick() {
		if (_capacitorCharge >= 1f) {
			return;
		}

		float neededFraction = Mathf.Min(ChargeStepPerTick, 1f - _capacitorCharge);
		float energyCost = (neededFraction / ChargeStepPerTick) * ChargeEnergyPerTick;
		float available = Battery.PowerStored;
		if (available <= 0f) {
			return;
		}

		float ratio = Mathf.Clamp01(available / energyCost);
		Battery.PowerStored = Mathf.Max(0f, available - energyCost * ratio);
		_capacitorCharge = Mathf.Min(1f, _capacitorCharge + neededFraction * ratio);
	}

	/// <summary>Predicts capacitor charge/bleed locally on multiplayer clients between server broadcasts.</summary>
	private void SimulateClientCapacitor(float dt) {
		if (ShouldChargeCapacitor) {
			if (_capacitorCharge < 1f) {
				_capacitorCharge = Mathf.Min(1f, _capacitorCharge + (ChargeStepPerTick * 2f) * dt);
			}
		} else if (_capacitorCharge > 0f) {
			_capacitorCharge = Mathf.Max(0f, _capacitorCharge - (BleedStepPerTick * 2f) * dt);
		}
	}
}

/// <summary>
/// Owns client-side LCD and capacitor charge-whine audio resources for a single <see cref="Taser"/>.
/// </summary>
internal sealed class TaserClientVisuals : IDisposable {
	private readonly Taser _taser;
	private TaserLcdRenderer _lcdRenderer;
	private TaserChargeWhine _chargeWhine;
	private float _nextLcdPollTime;

	/// <summary>Creates a client visual/audio controller bound to <paramref name="taser"/>.</summary>
	public TaserClientVisuals(Taser taser) {
		_taser = taser;
	}

	/// <summary>Forces the rear LCD to refresh on the next frame.</summary>
	public void ForceLcdRefresh() => _nextLcdPollTime = 0f;

	/// <summary>Ticks the capacitor whine sweep and rear LCD polling.</summary>
	public void Tick(float dt, bool isCharging, float capacitorCharge) {
		if (isCharging || _chargeWhine != null) {
			_chargeWhine ??= new TaserChargeWhine(_taser.transform);
			_chargeWhine.Update(_taser.Position, isCharging, capacitorCharge, Taser.ChargeStepPerTick, dt);
		}
		if (Time.time >= _nextLcdPollTime) {
			_nextLcdPollTime = Time.time + 0.10f;
			TaserRuntimeHelper.RefreshLcd(_taser, ref _lcdRenderer);
		}
	}

	/// <inheritdoc />
	public void Dispose() {
		_lcdRenderer?.Dispose();
		_lcdRenderer = null;
		_chargeWhine?.Dispose();
		_chargeWhine = null;
	}
}

/// <summary>
/// Runtime raycast and back-LCD binding helpers for <see cref="Taser"/>.
/// </summary>
internal static class TaserRuntimeHelper {
	/// <summary>Resolves the probe hit, applies claim-gated stun/burn and environmental discharge effects, and returns the impact point.</summary>
	public static Vector3 ResolveAndApplyProbeHit(Taser taser, Vector3 origin, Vector3 direction) {
		Vector3 hitPoint = ResolveProbeHit(taser, origin, direction, out Human hitHuman);
		bool hitAllowed = AreaClaimRegistry.CanUseWeaponAt(hitPoint, taser.RootParentHuman);
		if (hitAllowed && hitHuman.IsAlive()) {
			hitHuman.DamageState.Damage(ChangeDamageType.Increment, Taser.HitStunDamage, DamageUpdateType.Stun);
			hitHuman.DamageState.Damage(ChangeDamageType.Increment, Taser.HitBurnDamage, DamageUpdateType.Burn);
		}
		WeaponEnvironmentHelper.ApplyTaserDischargeEffects(taser, origin, hitPoint, hitAllowed ? hitHuman : null);
		return hitPoint;
	}

	/// <summary>Raycasts from <paramref name="origin"/> along <paramref name="direction"/> up to <see cref="Taser.MaxRangeMeters"/>.</summary>
	public static Vector3 ResolveProbeHit(Taser taser, Vector3 origin, Vector3 direction, out Human hitHuman) {
		hitHuman = null;
		Human shooter = taser.RootParentHuman;
		RaycastHit[] hits = Physics.RaycastAll(origin, direction, Taser.MaxRangeMeters);
		if (hits == null || hits.Length == 0) {
			return origin + direction * Taser.MaxRangeMeters;
		}

		Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
		for (int i = 0; i < hits.Length; i++) {
			Collider col = hits[i].collider;
			if (col == null || col.isTrigger || col.GetComponentInParent<Taser>() == taser) {
				continue;
			}
			Human candidate = col.GetComponentInParent<Human>();
			if (candidate != null && candidate == shooter) {
				continue;
			}
			hitHuman = candidate;
			return hits[i].point;
		}
		return origin + direction * Taser.MaxRangeMeters;
	}

	/// <summary>Lazily mounts a UIKit <see cref="TaserLcdRenderer"/> and updates the monochrome LCD readout.</summary>
	public static void RefreshLcd(Taser taser, ref TaserLcdRenderer lcdRenderer) {
		lcdRenderer ??= TaserLcdRenderer.TryCreate(taser);
		if (lcdRenderer == null) {
			return;
		}

		BatteryCell bat = taser.Battery;
		bool hasBat = bat.IsAlive();
		int batPct = GetBatteryPercent(bat);
		int capPct = Mathf.Clamp(Mathf.RoundToInt(taser.CapacitorCharge * 100f), 0, 100);
		TaserCartridge cart = taser.Cartridge;
		bool hasCart = cart.IsAlive();

		TaserLcdState state = new(
			poweredOn: taser.OnOff && taser.Powered,
			hasBattery: hasBat,
			batteryPercent: batPct,
			capacitorPercent: capPct,
			hasCartridge: hasCart,
			probesRemaining: hasCart ? cart.ShotsRemaining : 0
		);
		lcdRenderer.Update(in state);
	}

	/// <summary>Returns the inserted battery's charge percentage using live ratio on host or synced integer percentage on clients.</summary>
	private static int GetBatteryPercent(BatteryCell bat) {
		if (!bat.IsAlive()) {
			return 0;
		}
		if (GameManager.RunSimulation) {
			return Mathf.Clamp(Mathf.RoundToInt(bat.PowerRatio * 100f), 0, 100);
		}
		return Mathf.Clamp(bat.CurrentPowerPercentage, 0, 100);
	}
}
