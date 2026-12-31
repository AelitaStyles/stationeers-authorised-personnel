// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Xml.Serialization;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using AuthorisedPersonnel.Structures;

namespace AuthorisedPersonnel.UI;

/// <summary>
/// Save data for <see cref="SecurityCheckpointCircuitboard"/>.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;SecurityCheckpointCircuitboardSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(SecurityCheckpointCircuitboardSaveData))]
public class SecurityCheckpointCircuitboardSaveData : CircuitboardSaveData {
	/// <summary>Linked Entry <see cref="Door"/> reference ID.</summary>
	[XmlElement]
	public long EntryDoorId { get; set; }

	/// <summary>Linked Exit <see cref="Door"/> reference ID.</summary>
	[XmlElement]
	public long ExitDoorId { get; set; }

	/// <summary>Linked <see cref="SecurityScanner"/> reference ID.</summary>
	[XmlElement]
	public long ScannerId { get; set; }
}

/// <summary>
/// Console circuitboard persisting linked Entry Door, Exit Door, and <see cref="SecurityScanner"/>
/// IDs across save/load and multiplayer join.
/// </summary>
public class SecurityCheckpointCircuitboard : Circuitboard {
	/// <summary>Linked Entry <see cref="Door"/> reference ID.</summary>
	public long EntryDoorId;

	/// <summary>Linked Exit <see cref="Door"/> reference ID.</summary>
	public long ExitDoorId;

	/// <summary>Linked <see cref="SecurityScanner"/> reference ID.</summary>
	public long ScannerId;

	/// <summary>Updates all three linked device reference IDs atomically.</summary>
	public void ApplyLinks(long entryDoorId, long exitDoorId, long scannerId) {
		EntryDoorId = entryDoorId;
		ExitDoorId = exitDoorId;
		ScannerId = scannerId;
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData data = new SecurityCheckpointCircuitboardSaveData();
		InitialiseSaveData(ref data);
		return data;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is SecurityCheckpointCircuitboardSaveData cpData) {
			cpData.EntryDoorId = EntryDoorId;
			cpData.ExitDoorId = ExitDoorId;
			cpData.ScannerId = ScannerId;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData saveData) {
		base.DeserializeSave(saveData);
		if (saveData is SecurityCheckpointCircuitboardSaveData cpData) {
			EntryDoorId = cpData.EntryDoorId;
			ExitDoorId = cpData.ExitDoorId;
			ScannerId = cpData.ScannerId;
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteInt64(EntryDoorId);
		writer.WriteInt64(ExitDoorId);
		writer.WriteInt64(ScannerId);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		EntryDoorId = reader.ReadInt64();
		ExitDoorId = reader.ReadInt64();
		ScannerId = reader.ReadInt64();
	}
}
