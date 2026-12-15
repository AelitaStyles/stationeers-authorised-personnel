// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Bureaucracy.Access;

namespace Bureaucracy.Printer;

/// <summary>
/// Per-Security-Printer configuration stamped onto newly printed or re-encoded MkII Access Cards.
/// </summary>
public struct SecurityPrinterCardConfig : IEquatable<SecurityPrinterCardConfig> {
	/// <summary>Default printer configuration (<c>00-0001</c>, no expiry).</summary>
	public static readonly SecurityPrinterCardConfig Default = new() {
		Code = new AccessCode(1),
		ExpiryDay = 0,
		AutoIncrementBadge = false
	};

	/// <summary>Six-digit code stamped onto the next printed or re-encoded MkII card.</summary>
	public AccessCode Code;

	/// <summary>
	/// In-game day (<see cref="Assets.Scripts.WorldManager.DaysPast"/>) after which the card expires,
	/// or <c>0</c> for a permanent (non-expiring) card.
	/// </summary>
	public int ExpiryDay;

	/// <summary>If true, increments the 4-digit badge number after each card is printed or re-encoded.</summary>
	public bool AutoIncrementBadge;

	/// <summary>Returns the next configuration after advancing the badge number (wrapping at 9999).</summary>
	public SecurityPrinterCardConfig AdvanceIfEnabled() {
		if (!AutoIncrementBadge || !Code.IsValid) {
			return this;
		}
		int nextBadge = (Code.Badge + 1) % 10000;
		SecurityPrinterCardConfig next = this;
		next.Code = AccessCode.FromParts(Code.Issuer, nextBadge);
		return next;
	}

	/// <inheritdoc />
	public bool Equals(SecurityPrinterCardConfig other) =>
		Code.Equals(other.Code) && ExpiryDay == other.ExpiryDay && AutoIncrementBadge == other.AutoIncrementBadge;

	/// <inheritdoc />
	public override bool Equals(object obj) => obj is SecurityPrinterCardConfig other && Equals(other);

	/// <inheritdoc />
	public override int GetHashCode() {
		unchecked {
			int hash = Code.GetHashCode();
			hash = (hash * 397) ^ ExpiryDay;
			hash = (hash * 397) ^ AutoIncrementBadge.GetHashCode();
			return hash;
		}
	}
}

/// <summary>
/// Thread-safe registry mapping <see cref="Assets.Scripts.Objects.Electrical.SecurityPrinter"/>
/// reference IDs to their active <see cref="SecurityPrinterCardConfig"/>.
/// </summary>
public static class SecurityPrinterConfigStore {
	private static readonly ConcurrentDictionary<long, SecurityPrinterCardConfig> Configs = new();

	/// <summary>Fired whenever a printer's card configuration changes.</summary>
	public static event Action<long, SecurityPrinterCardConfig> ConfigChanged;

	/// <summary>Returns the stored configuration for <paramref name="printerId"/>, or <see cref="SecurityPrinterCardConfig.Default"/>.</summary>
	public static SecurityPrinterCardConfig Get(long printerId) {
		if (printerId <= 0) {
			return SecurityPrinterCardConfig.Default;
		}
		return Configs.TryGetValue(printerId, out SecurityPrinterCardConfig cfg) ? cfg : SecurityPrinterCardConfig.Default;
	}

	/// <summary>Stores a configuration for <paramref name="printerId"/>.</summary>
	public static void SetInternal(long printerId, SecurityPrinterCardConfig config) {
		if (printerId <= 0) {
			return;
		}
		if (!config.Code.IsValid) {
			config.Code = SecurityPrinterCardConfig.Default.Code;
		}
		if (config.ExpiryDay < 0) {
			config.ExpiryDay = 0;
		}
		Configs[printerId] = config;
		ConfigChanged?.Invoke(printerId, config);
	}

	/// <summary>Removes stored config for a destroyed printer.</summary>
	public static void Remove(long printerId) {
		if (printerId > 0) {
			Configs.TryRemove(printerId, out _);
		}
	}

	/// <summary>Returns a snapshot of all configured printers for persistence and join sync.</summary>
	public static List<KeyValuePair<long, SecurityPrinterCardConfig>> Snapshot() {
		return new List<KeyValuePair<long, SecurityPrinterCardConfig>>(Configs);
	}

	/// <summary>Clears all per-session printer configs on world teardown.</summary>
	public static void Reset() {
		Configs.Clear();
	}
}
