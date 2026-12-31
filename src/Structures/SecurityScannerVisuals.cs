// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using AuthorisedPersonnel.Prefabs;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Structures;

/// <summary>Operating state of a <see cref="SecurityScanner"/>.</summary>
public enum SecurityScannerState : byte {
	/// <summary>Ready for the next scan.</summary>
	Idle = 0,
	/// <summary>Actively sweeping subject: head sweeping down and up.</summary>
	Scanning = 1,
	/// <summary>No contraband detected.</summary>
	Clear = 2,
	/// <summary>Contraband detected.</summary>
	Contraband = 3
}

/// <summary>
/// Animates the sweeping x-ray head and scan illumination of a <see cref="SecurityScanner"/>,
/// and plays scan/pass/fail audio cues. Headless-safe.
/// </summary>
internal sealed class SecurityScannerVisuals : IDisposable {
	private const int SampleRate = 44100;

	private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
	private static readonly Color RedOn = new(2.0f, 0.12f, 0.08f, 1f);
	private static readonly Color GreenOn = new(0.12f, 1.9f, 0.25f, 1f);
	private static readonly Color LightOff = Color.black;

	private static AudioClip _clearClip;
	private static AudioClip _alertClip;
	private static AudioClip _scanBeepClip;

	private readonly Transform _head;
	private readonly Vector3 _headTop;
	private readonly Vector3 _headBottom;
	private readonly Light _scanLight;
	private readonly Light _greenBeaconLight;
	private readonly Light _redBeaconLight;
	private readonly Material _greenBeaconMat;
	private readonly Material _redBeaconMat;
	private readonly AudioSource _scanLoopSource;

	private bool _lastGreenLit;
	private bool _lastRedLit;

	/// <summary>Binds the sweeping head, status beacons, scan light, and operating audio loop under <paramref name="root"/>.</summary>
	public SecurityScannerVisuals(Transform root) {
		_head = PrefabRegistryHelper.FindChildByNames(root, "ScannerHead");
		Transform headBot = PrefabRegistryHelper.FindChildByNames(root, "ScannerBottom");

		if (_head != null) {
			_headTop = _head.localPosition;
			_headBottom = headBot != null ? headBot.localPosition : _headTop + Vector3.down * 1.6f;
		}

		if (!PrefabRegistryHelper.IsHeadless) {
			_scanLight = CreateScanHeadLight(_head ?? root);
			BindBeacon(_head, "ScannerBeaconGreen", "BeaconGlassGreen", new Color(0.14f, 0.95f, 0.25f), out _greenBeaconMat, out _greenBeaconLight);
			BindBeacon(_head, "ScannerBeaconRed", "BeaconGlassRed", new Color(0.95f, 0.14f, 0.10f), out _redBeaconMat, out _redBeaconLight);
			_scanLoopSource = SecurityScannerAudio.CreateScanLoopSource(root);
		}
	}

	/// <summary>Updates head sweep position, status beacons, scan light, and operating loop audio each frame.</summary>
	public void Update(SecurityScannerState state, bool powered, float scanProgress01) {
		bool scanning = powered && state == SecurityScannerState.Scanning;

		if (_head != null) {
			float linearT = scanning ? 1f - Mathf.Abs(scanProgress01 * 2f - 1f) : 0f;
			float headT = Mathf.SmoothStep(0f, 1f, linearT);
			_head.localPosition = Vector3.Lerp(_headTop, _headBottom, headT);
		}

		if (_scanLight != null) {
			_scanLight.enabled = scanning;
		}

		bool blinkOn = scanning && Mathf.Sin(Time.time * 14f) > 0f;
		bool redLit = powered && (state == SecurityScannerState.Contraband || blinkOn);
		bool greenLit = powered && state == SecurityScannerState.Clear;
		ApplyBeaconState(redLit, ref _lastRedLit, _redBeaconMat, _redBeaconLight, RedOn);
		ApplyBeaconState(greenLit, ref _lastGreenLit, _greenBeaconMat, _greenBeaconLight, GreenOn);

		SecurityScannerAudio.UpdateScanLoop(_scanLoopSource, scanning);
	}

	/// <summary>Plays the appropriate audio cue for a state transition.</summary>
	public static void PlayStateCue(SecurityScannerState nextState, Vector3 worldPos) {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}
		AudioClip clip = nextState switch {
			SecurityScannerState.Scanning => GetOrCreateScanBeep(),
			SecurityScannerState.Clear => GetOrCreateClearClip(),
			SecurityScannerState.Contraband => GetOrCreateAlertClip(),
			_ => null
		};
		if (clip == null) {
			return;
		}
		SpatialAudioHelper.PlayOneShot(clip, worldPos, volume: 0.55f, minDistance: 2f, maxDistance: 16f, objectName: "AuthorisedPersonnel_ScannerSfx");
	}

	/// <summary>Disposes static synthesised audio clips on <c>Prefab.Clear</c>.</summary>
	public static void ResetStatic() {
		ThingLifetime.DestroyAsset(ref _clearClip);
		ThingLifetime.DestroyAsset(ref _alertClip);
		ThingLifetime.DestroyAsset(ref _scanBeepClip);
		SecurityScannerAudio.Reset();
	}

	/// <inheritdoc />
	public void Dispose() {
		if (_scanLoopSource != null) {
			_scanLoopSource.Stop();
			Object.Destroy(_scanLoopSource.gameObject);
		}
		if (_scanLight != null) {
			Object.Destroy(_scanLight.gameObject);
		}
		if (_greenBeaconLight != null) Object.Destroy(_greenBeaconLight.gameObject);
		if (_redBeaconLight != null) Object.Destroy(_redBeaconLight.gameObject);
		if (_greenBeaconMat != null) Object.Destroy(_greenBeaconMat);
		if (_redBeaconMat != null) Object.Destroy(_redBeaconMat);
	}

	/// <summary>Updates emission colour and point light activation on a status beacon only when its lit state changes.</summary>
	private static void ApplyBeaconState(bool lit, ref bool lastLit, Material mat, Light light, Color onColor) {
		if (lit == lastLit) {
			return;
		}
		lastLit = lit;
		if (mat != null) {
			mat.SetColor(EmissionColorId, lit ? onColor : LightOff);
		}
		if (light != null) {
			light.enabled = lit;
		}
	}

	/// <summary>Replaces the named beacon glass submesh material on <paramref name="head"/> with a per-instance emissive material and point light.</summary>
	private static void BindBeacon(
		Transform head,
		string beaconName,
		string materialToken,
		Color tint,
		out Material mat,
		out Light ptLight
	) {
		mat = null;
		ptLight = null;
		if (head == null) {
			return;
		}
		MeshRenderer mr = head.GetComponent<MeshRenderer>();
		MeshFilter mf = head.GetComponent<MeshFilter>();
		if (mr == null || mf == null || mf.sharedMesh == null) {
			return;
		}

		Material[] mats = mr.sharedMaterials;
		int slotIdx = FindMaterialSlotIndex(mats, materialToken);
		if (slotIdx < 0) {
			return;
		}

		mat = SecurityScannerMaterials.CreateBeaconGlassMaterial($"AuthorisedPersonnel_{beaconName}Mat", tint);
		if (mat != null) {
			Material[] updated = (Material[])mats.Clone();
			updated[slotIdx] = mat;
			mr.sharedMaterials = updated;
		}

		Vector3 centroid = ComputeSubmeshCentroid(mf.sharedMesh, slotIdx);
		// Offset slightly outward from the angled left bevel face so the point light clears the dome cleanly.
		Vector3 lightPos = centroid + new Vector3(-0.045f, 0f, -0.045f);
		ptLight = CreateBeaconPointLight(head, beaconName, lightPos, tint);
	}

	/// <summary>Finds the material slot index whose name contains <paramref name="token"/>.</summary>
	private static int FindMaterialSlotIndex(Material[] mats, string token) {
		if (mats == null || string.IsNullOrEmpty(token)) {
			return -1;
		}
		for (int i = 0; i < mats.Length; i++) {
			if (mats[i] != null && mats[i].name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) {
				return i;
			}
		}
		return -1;
	}

	/// <summary>Computes the average vertex position of <paramref name="subMeshIndex"/> to anchor its point light.</summary>
	private static Vector3 ComputeSubmeshCentroid(Mesh mesh, int subMeshIndex) {
		if (mesh == null || subMeshIndex < 0 || subMeshIndex >= mesh.subMeshCount) {
			return Vector3.zero;
		}
		int[] tris = mesh.GetTriangles(subMeshIndex);
		Vector3[] verts = mesh.vertices;
		if (tris == null || tris.Length == 0 || verts == null || verts.Length == 0) {
			return Vector3.zero;
		}
		Vector3 sum = Vector3.zero;
		for (int i = 0; i < tris.Length; i++) {
			sum += verts[tris[i]];
		}
		return sum / tris.Length;
	}

	/// <summary>Creates a shadowless point light child attached to a status beacon dome.</summary>
	private static Light CreateBeaconPointLight(Transform parent, string beaconName, Vector3 localPos, Color tint) {
		GameObject lightGo = new($"{beaconName}_PointLight");
		lightGo.transform.SetParent(parent, false);
		lightGo.transform.localPosition = localPos;
		Light ptLight = lightGo.AddComponent<Light>();
		ptLight.type = LightType.Point;
		ptLight.color = tint;
		ptLight.range = 1.4f;
		ptLight.intensity = 1.1f;
		ptLight.shadows = LightShadows.None;
		ptLight.enabled = false;
		return ptLight;
	}

	/// <summary>Creates the warm amber point light mounted on the sweeping scanner head.</summary>
	private static Light CreateScanHeadLight(Transform parent) {
		if (parent == null) {
			return null;
		}
		GameObject go = new("ScannerHeadLight");
		go.transform.SetParent(parent, false);
		go.transform.localPosition = new Vector3(0f, 0f, -0.35f);
		Light light = go.AddComponent<Light>();
		light.type = LightType.Point;
		light.color = new Color(0.95f, 0.52f, 0.18f, 1f);
		light.range = 2.6f;
		light.intensity = 1.25f;
		light.shadows = LightShadows.None;
		light.enabled = false;
		return light;
	}

	/// <summary>Synthesises and caches the ascending two-tone clear chime.</summary>
	private static AudioClip GetOrCreateClearClip() {
		if (_clearClip != null) return _clearClip;
		int count = (int)(SampleRate * 0.28f);
		float[] data = new float[count];
		for (int i = 0; i < count; i++) {
			float t = i / (float)SampleRate;
			float freq = t < 0.12f ? 880f : 1320f;
			float env = Mathf.Sin(Mathf.PI * (i / (float)count));
			data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.55f;
		}
		_clearClip = AudioClip.Create("AuthorisedPersonnel_ScannerClear", count, 1, SampleRate, false);
		_clearClip.SetData(data, 0);
		return _clearClip;
	}

	/// <summary>Synthesises and caches the double-pulse contraband alarm buzz.</summary>
	private static AudioClip GetOrCreateAlertClip() {
		if (_alertClip != null) return _alertClip;
		int count = (int)(SampleRate * 0.45f);
		float[] data = new float[count];
		for (int i = 0; i < count; i++) {
			float t = i / (float)SampleRate;
			bool on = (t < 0.18f) || (t > 0.24f);
			float env = on ? 0.50f : 0f;
			data[i] = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 340f * t)) * env * 0.5f;
		}
		_alertClip = AudioClip.Create("AuthorisedPersonnel_ScannerAlert", count, 1, SampleRate, false);
		_alertClip.SetData(data, 0);
		return _alertClip;
	}

	/// <summary>Synthesises and caches the short beep played when a sweep starts.</summary>
	private static AudioClip GetOrCreateScanBeep() {
		if (_scanBeepClip != null) return _scanBeepClip;
		int count = (int)(SampleRate * 0.12f);
		float[] data = new float[count];
		for (int i = 0; i < count; i++) {
			float t = i / (float)SampleRate;
			float env = Mathf.Sin(Mathf.PI * (i / (float)count));
			data[i] = Mathf.Sin(2f * Mathf.PI * 660f * t) * env * 0.45f;
		}
		_scanBeepClip = AudioClip.Create("AuthorisedPersonnel_ScannerStart", count, 1, SampleRate, false);
		_scanBeepClip.SetData(data, 0);
		return _scanBeepClip;
	}
}

/// <summary>
/// Audio helper for <see cref="SecurityScanner"/> playing the embedded
/// Echoes machine operating loop (<c>scanner_scan_loop.wav</c>).
/// </summary>
internal static class SecurityScannerAudio {
	private static AudioClip _scanLoopClip;

	/// <summary>Creates a looping 3D <see cref="AudioSource"/> child for the scanner operating hum.</summary>
	public static AudioSource CreateScanLoopSource(Transform parent) {
		if (parent == null) {
			return null;
		}
		SpatialAudioOptions options = SpatialAudioOptions.CreateDefault(minDistance: 1.5f, maxDistance: 14f, volume: 0.55f);
		options.LocalPosition = new Vector3(0f, 0f, -0.35f);
		options.MixerGroup = AudioMixerHelper.Master;
		return SpatialAudioHelper.CreateLoopingSource(parent, "ScannerOperatingLoopSfx", options);
	}

	/// <summary>Starts or stops the scanner's operating loop audio cleanly.</summary>
	public static void UpdateScanLoop(AudioSource src, bool shouldPlay) {
		if (src == null) {
			return;
		}
		if (shouldPlay) {
			if (src.clip == null) {
				_scanLoopClip ??= EquipmentTextureHelper.LoadAudioClip("scanner_scan_loop");
				src.clip = _scanLoopClip;
			}
			if (src.clip != null && !src.isPlaying) {
				src.Play();
			}
		} else if (src.isPlaying) {
			src.Stop();
		}
	}

	/// <summary>Clears cached clip references on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		_scanLoopClip = null;
	}
}
