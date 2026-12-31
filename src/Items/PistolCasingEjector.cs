// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Prefabs;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Lightweight kinematic driver spawning spinning brass <c>FlyoffRound</c> casings out of
/// <see cref="SecurityPistol"/>'s ejection port on each shot, respecting planetary gravity and Zero-G.
/// Headless-safe.
/// </summary>
internal sealed class PistolCasingEjector : MonoBehaviour {
	private const int MaxLiveCasings = 32;
	private const float CasingLifetimeSeconds = 2.4f;
	private const float FadeOutSeconds = 0.35f;
	private const float BounceRestitution = 0.42f;
	private const float BounceFriction = 0.68f;
	private const float CasingRadiusMeters = 0.008f;

	private static readonly SingletonHost<PistolCasingEjector> Host = new("AuthorisedPersonnel_PistolCasingEjector");
	private static readonly System.Random Rng = new();

	/// <summary>Kinematic simulation state for a single ejected brass casing.</summary>
	private struct LiveCasing {
		public GameObject Go;
		public Transform Transform;
		public Vector3 Velocity;
		public Vector3 AngularVelocity;
		public Vector3 Gravity;
		public float Age;
		public bool Resting;
	}

	private readonly List<LiveCasing> _casings = new(MaxLiveCasings);

	/// <summary>Spawns one spinning brass casing from <paramref name="pistol"/>'s ejection chamber.</summary>
	public static void Spawn(SecurityPistol pistol) {
		if (PrefabRegistryHelper.IsHeadless || !pistol.IsAlive()) {
			return;
		}
		if (!PistolPrefabHelper.TryGetFlyoffRoundVisual(out Mesh mesh, out Material brassMat, out Vector3 localOrigin)) {
			return;
		}

		PistolCasingEjector driver = Host.GetOrCreate();
		if (driver == null) {
			return;
		}

		driver.SpawnInternal(pistol, mesh, brassMat, localOrigin);
	}

	/// <summary>Destroys all active casings and tears down the singleton host on <c>Prefab.Clear</c>.</summary>
	public static void Reset() => Host.Destroy();

	/// <summary>Steps ballistic gravity, bouncing, spin, and shrink-out for all active spent casings each frame.</summary>
	private void Update() {
		if (GameManager.IsBatchMode || _casings.Count == 0) {
			return;
		}

		float dt = Mathf.Min(Time.deltaTime, 0.05f);
		for (int i = _casings.Count - 1; i >= 0; i--) {
			LiveCasing c = _casings[i];
			if (c.Go == null) {
				_casings.RemoveAt(i);
				continue;
			}

			c.Age += dt;
			if (c.Age >= CasingLifetimeSeconds) {
				Object.Destroy(c.Go);
				_casings.RemoveAt(i);
				continue;
			}

			StepCasing(ref c, dt);
			_casings[i] = c;
		}
	}

	/// <summary>Destroys all active spent casing objects when the driver is torn down.</summary>
	private void OnDestroy() {
		for (int i = 0; i < _casings.Count; i++) {
			if (_casings[i].Go != null) {
				Object.Destroy(_casings[i].Go);
			}
		}
		_casings.Clear();
		Host.NotifyDestroyed(this);
	}

	/// <summary>Instantiates a spent casing mesh at the pistol's ejection port with randomised outward velocity and spin.</summary>
	private void SpawnInternal(SecurityPistol pistol, Mesh mesh, Material brassMat, Vector3 localOrigin) {
		EvictOldestIfFull();

		Transform tf = pistol.ThingTransform;
		Vector3 spawnPos = tf.TransformPoint(localOrigin);
		Quaternion spawnRot = tf.rotation;

		GameObject go = new("AuthorisedPersonnel_SpentCasing");
		go.transform.SetPositionAndRotation(spawnPos, spawnRot);

		MeshFilter mf = go.AddComponent<MeshFilter>();
		mf.sharedMesh = mesh;
		MeshRenderer mr = go.AddComponent<MeshRenderer>();
		mr.sharedMaterial = brassMat;

		// Pistol local axes in Unity: -X forward, +X rearward, +Y up, +Z right (out the ejection port).
		Vector3 localVel = new(
			NextRange(0.28f, 0.72f),
			NextRange(1.35f, 1.95f),
			NextRange(1.75f, 2.55f)
		);
		Vector3 worldVel = tf.TransformDirection(localVel);
		Vector3 angVel = new(
			NextRange(-780f, 780f),
			NextRange(-520f, 520f),
			NextRange(-1050f, -620f)
		);

		_casings.Add(new LiveCasing {
			Go = go,
			Transform = go.transform,
			Velocity = worldVel,
			AngularVelocity = angVel,
			Gravity = ResolveGravity(pistol),
			Age = 0f,
			Resting = false
		});
	}

	/// <summary>Destroys the oldest active casing when the live pool reaches <see cref="MaxLiveCasings"/>.</summary>
	private void EvictOldestIfFull() {
		if (_casings.Count < MaxLiveCasings) {
			return;
		}
		if (_casings[0].Go != null) {
			Object.Destroy(_casings[0].Go);
		}
		_casings.RemoveAt(0);
	}

	/// <summary>Advances one casing's motion, raycast surface bounce, angular rotation, and end-of-life scale fade.</summary>
	private static void StepCasing(ref LiveCasing c, float dt) {
		if (!c.Resting) {
			c.Velocity += c.Gravity * dt;
			Vector3 pos = c.Transform.position;
			Vector3 step = c.Velocity * dt;
			float dist = step.magnitude;

			if (dist > 0.0005f && Physics.Raycast(pos, step / dist, out RaycastHit hit, dist + CasingRadiusMeters)) {
				c.Transform.position = hit.point + hit.normal * CasingRadiusMeters;
				Vector3 reflected = Vector3.Reflect(c.Velocity, hit.normal);
				Vector3 normalPart = Vector3.Project(reflected, hit.normal) * BounceRestitution;
				Vector3 tangentPart = (reflected - Vector3.Project(reflected, hit.normal)) * BounceFriction;
				c.Velocity = normalPart + tangentPart;
				c.AngularVelocity *= 0.48f;

				if (c.Gravity.sqrMagnitude > 0.01f && c.Velocity.sqrMagnitude < 0.04f) {
					c.Resting = true;
					c.Velocity = Vector3.zero;
					c.AngularVelocity = Vector3.zero;
				}
			} else {
				c.Transform.position = pos + step;
			}

			c.Transform.Rotate(c.AngularVelocity * dt, Space.Self);
		}

		float remaining = CasingLifetimeSeconds - c.Age;
		if (remaining < FadeOutSeconds) {
			float scale = Mathf.Clamp01(remaining / FadeOutSeconds);
			c.Transform.localScale = Vector3.one * scale;
		}
	}

	/// <summary>Resolves the local gravity vector from the shooter's current planetary G-force or Zero-G state.</summary>
	private static Vector3 ResolveGravity(SecurityPistol pistol) {
		Human shooter = pistol.RootParentHuman;
		if (shooter.IsAlive()) {
			if (!shooter.GravityEnabled || shooter.GForce < 0.02f) {
				return Vector3.zero;
			}
			return new Vector3(0f, -9.81f * shooter.GForce, 0f);
		}
		return Physics.gravity;
	}

	/// <summary>Returns a uniform random float in <c>[min, max)</c>.</summary>
	private static float NextRange(float min, float max) =>
		min + (float)Rng.NextDouble() * (max - min);
}
