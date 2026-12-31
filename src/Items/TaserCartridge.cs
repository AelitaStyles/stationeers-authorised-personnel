// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Save data for <see cref="TaserCartridge"/>.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;TaserCartridgeSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(TaserCartridgeSaveData))]
public class TaserCartridgeSaveData : DynamicThingSaveData {
	/// <summary>Remaining probe shots (<c>0..5</c>).</summary>
	[XmlElement]
	public int ShotsRemaining { get; set; } = TaserCartridge.MaxShots;
}

/// <summary>
/// Five-shot replaceable probe cartridge for <see cref="Taser"/>.
/// Snaps visibly onto the front of the Taser and persists remaining probe count across saves and multiplayer.
/// </summary>
public class TaserCartridge : Item {
	/// <summary>Maximum number of probe shots per fresh cartridge.</summary>
	public const int MaxShots = 5;

	private volatile int _shotsRemaining = MaxShots;

	/// <summary>Remaining probe shots (<c>0..5</c>).</summary>
	public int ShotsRemaining => _shotsRemaining;

	/// <summary>Whether this cartridge has at least one probe shot left.</summary>
	public bool HasShots => _shotsRemaining > 0;

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
	}

	/// <summary>Consumes one probe shot on the simulation host. Returns <c>false</c> if already empty.</summary>
	public bool ConsumeShot() {
		if (_shotsRemaining <= 0) {
			return false;
		}
		_shotsRemaining--;
		return true;
	}

	/// <summary>Applies a server-synced shot count on a multiplayer client.</summary>
	internal void ApplySyncedShots(int shots) {
		if (shots < 0) {
			_shotsRemaining = 0;
		} else if (shots > MaxShots) {
			_shotsRemaining = MaxShots;
		} else {
			_shotsRemaining = shots;
		}
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText() ?? new StringBuilder();
		sb.AppendLine($"Probes: {_shotsRemaining}/{MaxShots}");
		return sb;
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData data = new TaserCartridgeSaveData();
		InitialiseSaveData(ref data);
		return data;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is TaserCartridgeSaveData cartData) {
			cartData.ShotsRemaining = _shotsRemaining;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData saveData) {
		base.DeserializeSave(saveData);
		if (saveData is TaserCartridgeSaveData cartData) {
			ApplySyncedShots(cartData.ShotsRemaining);
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteInt32(_shotsRemaining);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		ApplySyncedShots(reader.ReadInt32());
	}
}
