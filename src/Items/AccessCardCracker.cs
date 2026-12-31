// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Motherboards;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Rewritable spoof card driven by an <see cref="Assets.Scripts.Objects.Items.AdvancedTablet"/>
/// IC10 chip (via <c>d4</c>/<c>d5</c> <c>Setting</c>) or flashed by a <see cref="CrackingCartridge"/>.
/// Visibly distinct from corporate MkII cards (no barcode strip).
/// </summary>
public class AccessCardCracker : AccessCardMkII {
	private const float MinBroadcastIntervalSeconds = 0.75f;

	private static readonly MainThreadFlushQueue<long> PendingSyncCards = new(MinBroadcastIntervalSeconds);

	/// <inheritdoc />
	protected override bool ShowBarcodeDecal => false;

	/// <summary>Flushes throttled IC10 card code updates to multiplayer clients on the Unity main thread.</summary>
	internal static void FlushPendingSyncs() {
		if (!NetworkManager.IsServer) {
			return;
		}
		PendingSyncCards.Flush(Time.unscaledTime, static cardId => {
			if (ThingLifetime.TryFindAlive(cardId, out AccessCardCracker card)) {
				AuthorisedPersonnelNetwork.BroadcastCardData(card);
			}
		});
	}

	/// <summary>Clears any queued IC10 card syncs on world teardown or shutdown.</summary>
	internal static void ResetPendingSyncs() {
		PendingSyncCards.Clear();
	}

	/// <inheritdoc />
	public override bool CanLogicWrite(LogicType logicType) {
		if (logicType == LogicType.Setting) {
			return true;
		}
		return base.CanLogicWrite(logicType);
	}

	/// <inheritdoc />
	public override void SetLogicValue(LogicType logicType, double value) {
		if (logicType == LogicType.Setting) {
			int clamped = LogicValueHelper.ClampToInt(value, AccessCode.MinValue, AccessCode.MaxValue);

			// Simulation/IC10 may execute off the main thread: update fields and queue main-thread MP sync.
			SetCardData(new AccessCode(clamped), expiryDay: 0, broadcast: false);
			if (ReferenceId > 0) {
				PendingSyncCards.Enqueue(ReferenceId);
			}
			return;
		}
		base.SetLogicValue(logicType, value);
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = new();
		sb.AppendLine($"ID: {CardCode}");
		return sb;
	}
}
