// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace Bureaucracy.Access;

/// <summary>
/// Dual-code access rule attached to a device: an optional <see cref="AdminMask"/>
/// (which grants both operation and lock management) and an optional <see cref="UserMask"/>
/// (which grants operation only).
/// </summary>
public readonly struct DeviceAccessRule : IEquatable<DeviceAccessRule> {
	/// <summary>Unlocked device with neither Admin nor User masks configured.</summary>
	public static readonly DeviceAccessRule Unlocked = new(AccessMask.None, AccessMask.None);

	/// <summary>Mask granting full operation and lock reconfiguration permissions.</summary>
	public AccessMask AdminMask { get; }

	/// <summary>Mask granting normal operation permissions.</summary>
	public AccessMask UserMask { get; }

	/// <summary>Whether either an Admin or User mask is active on the device.</summary>
	public bool HasLock => AdminMask.IsSet || UserMask.IsSet;

	/// <summary>Creates a dual-code access rule.</summary>
	public DeviceAccessRule(AccessMask adminMask, AccessMask userMask) {
		AdminMask = adminMask;
		UserMask = userMask;
	}

	/// <summary>Returns whether a single <paramref name="code"/> is allowed to operate the device.</summary>
	public bool CanOperate(AccessCode code) {
		if (!HasLock) {
			return true;
		}
		return AdminMask.Matches(code) || UserMask.Matches(code);
	}

	/// <summary>Returns whether any code in <paramref name="codes"/> is allowed to operate the device.</summary>
	public bool CanOperate(IEnumerable<AccessCode> codes) {
		if (!HasLock) {
			return true;
		}
		if (codes == null) {
			return false;
		}
		foreach (AccessCode code in codes) {
			if (AdminMask.Matches(code) || UserMask.Matches(code)) {
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Returns whether a single <paramref name="code"/> is allowed to modify or clear this lock.
	/// If <see cref="AdminMask"/> is set, only matching Admin cards may edit the lock.
	/// If only <see cref="UserMask"/> is set, matching User cards may edit it.
	/// If unlocked, anyone may configure it.
	/// </summary>
	public bool CanAdminister(AccessCode code) {
		if (!HasLock) {
			return true;
		}
		if (AdminMask.IsSet) {
			return AdminMask.Matches(code);
		}
		return UserMask.Matches(code);
	}

	/// <summary>Returns whether any code in <paramref name="codes"/> is allowed to modify or clear this lock.</summary>
	public bool CanAdminister(IEnumerable<AccessCode> codes) {
		if (!HasLock) {
			return true;
		}
		if (codes == null) {
			return false;
		}
		foreach (AccessCode code in codes) {
			if (CanAdminister(code)) {
				return true;
			}
		}
		return false;
	}

	/// <inheritdoc />
	public bool Equals(DeviceAccessRule other) => AdminMask.Equals(other.AdminMask) && UserMask.Equals(other.UserMask);

	/// <inheritdoc />
	public override bool Equals(object obj) => obj is DeviceAccessRule other && Equals(other);

	/// <inheritdoc />
	public override int GetHashCode() {
		unchecked {
			return (AdminMask.GetHashCode() * 397) ^ UserMask.GetHashCode();
		}
	}

	public static bool operator ==(DeviceAccessRule left, DeviceAccessRule right) => left.Equals(right);
	public static bool operator !=(DeviceAccessRule left, DeviceAccessRule right) => !left.Equals(right);
}
