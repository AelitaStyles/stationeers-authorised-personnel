// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using AuthorisedPersonnel.Networking;
using AuthorisedPersonnel.Prefabs;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Semi-automatic ballistic security pistol taking 18-round <see cref="PistolMagazine"/>s.
/// Damages surfaces and glass, ricochets off grazing metal impacts, sparks flammable atmospheres,
/// imparts Newton's-third-law recoil knockback (strong in Zero-G), cycles its breech slide,
/// and ejects spent brass casings.
/// </summary>
public class SecurityPistol : Tool {
	/// <summary>Minimum interval in seconds between semi-auto shots.</summary>
	public const float FireCooldownSeconds = 0.22f;

	private static readonly Vector3 MuzzleLocalOffset = new(-0.3283f, 0.1057f, 0f);

	private const float BloomPerShot = 0.38f;
	private const float BloomDecayPerSecond = 0.72f;

	private float _nextFireTime;
	private float _lastShotTime;
	private float _recoilBloom;
	private Transform _slideTransform;
	private bool _slideLookedUp;
	private bool _slideLockedOpen;

	/// <summary>Grip magazine slot holding an 18-round <see cref="PistolMagazine"/>.</summary>
	public Slot MagazineSlot => Slots != null && Slots.Count > 0 ? Slots[0] : null;

	/// <summary>Currently loaded <see cref="PistolMagazine"/>, or <c>null</c> if unloaded.</summary>
	public PistolMagazine Magazine => MagazineSlot?.Get<PistolMagazine>();

	/// <summary>Whether the pistol is loaded with at least one round and off cooldown.</summary>
	public bool CanFire => Time.time >= _nextFireTime && Magazine.IsAlive() && Magazine.HasRounds;

	/// <summary>Whether the breech slide is currently locked open after firing the last round.</summary>
	internal bool IsSlideLockedOpen => _slideLockedOpen;

	/// <summary>Cached transform of the movable <c>Slide</c> child mesh, or <c>null</c> on headless servers.</summary>
	internal Transform SlideTransform {
		get {
			if (!_slideLookedUp) {
				_slideLookedUp = true;
				_slideTransform = PrefabRegistryHelper.FindChildByNames(transform, PistolPrefabHelper.SlideChildName);
			}
			return _slideTransform;
		}
	}

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
	}

	/// <inheritdoc />
	public override void Start() {
		base.Start();
		if (!GameManager.IsBatchMode && Magazine.IsAlive() && !Magazine.HasRounds) {
			SetSlideLockedOpen(true);
		}
	}

	/// <inheritdoc />
	public override void OnChildEnterInventory(DynamicThing newChild) {
		base.OnChildEnterInventory(newChild);
		if (newChild is PistolMagazine mag && GameManager.GameState == GameState.Running) {
			PistolEffects.PlayReload(Position);
			if (mag.HasRounds) {
				SetSlideLockedOpen(false);
			}
		}
	}

	/// <inheritdoc />
	public override void OnUsePrimary(Vector3 targetLocation, Quaternion targetRotation, ulong steamId, bool authoringMode) {
		base.OnUsePrimary(targetLocation, targetRotation, steamId, authoringMode);
		if (Time.time < _nextFireTime) {
			return;
		}

		if (!Magazine.IsAlive() || !Magazine.HasRounds) {
			_nextFireTime = Time.time + FireCooldownSeconds;
			PistolEffects.PlayDryFire(Position);
			return;
		}

		Human shooter = RootParentHuman;
		Vector3 origin = MuzzleInWorld();
		if (!WeaponEnvironmentHelper.CanFireWeapon(shooter, origin)) {
			return;
		}

		float now = Time.time;
		if (_lastShotTime > 0f) {
			_recoilBloom = Mathf.Max(0f, _recoilBloom - (now - _lastShotTime) * BloomDecayPerSecond);
		}
		float currentBloom = _recoilBloom;
		_recoilBloom = Mathf.Clamp01(_recoilBloom + BloomPerShot);
		_lastShotTime = now;

		Vector3 baseDir = WeaponEnvironmentHelper.ResolveAimDirection(this, origin, targetLocation);
		Vector3 dir = PistolRecoilDriver.ApplySpread(baseDir, shooter, currentBloom);

		bool willLockOpen = Magazine.RoundsRemaining <= 1;
		if (shooter.IsAlive() && shooter == Human.LocalHuman) {
			PistolBallistics.ApplyRecoilKnockback(shooter, dir);
		}
		PistolRecoilDriver.TriggerKick(this, shooter, currentBloom, lockSlideOpen: willLockOpen);

		if (GameManager.RunSimulation) {
			ExecuteFireServer(origin, dir);
		} else if (NetworkManager.IsClient) {
			_nextFireTime = now + FireCooldownSeconds;
			PistolNetwork.SendFireRequest(this, origin, dir);
		}
	}

	/// <summary>Authoritatively fires one round on the simulation host, simulates ballistics, and broadcasts VFX/state.</summary>
	internal void ExecuteFireServer(Vector3 origin, Vector3 direction) {
		if (!GameManager.RunSimulation
			|| Time.time < _nextFireTime
			|| !WeaponEnvironmentHelper.CanFireWeapon(RootParentHuman, origin)) {
			return;
		}
		PistolMagazine mag = Magazine;
		if (!mag.IsAlive() || !mag.ConsumeRound()) {
			return;
		}

		_nextFireTime = Time.time + FireCooldownSeconds;
		bool lockOpen = !mag.HasRounds;
		_slideLockedOpen = lockOpen;
		PistolRecoilDriver.TriggerSlideCycle(this, lockOpen);

		PistolBallistics.SimulateShot(this, origin, direction, out Vector3[] tracePoints, out byte[] impactKinds);
		PistolEffects.PlayShotEffects(this, tracePoints, impactKinds);
		PistolNetwork.BroadcastFireResult(this, tracePoints, impactKinds, mag.RoundsRemaining);
	}

	/// <summary>Applies a host-broadcast shot, slide cycle, casing ejection, and tracer effects on a multiplayer client.</summary>
	internal void ApplySyncedFire(Vector3[] tracePoints, byte[] impactKinds, int roundsRemaining) {
		if (Magazine.IsAlive()) {
			Magazine.ApplySyncedRounds(roundsRemaining);
		}
		bool lockOpen = roundsRemaining <= 0;
		_slideLockedOpen = lockOpen;
		PistolRecoilDriver.TriggerSlideCycle(this, lockOpen);
		PistolEffects.PlayShotEffects(this, tracePoints, impactKinds);
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText() ?? new StringBuilder();
		PistolMagazine mag = Magazine;
		sb.AppendLine(mag.IsAlive() ? $"Magazine: {mag.RoundsRemaining}/{PistolMagazine.MaxRounds}" : "No magazine");
		return sb;
	}

	/// <summary>Computes the world-space position of the pistol's muzzle bore.</summary>
	public Vector3 MuzzleInWorld() => ThingTransform.TransformPoint(MuzzleLocalOffset);

	/// <summary>Updates the slide lock-open flag and snaps the slide mesh to its resting position.</summary>
	private void SetSlideLockedOpen(bool lockedOpen) {
		_slideLockedOpen = lockedOpen;
		PistolRecoilDriver.ApplySlideRestingState(this, lockedOpen);
	}
}
