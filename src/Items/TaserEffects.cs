// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Procedural electric arc visuals and synthesised high-voltage SFX for <see cref="Taser"/>.
/// Headless-safe; all Unity resources are cached and disposed on <see cref="Reset"/>.
/// </summary>
internal static class TaserEffects {
	private const int SampleRate = 44100;
	private static readonly System.Random Rng = new();

	private static AudioClip _zapClip;
	private static AudioClip _chargeLoopClip;
	private static Material _arcMaterial;

	/// <summary>Plays twin electric probe arcs, muzzle spark flash, and high-voltage zap SFX from both probe ports to <paramref name="hitPoint"/>.</summary>
	public static void PlayFireEffect(Vector3 leftOrigin, Vector3 rightOrigin, Vector3 hitPoint) {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}

		Vector3 midOrigin = (leftOrigin + rightOrigin) * 0.5f;
		Vector3 spread = (rightOrigin - leftOrigin) * 0.45f;
		SpawnElectricArc(leftOrigin, hitPoint - spread);
		SpawnElectricArc(rightOrigin, hitPoint + spread);
		SpawnMuzzleSparkLight(midOrigin);

		float vol = 0.72f * WeaponEnvironmentHelper.GetAcousticVolumeScale(midOrigin);
		SpatialAudioHelper.PlayOneShot(GetOrCreateZapClip(), midOrigin, volume: vol, minDistance: 1.5f, maxDistance: 16f, pitchMin: 0.94f, pitchMax: 1.08f, objectName: "AuthorisedPersonnel_TaserSfx");
	}

	/// <summary>Creates a looping spatial <see cref="AudioSource"/> loaded with the charge-whine loop clip.</summary>
	internal static AudioSource CreateChargeWhineSource(Transform parent) {
		if (parent == null) {
			return null;
		}
		SpatialAudioOptions options = SpatialAudioOptions.CreateDefault(minDistance: 1.2f, maxDistance: 12f, volume: 1f);
		options.MixerGroup = AudioMixerHelper.Master;
		return SpatialAudioHelper.CreateLoopingSource(
			parent,
			"AuthorisedPersonnel_TaserChargeWhine",
			options,
			GetOrCreateChargeLoopClip()
		);
	}

	/// <summary>Disposes cached synthesised clips and arc material on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		ThingLifetime.DestroyAsset(ref _zapClip);
		ThingLifetime.DestroyAsset(ref _chargeLoopClip);
		ThingLifetime.DestroyAsset(ref _arcMaterial);
	}

	/// <summary>Spawns a short-lived jagged cyan-white electric arc <see cref="LineRenderer"/> between two points.</summary>
	private static void SpawnElectricArc(Vector3 start, Vector3 end) {
		GameObject go = new("AuthorisedPersonnel_TaserArc");
		LineRenderer lr = go.AddComponent<LineRenderer>();
		lr.sharedMaterial = GetOrCreateArcMaterial();
		lr.startWidth = 0.011f;
		lr.endWidth = 0.007f;
		lr.useWorldSpace = true;
		lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		lr.receiveShadows = false;

		Color cyan = new(0.55f, 0.92f, 1f, 1f);
		Color white = new(0.95f, 0.98f, 1f, 1f);
		lr.startColor = white;
		lr.endColor = cyan;

		const int segments = 10;
		lr.positionCount = segments + 1;
		for (int i = 0; i <= segments; i++) {
			float t = i / (float)segments;
			Vector3 pt = Vector3.Lerp(start, end, t);
			if (i > 0 && i < segments) {
				pt += new Vector3(
					(float)(Rng.NextDouble() - 0.5) * 0.05f,
					(float)(Rng.NextDouble() - 0.5) * 0.05f,
					(float)(Rng.NextDouble() - 0.5) * 0.05f
				);
			}
			lr.SetPosition(i, pt);
		}

		Object.Destroy(go, 0.20f);
	}

	/// <summary>Spawns a brief point-light spark flash at the taser muzzle.</summary>
	private static void SpawnMuzzleSparkLight(Vector3 pos) {
		GameObject go = new("AuthorisedPersonnel_TaserFlash");
		go.transform.position = pos;
		Light light = go.AddComponent<Light>();
		light.type = LightType.Point;
		light.color = new Color(0.55f, 0.88f, 1f, 1f);
		light.range = 2.4f;
		light.intensity = 2.2f;
		light.shadows = LightShadows.None;
		Object.Destroy(go, 0.09f);
	}

	/// <summary>Creates and caches the unlit cyan material used by taser electric arcs.</summary>
	private static Material GetOrCreateArcMaterial() {
		if (_arcMaterial != null) {
			return _arcMaterial;
		}
		Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
		_arcMaterial = new Material(shader) {
			name = "AuthorisedPersonnel_TaserArcMat",
			color = new Color(0.65f, 0.95f, 1f, 1f)
		};
		return _arcMaterial;
	}

	/// <summary>Synthesises and caches the high-voltage crackle/buzz discharge sound clip.</summary>
	private static AudioClip GetOrCreateZapClip() {
		if (_zapClip != null) {
			return _zapClip;
		}

		int sampleCount = (int)(SampleRate * 0.30f);
		float[] data = new float[sampleCount];
		System.Random synthRng = new(104729);
		for (int i = 0; i < sampleCount; i++) {
			float t = i / (float)SampleRate;
			float env = Mathf.Exp(-t * 8.5f);
			// High-voltage 110 Hz arc pulse + sharp noise crackle
			float pulse = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 110f * t));
			float buzz = Mathf.Sin(2f * Mathf.PI * 440f * t) * 0.35f;
			float crackle = (float)(synthRng.NextDouble() * 2.0 - 1.0) * 0.75f;
			data[i] = Mathf.Clamp((pulse * 0.45f + buzz + crackle) * env, -1f, 1f);
		}

		_zapClip = AudioClip.Create("AuthorisedPersonnel_TaserZap", sampleCount, 1, SampleRate, stream: false);
		_zapClip.SetData(data, 0);
		return _zapClip;
	}

	/// <summary>
	/// Synthesises a seamless periodic 1 kHz flyback-inductor tone with soft 2nd/3rd harmonics
	/// and subtle converter ripple so pitch modulation sweeps cleanly without loop clicks.
	/// </summary>
	private static AudioClip GetOrCreateChargeLoopClip() {
		if (_chargeLoopClip != null) {
			return _chargeLoopClip;
		}

		// 4410 samples = 0.1 s at 44.1 kHz -> exact 100 cycles at 1000 Hz and 12 cycles at 120 Hz.
		const int sampleCount = 4410;
		const float baseFreq = 1000f;
		float[] data = new float[sampleCount];
		for (int i = 0; i < sampleCount; i++) {
			float t = i / (float)SampleRate;
			float ripple = 1f + 0.05f * Mathf.Sin(2f * Mathf.PI * 120f * t);
			float tone = Mathf.Sin(2f * Mathf.PI * baseFreq * t) * 0.58f
				+ Mathf.Sin(2f * Mathf.PI * (baseFreq * 2f) * t) * 0.24f
				+ Mathf.Sin(2f * Mathf.PI * (baseFreq * 3f) * t) * 0.10f;
			data[i] = Mathf.Clamp(tone * ripple, -1f, 1f);
		}

		_chargeLoopClip = AudioClip.Create("AuthorisedPersonnel_TaserChargeLoop", sampleCount, 1, SampleRate, stream: false);
		_chargeLoopClip.SetData(data, 0);
		return _chargeLoopClip;
	}
}

/// <summary>
/// Per-taser looping capacitor whine controller that smoothly sweeps pitch across
/// the 0.5 s simulation power ticks and stops immediately once full or switched off.
/// </summary>
internal sealed class TaserChargeWhine : IDisposable {
	private readonly Transform _parent;
	private AudioSource _source;
	private float _smoothedCharge;

	/// <summary>Creates a charge-whine controller attached under <paramref name="parent"/>.</summary>
	public TaserChargeWhine(Transform parent) {
		_parent = parent;
	}

	/// <summary>Advances the smoothed charge pitch and plays or stops the whine loop.</summary>
	public void Update(Vector3 worldPos, bool isCharging, float simCharge01, float chargeStepPerTick, float dt) {
		if (!isCharging) {
			_smoothedCharge = simCharge01;
			if (_source != null && _source.isPlaying) {
				_source.Stop();
			}
			return;
		}

		if (simCharge01 < _smoothedCharge - 0.05f) {
			_smoothedCharge = simCharge01;
		} else {
			// Glide smoothly across the 0.5 s simulation power ticks so the pitch sweeps continuously.
			float ceiling = Mathf.Min(1f, simCharge01 + chargeStepPerTick);
			_smoothedCharge = Mathf.Min(ceiling, _smoothedCharge + (chargeStepPerTick * 2f) * dt);
		}

		_source ??= TaserEffects.CreateChargeWhineSource(_parent);
		if (_source == null) {
			return;
		}

		float clamped = Mathf.Clamp01(_smoothedCharge);
		// RC-style asymptotic boost-converter sweep from ~850 Hz up to ~3.6 kHz.
		_source.pitch = Mathf.Lerp(0.85f, 3.60f, Mathf.Pow(clamped, 0.72f));
		float env = Mathf.Clamp01(clamped / 0.06f) * Mathf.Lerp(1f, 0.85f, clamped);
		_source.volume = 0.22f * env * WeaponEnvironmentHelper.GetAcousticVolumeScale(worldPos);
		if (!_source.isPlaying) {
			_source.Play();
		}
	}

	/// <inheritdoc />
	public void Dispose() {
		if (_source != null) {
			_source.Stop();
			Object.Destroy(_source.gameObject);
			_source = null;
		}
	}
}
