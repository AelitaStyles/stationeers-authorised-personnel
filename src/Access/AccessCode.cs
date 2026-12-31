// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;

namespace AuthorisedPersonnel.Access;

/// <summary>
/// Six-digit MkII access card identifier split into a two-digit issuer prefix
/// and a four-digit badge number, formatted as <c>00-0000</c>.
/// </summary>
public readonly struct AccessCode : IEquatable<AccessCode> {
	/// <summary>Minimum valid numeric code value (<c>00-0000</c>).</summary>
	public const int MinValue = 0;

	/// <summary>Maximum valid numeric code value (<c>99-9999</c>).</summary>
	public const int MaxValue = 999999;

	/// <summary>Sentinel representing an unset or invalid access code.</summary>
	public static readonly AccessCode None = new(-1);

	/// <summary>Packed integer value in the range <c>0..999999</c>, or <c>-1</c> when unset.</summary>
	public int Value { get; }

	/// <summary>Whether this instance holds a valid six-digit code.</summary>
	public bool IsValid => Value >= MinValue && Value <= MaxValue;

	/// <summary>Two-digit issuer prefix (<c>0..99</c>), or <c>-1</c> when invalid.</summary>
	public int Issuer => IsValid ? Value / 10000 : -1;

	/// <summary>Four-digit badge number (<c>0..9999</c>), or <c>-1</c> when invalid.</summary>
	public int Badge => IsValid ? Value % 10000 : -1;

	/// <summary>Creates an <see cref="AccessCode"/> from a packed six-digit integer.</summary>
	public AccessCode(int value) {
		Value = value >= MinValue && value <= MaxValue ? value : -1;
	}

	/// <summary>Creates an <see cref="AccessCode"/> from separate issuer (<c>0..99</c>) and badge (<c>0..9999</c>) parts.</summary>
	public static AccessCode FromParts(int issuer, int badge) {
		if (issuer < 0 || issuer > 99 || badge < 0 || badge > 9999) {
			return None;
		}
		return new AccessCode(issuer * 10000 + badge);
	}

	/// <summary>Attempts to parse a six-digit code from <c>00-0000</c> or <c>000000</c> format.</summary>
	public static bool TryParse(string text, out AccessCode code) {
		code = None;
		if (string.IsNullOrWhiteSpace(text)) {
			return false;
		}

		string trimmed = text.Trim();
		int count = 0;
		int value = 0;
		for (int i = 0; i < trimmed.Length; i++) {
			char c = trimmed[i];
			if (c == '-' || c == ' ') {
				continue;
			}
			if (c < '0' || c > '9' || count >= 6) {
				return false;
			}
			value = value * 10 + (c - '0');
			count++;
		}

		if (count != 6) {
			return false;
		}

		code = new AccessCode(value);
		return true;
	}

	/// <summary>Returns the six raw ASCII digits without a hyphen (e.g. <c>041337</c>).</summary>
	public string ToCompactString() {
		return IsValid ? Value.ToString("D6", CultureInfo.InvariantCulture) : string.Empty;
	}

	/// <summary>Returns the canonical hyphenated representation (e.g. <c>04-1337</c>), or <c>NONE</c>.</summary>
	public override string ToString() {
		return IsValid
			? string.Format(CultureInfo.InvariantCulture, "{0:D2}-{1:D4}", Issuer, Badge)
			: "NONE";
	}

	/// <inheritdoc />
	public bool Equals(AccessCode other) => Value == other.Value;

	/// <inheritdoc />
	public override bool Equals(object obj) => obj is AccessCode other && Equals(other);

	/// <inheritdoc />
	public override int GetHashCode() => Value;

	/// <summary>Returns whether two access codes have the same packed value.</summary>
	public static bool operator ==(AccessCode left, AccessCode right) => left.Equals(right);

	/// <summary>Returns whether two access codes differ.</summary>
	public static bool operator !=(AccessCode left, AccessCode right) => !left.Equals(right);
}
