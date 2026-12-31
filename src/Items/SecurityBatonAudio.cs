// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Prefabs;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Standalone blunt-impact audio player for <see cref="SecurityBaton"/>.
/// Automatically yields when <c>MaydayMedical</c> or <c>DelightfulDiegetics</c> is loaded,
/// since their <c>stationeers-sensorykit</c> runtime already plays <c>brute_hit_1..4.wav</c>
/// on the victim's Brute damage spike (preventing double-played impact audio).
/// </summary>
internal static class SecurityBatonAudio {
	private static readonly string[] ClipStems = {
		"brute_hit_1",
		"brute_hit_2",
		"brute_hit_3",
		"brute_hit_4"
	};

	private static readonly SoftTypeProbe MaydayProbe = new("MaydayMedical.MaydayMedicalPlugin");
	private static readonly SoftTypeProbe DiegeticsProbe = new("DelightfulDiegetics.DelightfulDiegeticsPlugin");

	private static AudioClip[] _clips;
	private static bool _loaded;

	/// <summary>Whether another loaded mod already provides SensoryKit blunt-hit audio.</summary>
	public static bool IsHandledBySensoryKit => MaydayProbe.IsPresent || DiegeticsProbe.IsPresent;

	/// <summary>Plays a 3D blunt-thud clip at <paramref name="target"/> when no SensoryKit host is active.</summary>
	public static void PlayImpactFallback(Human target) {
		if (PrefabRegistryHelper.IsHeadless || !target.IsAlive() || IsHandledBySensoryKit) {
			return;
		}

		EnsureLoaded();
		SpatialAudioHelper.PlayRandom(
			_clips,
			target.Position,
			volume: 0.65f,
			minDistance: 1.5f,
			maxDistance: 14f,
			pitchMin: 0.94f,
			pitchMax: 1.06f,
			objectName: "AuthorisedPersonnel_BatonHitSfx"
		);
	}

	/// <summary>Plays a muted 3D thud at <paramref name="worldPoint"/> when striking a solid surface.</summary>
	public static void PlaySurfaceHit(Vector3 worldPoint) {
		if (PrefabRegistryHelper.IsHeadless) {
			return;
		}

		EnsureLoaded();
		SpatialAudioHelper.PlayRandom(
			_clips,
			worldPoint,
			volume: 0.45f,
			minDistance: 1.5f,
			maxDistance: 12f,
			pitchMin: 0.85f,
			pitchMax: 1.05f,
			objectName: "AuthorisedPersonnel_BatonSurfaceSfx"
		);
	}

	/// <summary>Clears cached clips and soft-probe state on prefab teardown.</summary>
	public static void Reset() {
		_clips = null;
		_loaded = false;
		MaydayProbe.Reset();
		DiegeticsProbe.Reset();
	}

	/// <summary>Disposes assembly-load probes on plugin shutdown.</summary>
	public static void Shutdown() {
		_clips = null;
		_loaded = false;
		MaydayProbe.Dispose();
		DiegeticsProbe.Dispose();
	}

	/// <summary>Loads the embedded blunt-impact audio clips once.</summary>
	private static void EnsureLoaded() {
		if (_loaded) {
			return;
		}
		_loaded = true;
		_clips = new AudioClip[ClipStems.Length];
		for (int i = 0; i < ClipStems.Length; i++) {
			_clips[i] = EquipmentTextureHelper.LoadAudioClip(ClipStems[i]);
		}
	}
}
