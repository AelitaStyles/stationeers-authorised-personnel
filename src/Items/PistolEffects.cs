// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using AuthorisedPersonnel.Prefabs;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Items;

/// <summary>Kind of ballistic surface impact for audio/visual feedback.</summary>
internal enum BulletImpactKind : byte {
	/// <summary>No surface struck within segment range.</summary>
	None = 0,
	/// <summary>Solid metallic or structural impact.</summary>
	Metal = 1,
	/// <summary>Glass or window impact.</summary>
	Glass = 2,
	/// <summary>Grazing metallic ricochet.</summary>
	Ricochet = 3,
	/// <summary>Direct hit on a human target.</summary>
	Flesh = 4
}

/// <summary>
/// Ballistic VFX (muzzle flash, tracer streaks, ricochet sparks) and weapon SFX
/// for <see cref="SecurityPistol"/>. Headless-safe and acoustic-pressure-scaled.
/// </summary>
internal static class PistolEffects {
	private static readonly string[] ShotStems = { "pistol_shot_1", "pistol_shot_2", "pistol_shot_3" };
	private static readonly string[] RicochetStems = { "pistol_ricochet_1", "pistol_ricochet_2", "pistol_ricochet_3" };
	private static readonly string[] MetalStems = { "pistol_impact_metal_1", "pistol_impact_metal_2" };
	private static readonly string[] GlassStems = { "pistol_impact_glass_1", "pistol_impact_glass_2" };

	private static AudioClip[] _shotClips;
	private static AudioClip[] _ricochetClips;
	private static AudioClip[] _metalClips;
	private static AudioClip[] _glassClips;
	private static AudioClip _dryFireClip;
	private static AudioClip _reloadClip;
	private static Material _tracerMaterial;
	private static bool _loaded;

	/// <summary>Plays gunshot audio, muzzle flash, brass casing ejection, tracer segments, and impact audio.</summary>
	public static void PlayShotEffects(SecurityPistol pistol, Vector3[] tracePoints, byte[] impactKinds) {
		if (PrefabRegistryHelper.IsHeadless || tracePoints == null || tracePoints.Length < 2) {
			return;
		}

		PistolCasingEjector.Spawn(pistol);
		EnsureLoaded();
		Vector3 muzzle = tracePoints[0];
		float muzzleScale = WeaponEnvironmentHelper.GetAcousticVolumeScale(muzzle);
		SpatialAudioHelper.PlayRandom(_shotClips, muzzle, volume: 1.0f * muzzleScale, minDistance: 2.5f, maxDistance: 48f, pitchMin: 0.93f, pitchMax: 1.04f, objectName: "AuthorisedPersonnel_PistolSfx");
		SpawnFlashLight(muzzle, new Color(1f, 0.72f, 0.28f), range: 6.5f, intensity: 5.8f, lifetime: 0.065f);

		for (int i = 0; i < tracePoints.Length - 1; i++) {
			SpawnTracer(tracePoints[i], tracePoints[i + 1], isBounce: i > 0);
		}

		if (impactKinds == null) {
			return;
		}
		int count = Math.Min(impactKinds.Length, tracePoints.Length - 1);
		for (int i = 0; i < count; i++) {
			PlayImpactEffect(tracePoints[i + 1], (BulletImpactKind)impactKinds[i]);
		}
	}

	/// <summary>Plays a dry-fire click when pulling the trigger on an empty pistol.</summary>
	public static void PlayDryFire(Vector3 position) {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}
		EnsureLoaded();
		SpatialAudioHelper.PlayOneShot(_dryFireClip, position, volume: 0.50f, minDistance: 2f, maxDistance: 8f, pitchMin: 0.97f, pitchMax: 1.03f, objectName: "AuthorisedPersonnel_PistolSfx");
	}

	/// <summary>Plays magazine insertion audio when reloading a pistol.</summary>
	public static void PlayReload(Vector3 position) {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}
		EnsureLoaded();
		SpatialAudioHelper.PlayOneShot(_reloadClip, position, volume: 0.60f, minDistance: 2f, maxDistance: 10f, pitchMin: 0.96f, pitchMax: 1.04f, objectName: "AuthorisedPersonnel_PistolSfx");
	}

	/// <summary>Clears cached clips and materials on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		_shotClips = null;
		_ricochetClips = null;
		_metalClips = null;
		_glassClips = null;
		_dryFireClip = null;
		_reloadClip = null;
		_loaded = false;
		PistolRecoilDriver.Reset();
		PistolCasingEjector.Reset();
		ThingLifetime.DestroyAsset(ref _tracerMaterial);
	}

	/// <summary>Plays surface-specific impact audio and spark light at <paramref name="point"/>.</summary>
	private static void PlayImpactEffect(Vector3 point, BulletImpactKind kind) {
		float scale = WeaponEnvironmentHelper.GetAcousticVolumeScale(point);
		switch (kind) {
			case BulletImpactKind.Ricochet:
				SpatialAudioHelper.PlayRandom(_ricochetClips, point, volume: 0.70f * scale, minDistance: 2f, maxDistance: 26f, pitchMin: 0.92f, pitchMax: 1.12f, objectName: "AuthorisedPersonnel_PistolSfx");
				SpawnFlashLight(point, new Color(1f, 0.80f, 0.35f), range: 2.5f, intensity: 2.5f, lifetime: 0.06f);
				break;
			case BulletImpactKind.Metal:
				SpatialAudioHelper.PlayRandom(_metalClips, point, volume: 0.65f * scale, minDistance: 2f, maxDistance: 22f, pitchMin: 0.92f, pitchMax: 1.08f, objectName: "AuthorisedPersonnel_PistolSfx");
				SpawnFlashLight(point, new Color(1f, 0.70f, 0.25f), range: 1.8f, intensity: 1.8f, lifetime: 0.045f);
				break;
			case BulletImpactKind.Glass:
				SpatialAudioHelper.PlayRandom(_glassClips, point, volume: 0.72f * scale, minDistance: 2f, maxDistance: 24f, pitchMin: 0.94f, pitchMax: 1.08f, objectName: "AuthorisedPersonnel_PistolSfx");
				break;
		}
	}

	/// <summary>Spawns a short-lived bullet tracer streak between <paramref name="start"/> and <paramref name="end"/>.</summary>
	private static void SpawnTracer(Vector3 start, Vector3 end, bool isBounce) {
		GameObject go = new("AuthorisedPersonnel_BulletTracer");
		LineRenderer lr = go.AddComponent<LineRenderer>();
		lr.sharedMaterial = GetOrCreateTracerMaterial();
		lr.useWorldSpace = true;
		lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		lr.receiveShadows = false;
		lr.startWidth = isBounce ? 0.010f : 0.014f;
		lr.endWidth = 0.005f;
		lr.startColor = isBounce ? new Color(1f, 0.72f, 0.22f, 0.9f) : new Color(1f, 0.92f, 0.62f, 0.95f);
		lr.endColor = new Color(1f, 0.55f, 0.12f, 0.35f);
		lr.positionCount = 2;
		lr.SetPosition(0, start);
		lr.SetPosition(1, end);
		Object.Destroy(go, 0.075f);
	}

	/// <summary>Spawns a brief point-light flash at a muzzle discharge or metallic impact point.</summary>
	private static void SpawnFlashLight(Vector3 pos, Color color, float range, float intensity, float lifetime) {
		GameObject go = new("AuthorisedPersonnel_PistolFlash");
		go.transform.position = pos;
		Light light = go.AddComponent<Light>();
		light.type = LightType.Point;
		light.color = color;
		light.range = range;
		light.intensity = intensity;
		light.shadows = LightShadows.None;
		Object.Destroy(go, lifetime);
	}

	/// <summary>Creates and caches the unlit white material used by bullet tracer streaks.</summary>
	private static Material GetOrCreateTracerMaterial() {
		if (_tracerMaterial != null) {
			return _tracerMaterial;
		}
		Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
		_tracerMaterial = new Material(shader) {
			name = "AuthorisedPersonnel_TracerMat",
			color = Color.white
		};
		return _tracerMaterial;
	}

	/// <summary>Loads all embedded pistol shot, ricochet, impact, dry-fire, and reload audio clips once.</summary>
	private static void EnsureLoaded() {
		if (_loaded) {
			return;
		}
		_loaded = true;
		_shotClips = LoadGroup(ShotStems);
		_ricochetClips = LoadGroup(RicochetStems);
		_metalClips = LoadGroup(MetalStems);
		_glassClips = LoadGroup(GlassStems);
		_dryFireClip = EquipmentTextureHelper.LoadAudioClip("pistol_dry_fire");
		_reloadClip = EquipmentTextureHelper.LoadAudioClip("pistol_reload");
	}

	/// <summary>Loads an array of embedded audio clips by stem.</summary>
	private static AudioClip[] LoadGroup(string[] stems) {
		AudioClip[] clips = new AudioClip[stems.Length];
		for (int i = 0; i < stems.Length; i++) {
			clips[i] = EquipmentTextureHelper.LoadAudioClip(stems[i]);
		}
		return clips;
	}
}
