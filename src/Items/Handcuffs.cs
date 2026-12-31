// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using AuthorisedPersonnel.Restraints;
using Stationeers.ModKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Reusable security handcuffs. Hold primary attack on another player to restrain them
/// (cancelled if they move out of reach). When <see cref="AuthorisedPersonnelConfig.DebugAllowSelfCuff"/>
/// is enabled, activating while held restrains the holder for solo testing.
/// </summary>
public class Handcuffs : Item {
	private static readonly Quaternion HeldAxisAlignment = Quaternion.Euler(0f, 90f, 90f);

	/// <inheritdoc />
	public override void SetHandPosition(bool leftHand) {
		base.SetHandPosition(leftHand);
		Quaternion baseRot = Quaternion.Euler(ThingTransformLocalRotationEuler);
		float palmSign = leftHand ? -1f : 1f;
		// Seat the rear band of the lower cuff ring (+5.7 cm) in the palm saddle while centring the 10.4 cm
		// opening over the curled fingers so the lower curve clears the pinky without clipping the middle fingertip.
		ThingTransformLocalPosition += baseRot * new Vector3(-0.026f, 0.054f, 0.008f * palmSign);
		// Align ring-to-ring axis (X) along the vertical fist axis (Y), thin hinge depth (Y) across palm-to-back (Z),
		// and ring width (Z) forward-back (X) so the centre hinge rests flat in the palm with one cuff up and one down.
		ThingTransformLocalRotationEuler = (baseRot * HeldAxisAlignment).eulerAngles;
	}

	/// <inheritdoc />
	public override void OnUsePrimary(Vector3 targetLocation, Quaternion targetRotation, ulong steamId, bool authoringMode) {
		base.OnUsePrimary(targetLocation, targetRotation, steamId, authoringMode);
		if (!AuthorisedPersonnelConfig.DebugAllowSelfCuff) {
			return;
		}
		Human holder = RootParentHuman;
		if (!holder.IsAlive() || holder != Human.LocalHuman || holder.IsDead || HandcuffManager.IsCuffed(holder)) {
			return;
		}
		HandcuffManager.RequestSelfCuff(holder, this);
	}
}
