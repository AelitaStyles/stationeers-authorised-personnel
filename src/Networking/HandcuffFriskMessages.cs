// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Api;
using AuthorisedPersonnel.Restraints;
using AuthorisedPersonnel.UI;
using Cysharp.Threading.Tasks;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace AuthorisedPersonnel.Networking;

/// <summary>One-way notification indicating an officer started or stopped frisking a cuffed player.</summary>
public sealed class HandcuffFriskProgressMessage : INetworkMessage {
	/// <summary>Reference ID of the restrained target.</summary>
	public long TargetHumanId { get; set; }

	/// <summary><c>true</c> while the officer is holding frisk; <c>false</c> when finished or cancelled.</summary>
	public bool IsActive { get; set; }

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(TargetHumanId);
		writer.WriteBoolean(IsActive);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		TargetHumanId = reader.ReadInt64();
		IsActive = reader.ReadBoolean();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (NetworkManager.IsServer) {
			RelayToTarget(clientId);
		} else {
			HandcuffFriskClient.ApplyBeingFriskedStatus(TargetHumanId, IsActive);
		}
	}

	/// <summary>Validates sender reach and frisk eligibility on the host before forwarding the alert to the restrained target.</summary>
	private void RelayToTarget(long senderClientId) {
		if (!ThingLifetime.TryFindAlive(TargetHumanId, out Human target)) {
			return;
		}
		bool allow = IsActive
			&& HeldItemValidation.TryResolveAliveSender(senderClientId, out Human sender)
			&& HandcuffFriskEngine.CanFrisk(sender, target);
		HandcuffFriskNetwork.SendBeingFriskedStatus(target, allow);
	}
}

/// <summary>
/// Request/response RPC for executing a completed pat-down on a cuffed player and returning the
/// confiscation summary and remaining discovered items directly to the calling officer.
/// </summary>
public sealed class HandcuffFriskRequestRpc : INetworkRPC {
	/// <summary>Reference ID of the restrained target.</summary>
	public long TargetHumanId { get; set; }

	/// <summary>Reference ID of a container held in the officer's active hand, or <c>0</c>.</summary>
	public long ContainerItemId { get; set; }

	/// <summary>Outcome populated on the server and returned to the calling client, or <c>null</c> if rejected.</summary>
	internal FriskOutcome Outcome { get; private set; }

	/// <inheritdoc />
	public void SerializeCall(RocketBinaryWriter writer) {
		writer.WriteInt64(TargetHumanId);
		writer.WriteInt64(ContainerItemId);
	}

	/// <inheritdoc />
	public void DeserializeCall(RocketBinaryReader reader) {
		TargetHumanId = reader.ReadInt64();
		ContainerItemId = reader.ReadInt64();
	}

	/// <inheritdoc />
	public UniTask ProcessCall(long clientId) {
		Outcome = null;
		if (!NetworkManager.IsServer
			|| TargetHumanId <= 0L
			|| !HeldItemValidation.TryResolveAliveSender(clientId, out Human officer)
			|| !ThingLifetime.TryFindAlive(TargetHumanId, out Human target)) {
			return UniTask.CompletedTask;
		}

		HandcuffFriskNetwork.SendBeingFriskedStatus(target, active: false);
		DynamicThing container = ContainerItemId > 0L && ThingLifetime.TryFindAlive(ContainerItemId, out DynamicThing found) ? found : null;
		Outcome = HandcuffFriskEngine.ExecuteFriskServer(officer, target, container);
		return UniTask.CompletedTask;
	}

	/// <inheritdoc />
	public void SerializeResult(RocketBinaryWriter writer) => FriskOutcomeCodec.Write(writer, Outcome);

	/// <inheritdoc />
	public void DeserializeResult(RocketBinaryReader reader) => Outcome = FriskOutcomeCodec.Read(reader);
}

/// <summary>
/// Request/response RPC for taking or dropping a single item discovered in the Frisk Results modal
/// and returning the refreshed modal state to the calling officer.
/// </summary>
public sealed class HandcuffFriskItemActionRpc : INetworkRPC {
	/// <summary>Reference ID of the restrained target.</summary>
	public long TargetHumanId { get; set; }

	/// <summary>Reference ID of the item to take or drop.</summary>
	public long ItemId { get; set; }

	/// <summary><c>true</c> to move into the officer's hand/container; <c>false</c> to drop at the target's feet.</summary>
	public bool TakeToHand { get; set; }

	/// <summary>Optional held container Reference ID, or <c>0</c>.</summary>
	public long ContainerItemId { get; set; }

	/// <summary>Refreshed outcome populated on the server and returned to the calling client.</summary>
	internal FriskOutcome Outcome { get; private set; }

	/// <inheritdoc />
	public void SerializeCall(RocketBinaryWriter writer) {
		writer.WriteInt64(TargetHumanId);
		writer.WriteInt64(ItemId);
		writer.WriteBoolean(TakeToHand);
		writer.WriteInt64(ContainerItemId);
	}

	/// <inheritdoc />
	public void DeserializeCall(RocketBinaryReader reader) {
		TargetHumanId = reader.ReadInt64();
		ItemId = reader.ReadInt64();
		TakeToHand = reader.ReadBoolean();
		ContainerItemId = reader.ReadInt64();
	}

	/// <inheritdoc />
	public UniTask ProcessCall(long clientId) {
		Outcome = new FriskOutcome {
			TargetHumanId = TargetHumanId,
			SkipModal = true
		};
		if (!NetworkManager.IsServer
			|| TargetHumanId <= 0L
			|| ItemId <= 0L
			|| !HeldItemValidation.TryResolveAliveSender(clientId, out Human officer)
			|| !ThingLifetime.TryFindAlive(TargetHumanId, out Human target)) {
			return UniTask.CompletedTask;
		}

		DynamicThing container = ContainerItemId > 0L && ThingLifetime.TryFindAlive(ContainerItemId, out DynamicThing found) ? found : null;
		FriskOutcome refreshed = HandcuffFriskEngine.ExecuteModalItemActionServer(officer, target, ItemId, TakeToHand, container);
		if (refreshed != null) {
			Outcome = refreshed;
		}
		return UniTask.CompletedTask;
	}

	/// <inheritdoc />
	public void SerializeResult(RocketBinaryWriter writer) => FriskOutcomeCodec.Write(writer, Outcome);

	/// <inheritdoc />
	public void DeserializeResult(RocketBinaryReader reader) => Outcome = FriskOutcomeCodec.Read(reader);
}

/// <summary>Binary serialisation helpers shared by <see cref="HandcuffFriskRequestRpc"/> and <see cref="HandcuffFriskItemActionRpc"/>.</summary>
internal static class FriskOutcomeCodec {
	private const int MaxEntries = 64;

	/// <summary>Writes an optional <see cref="FriskOutcome"/> into <paramref name="writer"/>.</summary>
	public static void Write(RocketBinaryWriter writer, FriskOutcome outcome) {
		bool hasOutcome = outcome != null;
		writer.WriteBoolean(hasOutcome);
		if (!hasOutcome) {
			return;
		}
		writer.WriteInt64(outcome.TargetHumanId);
		writer.WriteString(outcome.TargetName ?? string.Empty);
		writer.WriteInt32(outcome.DroppedToFloorCount);
		writer.WriteInt32(outcome.PlacedInContainerCount);
		BinaryIoHelper.WriteStringArray(writer, outcome.ConfiscatedNames, MaxEntries);
		WriteFoundItems(writer, outcome.ModalItems);
		writer.WriteBoolean(outcome.SkipModal);
	}

	/// <summary>Reads an optional <see cref="FriskOutcome"/> from <paramref name="reader"/>.</summary>
	public static FriskOutcome Read(RocketBinaryReader reader) {
		if (!reader.ReadBoolean()) {
			return null;
		}
		return new FriskOutcome {
			TargetHumanId = reader.ReadInt64(),
			TargetName = reader.ReadString() ?? string.Empty,
			DroppedToFloorCount = reader.ReadInt32(),
			PlacedInContainerCount = reader.ReadInt32(),
			ConfiscatedNames = BinaryIoHelper.ReadStringArray(reader, MaxEntries),
			ModalItems = ReadFoundItems(reader),
			SkipModal = reader.ReadBoolean()
		};
	}

	/// <summary>Writes up to 64 discovered modal frisk items into <paramref name="writer"/>.</summary>
	private static void WriteFoundItems(RocketBinaryWriter writer, FriskFoundItem[] items) {
		int count = items != null ? Math.Min(items.Length, MaxEntries) : 0;
		writer.WriteInt32(count);
		for (int i = 0; i < count; i++) {
			writer.WriteInt64(items[i].ItemId);
			writer.WriteString(items[i].DisplayName ?? string.Empty);
			writer.WriteString(items[i].SlotLabel ?? string.Empty);
			writer.WriteByte((byte)items[i].Kind);
		}
	}

	/// <summary>Reads up to 64 discovered modal frisk items from <paramref name="reader"/>.</summary>
	private static FriskFoundItem[] ReadFoundItems(RocketBinaryReader reader) {
		int count = Math.Max(0, Math.Min(reader.ReadInt32(), MaxEntries));
		FriskFoundItem[] items = new FriskFoundItem[count];
		for (int i = 0; i < count; i++) {
			items[i] = new FriskFoundItem {
				ItemId = reader.ReadInt64(),
				DisplayName = reader.ReadString() ?? string.Empty,
				SlotLabel = reader.ReadString() ?? string.Empty,
				Kind = (FriskItemKind)reader.ReadByte()
			};
		}
		return items;
	}
}

/// <summary>Client/server dispatch facade for handcuff frisking.</summary>
internal static class HandcuffFriskNetwork {
	private static readonly RpcSessionScope SessionScope = new();

	/// <summary>Invalidates any in-flight client RPC callbacks across world unloads.</summary>
	public static void Reset() => SessionScope.Invalidate();

	/// <summary>Notifies the server/target that the local officer started or stopped frisking <paramref name="target"/>.</summary>
	public static void RequestFriskProgress(Human target, bool active) {
		if (!target.IsAlive()) {
			return;
		}
		if (GameManager.RunSimulation) {
			SendBeingFriskedStatus(target, active && HandcuffFriskEngine.CanFrisk(Human.LocalHuman, target));
		} else if (NetworkManager.IsClient) {
			new HandcuffFriskProgressMessage {
				TargetHumanId = target.ReferenceId,
				IsActive = active
			}.SendToHost();
		}
	}

	/// <summary>Requests executing a completed frisk on <paramref name="target"/>.</summary>
	public static void RequestFrisk(Human target, DynamicThing heldContainer) {
		if (!target.IsAlive()) {
			return;
		}
		if (GameManager.RunSimulation) {
			SendBeingFriskedStatus(target, active: false);
			FriskOutcome outcome = HandcuffFriskEngine.ExecuteFriskServer(Human.LocalHuman, target, heldContainer);
			if (outcome != null && !GameManager.IsBatchMode) {
				HandcuffFriskClient.ReceiveFriskOutcome(outcome);
			}
			return;
		}
		if (NetworkManager.IsClient) {
			HandcuffFriskRequestRpc rpc = new() {
				TargetHumanId = target.ReferenceId,
				ContainerItemId = heldContainer.IsAlive() ? heldContainer.ReferenceId : 0L
			};
			InvokeRpcAsync(rpc, () => rpc.Outcome, SessionScope.CurrentGeneration).Forget();
		}
	}

	/// <summary>Requests taking or dropping a single item from the Frisk Results modal.</summary>
	public static void RequestModalItemAction(long targetHumanId, long itemId, bool takeToHand, DynamicThing heldContainer) {
		if (targetHumanId <= 0L || itemId <= 0L) {
			return;
		}
		if (GameManager.RunSimulation) {
			if (!ThingLifetime.TryFindAlive(targetHumanId, out Human target)) {
				FriskResultsModal.CloseIfOpen();
				return;
			}
			FriskOutcome refreshed = HandcuffFriskEngine.ExecuteModalItemActionServer(
				Human.LocalHuman, target, itemId, takeToHand, heldContainer);
			if (refreshed != null && !GameManager.IsBatchMode) {
				HandcuffFriskClient.ReceiveFriskOutcome(refreshed);
			} else if (refreshed == null) {
				FriskResultsModal.CloseIfOpen();
			}
			return;
		}
		if (NetworkManager.IsClient) {
			HandcuffFriskItemActionRpc rpc = new() {
				TargetHumanId = targetHumanId,
				ItemId = itemId,
				TakeToHand = takeToHand,
				ContainerItemId = heldContainer.IsAlive() ? heldContainer.ReferenceId : 0L
			};
			InvokeRpcAsync(rpc, () => rpc.Outcome, SessionScope.CurrentGeneration).Forget();
		}
	}

	/// <summary>Sends a "being frisked" status update to <paramref name="target"/> (local listen-host or remote client).</summary>
	public static void SendBeingFriskedStatus(Human target, bool active) {
		if (!target.IsAlive()) {
			return;
		}
		if (!GameManager.IsBatchMode && target == Human.LocalHuman) {
			HandcuffFriskClient.ApplyBeingFriskedStatus(target.ReferenceId, active);
			return;
		}
		if (!NetworkManager.IsServer) {
			return;
		}
		ulong targetClientId = target.OrganBrain != null ? target.OrganBrain.ClientId : 0UL;
		if (targetClientId != 0UL) {
			new HandcuffFriskProgressMessage {
				TargetHumanId = target.ReferenceId,
				IsActive = active
			}.SendToClientId((long)targetClientId);
		}
	}

	/// <summary>Awaits a frisk RPC against the host and delivers its outcome if the client session is still active.</summary>
	private static async UniTaskVoid InvokeRpcAsync(INetworkRPC rpc, Func<FriskOutcome> readOutcome, int generation) {
		try {
			await rpc.CallHost();
		} catch (Exception) {
			return;
		}
		if (!SessionScope.IsCurrent(generation) || GameManager.IsBatchMode || NetworkManager.IsServer) {
			return;
		}
		FriskOutcome outcome = readOutcome();
		if (outcome != null) {
			HandcuffFriskClient.ReceiveFriskOutcome(outcome);
		}
	}
}
