// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects.Motherboards;
using Bureaucracy.Access;
using Bureaucracy.Networking;
using UnityEngine;

namespace Bureaucracy.Items;

/// <summary>
/// Rewritable spoof card driven by an <see cref="Assets.Scripts.Objects.Items.AdvancedTablet"/>
/// IC10 chip (via <c>d4</c>/<c>d5</c> <c>Setting</c>) or flashed by a <see cref="CrackingCartridge"/>.
/// Visibly distinct from corporate MkII cards (no barcode strip).
/// </summary>
public class AccessCardCracker : AccessCardMkII {
	private volatile bool _syncPending;
	private float _lastSyncTime;
	private const float MinBroadcastIntervalSeconds = 0.75f;

	/// <inheritdoc />
	protected override bool ShowBarcodeDecal => false;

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
			int clamped = Stationeers.ModKit.LogicValueHelper.ClampToInt(value, AccessCode.MinValue, AccessCode.MaxValue);

			// Simulation/IC10 may execute off the main thread: update fields and defer broadcast to Update().
			SetCardData(new AccessCode(clamped), expiryDay: 0, broadcast: false);
			_syncPending = true;
			return;
		}
		base.SetLogicValue(logicType, value);
	}

	/// <inheritdoc />
	protected override void Update() {
		base.Update();
		if (_syncPending && GameManager.RunSimulation && Time.unscaledTime - _lastSyncTime >= MinBroadcastIntervalSeconds) {
			_syncPending = false;
			_lastSyncTime = Time.unscaledTime;
			BureaucracyNetwork.BroadcastCardData(this);
		}
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = new();
		sb.AppendLine("Rewritable Spoof Card");
		sb.AppendLine($"Loaded ID: {CardCode}");
		return sb;
	}
}
