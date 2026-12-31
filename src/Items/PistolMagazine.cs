// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Save data for <see cref="PistolMagazine"/>.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;PistolMagazineSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(PistolMagazineSaveData))]
public class PistolMagazineSaveData : DynamicThingSaveData {
	/// <summary>Remaining rounds in this magazine (<c>0..18</c>).</summary>
	[XmlElement]
	public int RoundsRemaining { get; set; } = PistolMagazine.MaxRounds;
}

/// <summary>
/// Replaceable 18-round magazine for <see cref="SecurityPistol"/>.
/// Persists remaining round count across saves and multiplayer sync, and hides individual
/// physical round meshes from the bottom of the stack upward as rounds are fired.
/// </summary>
public class PistolMagazine : Item {
	/// <summary>Maximum round capacity of a fresh magazine.</summary>
	public const int MaxRounds = 18;

	private volatile int _roundsRemaining = MaxRounds;
	private GameObject[] _roundVisuals;
	private int _lastRenderedRounds = -1;

	/// <summary>Remaining rounds (<c>0..18</c>).</summary>
	public int RoundsRemaining => _roundsRemaining;

	/// <summary>Whether this magazine has at least one round left.</summary>
	public bool HasRounds => _roundsRemaining > 0;

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
	}

	/// <inheritdoc />
	public override void Start() {
		base.Start();
		SyncRoundVisuals();
	}

	/// <summary>Applies any round-count change to the physical round meshes on the main thread.</summary>
	protected virtual void Update() {
		if (!GameManager.IsBatchMode && _lastRenderedRounds != _roundsRemaining) {
			SyncRoundVisuals();
		}
	}

	/// <summary>Consumes one round on the simulation host. Returns <c>false</c> if empty.</summary>
	public bool ConsumeRound() {
		if (_roundsRemaining <= 0) {
			return false;
		}
		_roundsRemaining--;
		return true;
	}

	/// <summary>Applies a server-synced round count on a multiplayer client.</summary>
	internal void ApplySyncedRounds(int rounds) {
		if (rounds < 0) {
			_roundsRemaining = 0;
		} else if (rounds > MaxRounds) {
			_roundsRemaining = MaxRounds;
		} else {
			_roundsRemaining = rounds;
		}
	}

	/// <summary>Toggles individual physical cartridge round meshes so spent rounds disappear from the bottom up.</summary>
	private void SyncRoundVisuals() {
		if (GameManager.IsBatchMode) {
			return;
		}
		_roundVisuals ??= CollectRoundVisuals(transform);
		int count = _roundsRemaining;
		_lastRenderedRounds = count;
		for (int i = 0; i < _roundVisuals.Length; i++) {
			GameObject round = _roundVisuals[i];
			if (round != null) {
				bool visible = i < count;
				if (round.activeSelf != visible) {
					round.SetActive(visible);
				}
			}
		}
	}

	/// <summary>
	/// Finds all physical <c>Round</c> child meshes ordered from top (<c>Round</c>) to bottom (<c>Round.017</c>)
	/// so bottom rounds disappear first as the spring pushes the remaining stack up.
	/// </summary>
	private static GameObject[] CollectRoundVisuals(Transform root) {
		List<(int order, GameObject go)> found = new();
		foreach (Transform tf in root.GetComponentsInChildren<Transform>(includeInactive: true)) {
			if (tf != null && TryParseRoundIndex(tf.name, out int idx)) {
				found.Add((idx, tf.gameObject));
			}
		}
		found.Sort((a, b) => a.order.CompareTo(b.order));
		GameObject[] result = new GameObject[found.Count];
		for (int i = 0; i < found.Count; i++) {
			result[i] = found[i].go;
		}
		return result;
	}

	/// <summary>Parses a <c>Round</c> or <c>Round.NNN</c> Blender child name into its 0-based stack index.</summary>
	private static bool TryParseRoundIndex(string name, out int index) {
		index = -1;
		if (string.IsNullOrEmpty(name)) {
			return false;
		}
		if (string.Equals(name, "Round", StringComparison.OrdinalIgnoreCase)) {
			index = 0;
			return true;
		}
		const string prefix = "Round.";
		if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
			return false;
		}
		return int.TryParse(name.Substring(prefix.Length), out index) && index > 0;
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText() ?? new StringBuilder();
		sb.AppendLine($"Rounds: {_roundsRemaining}/{MaxRounds}");
		return sb;
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData data = new PistolMagazineSaveData();
		InitialiseSaveData(ref data);
		return data;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is PistolMagazineSaveData magData) {
			magData.RoundsRemaining = _roundsRemaining;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData saveData) {
		base.DeserializeSave(saveData);
		if (saveData is PistolMagazineSaveData magData) {
			ApplySyncedRounds(magData.RoundsRemaining);
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteInt32(_roundsRemaining);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		ApplySyncedRounds(reader.ReadInt32());
	}
}
