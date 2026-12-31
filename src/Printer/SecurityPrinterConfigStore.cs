// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using AuthorisedPersonnel.Access;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Printer;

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
	public AccessCode Code { get; set; }

	/// <summary>
	/// In-game day (<see cref="Assets.Scripts.WorldManager.DaysPast"/>) after which the card expires,
	/// or <c>0</c> for a permanent (non-expiring) card.
	/// </summary>
	public int ExpiryDay { get; set; }

	/// <summary>If true, increments the 4-digit badge number after each card is printed or re-encoded.</summary>
	public bool AutoIncrementBadge { get; set; }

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

	/// <summary>Returns whether two printer card configurations are identical.</summary>
	public static bool operator ==(SecurityPrinterCardConfig left, SecurityPrinterCardConfig right) => left.Equals(right);

	/// <summary>Returns whether two printer card configurations differ.</summary>
	public static bool operator !=(SecurityPrinterCardConfig left, SecurityPrinterCardConfig right) => !left.Equals(right);
}

/// <summary>
/// Thread-safe registry mapping <see cref="Assets.Scripts.Objects.Electrical.SecurityPrinter"/>
/// reference IDs to their active <see cref="SecurityPrinterCardConfig"/>.
/// </summary>
public static class SecurityPrinterConfigStore {
	/// <summary>Backed <see cref="ThingStateStore{T}"/> persisting printer configs into <c>ThingSaveData.States</c> and join snapshots.</summary>
	internal static readonly ThingStateStore<SecurityPrinterCardConfig> Store = new(
		statePrefix: "AuthorisedPersonnel.PrinterConfig:",
		defaultValue: SecurityPrinterCardConfig.Default,
		isDefault: cfg => cfg.Equals(SecurityPrinterCardConfig.Default),
		encode: EncodeConfig,
		tryDecode: TryDecodeConfig
	);

	/// <summary>Returns the stored configuration for <paramref name="printerId"/>, or <see cref="SecurityPrinterCardConfig.Default"/>.</summary>
	public static SecurityPrinterCardConfig Get(long printerId) => Store.Get(printerId);

	/// <summary>Stores a configuration for <paramref name="printerId"/>.</summary>
	public static void SetInternal(long printerId, SecurityPrinterCardConfig config) {
		if (!config.Code.IsValid) {
			config.Code = SecurityPrinterCardConfig.Default.Code;
		}
		if (config.ExpiryDay < 0) {
			config.ExpiryDay = 0;
		}
		Store.SetLocal(printerId, config);
	}

	/// <summary>Removes stored config for a destroyed printer.</summary>
	public static void Remove(long printerId) => Store.Remove(printerId);

	/// <summary>Returns a snapshot of all configured printers for persistence and join sync.</summary>
	public static List<KeyValuePair<long, SecurityPrinterCardConfig>> Snapshot() => Store.SnapshotAll();

	/// <summary>Clears all per-session printer configs on world teardown.</summary>
	public static void Reset() => Store.Clear();

	/// <summary>Serialises <paramref name="cfg"/> into a pipe-delimited persistence token.</summary>
	private static string EncodeConfig(SecurityPrinterCardConfig cfg) => string.Format(
		CultureInfo.InvariantCulture,
		"{0}|{1}|{2}",
		cfg.Code.Value,
		cfg.ExpiryDay,
		cfg.AutoIncrementBadge ? 1 : 0
	);

	/// <summary>Parses a pipe-delimited persistence token back into a <see cref="SecurityPrinterCardConfig"/>.</summary>
	private static bool TryDecodeConfig(string encoded, out SecurityPrinterCardConfig config) {
		config = SecurityPrinterCardConfig.Default;
		if (string.IsNullOrEmpty(encoded)) {
			return false;
		}

		string[] parts = encoded.Split('|');
		if (parts.Length < 2
			|| !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int codeVal)
			|| !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int expiryDay)) {
			return false;
		}

		AccessCode code = new(codeVal);
		config = new SecurityPrinterCardConfig {
			Code = code.IsValid ? code : SecurityPrinterCardConfig.Default.Code,
			ExpiryDay = Math.Max(0, expiryDay),
			AutoIncrementBadge = parts.Length >= 3 && parts[2] == "1"
		};
		return true;
	}
}
