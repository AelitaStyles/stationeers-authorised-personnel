// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;

namespace AuthorisedPersonnel.Access;

/// <summary>
/// Six-position wildcard pattern (e.g. <c>04-****</c>, <c>04-12**</c>, <c>04-1201</c>)
/// matched against an <see cref="AccessCode"/>.
/// </summary>
public readonly struct AccessMask : IEquatable<AccessMask> {
	/// <summary>Empty mask representing no lock requirement.</summary>
	public static readonly AccessMask None = new(null);

	/// <summary>Compact six-character pattern (digits <c>0..9</c> or <c>*</c>), or empty when unset.</summary>
	public string Pattern { get; }

	/// <summary>Whether this mask is configured.</summary>
	public bool IsSet => !string.IsNullOrEmpty(Pattern) && Pattern.Length == 6;

	/// <summary>Constructs an <see cref="AccessMask"/> from an already-validated six-character pattern.</summary>
	private AccessMask(string canonicalPattern) {
		Pattern = canonicalPattern ?? string.Empty;
	}

	/// <summary>
	/// Attempts to parse a wildcard mask such as <c>04-****</c>, <c>04-12**</c>, <c>041201</c>,
	/// or empty/<c>NONE</c> for <see cref="None"/>.
	/// </summary>
	public static bool TryParse(string text, out AccessMask mask) {
		mask = None;
		if (string.IsNullOrWhiteSpace(text)) {
			return true;
		}

		string trimmed = text.Trim();
		if (string.Equals(trimmed, "NONE", StringComparison.OrdinalIgnoreCase)) {
			return true;
		}

		if (!TryExtractMaskChars(trimmed, out char[] chars)) {
			return false;
		}

		mask = new AccessMask(new string(chars));
		return true;
	}

	/// <summary>Extracts six canonical digit-or-wildcard characters from <paramref name="trimmed"/>.</summary>
	private static bool TryExtractMaskChars(string trimmed, out char[] chars) {
		chars = new char[6];
		int count = 0;
		for (int i = 0; i < trimmed.Length; i++) {
			char c = trimmed[i];
			if (c == '-' || c == ' ') {
				continue;
			}
			if (count >= 6 || !TryNormaliseMaskChar(c, out char normalised)) {
				return false;
			}
			chars[count++] = normalised;
		}
		return count == 6;
	}

	/// <summary>Normalises a single mask character to a digit or <c>*</c> wildcard.</summary>
	private static bool TryNormaliseMaskChar(char c, out char normalised) {
		if (c >= '0' && c <= '9') {
			normalised = c;
			return true;
		}
		if (c == '*' || c == '?' || c == 'x' || c == 'X') {
			normalised = '*';
			return true;
		}
		normalised = default;
		return false;
	}

	/// <summary>Creates an exact-match mask from a valid <see cref="AccessCode"/>.</summary>
	public static AccessMask FromCode(AccessCode code) {
		return code.IsValid ? new AccessMask(code.ToCompactString()) : None;
	}

	/// <summary>Creates an issuer-only wildcard mask (<c>II-****</c>).</summary>
	public static AccessMask FromIssuer(int issuer) {
		if (issuer < 0 || issuer > 99) {
			return None;
		}
		return new AccessMask($"{issuer:D2}****");
	}

	/// <summary>Returns whether <paramref name="code"/> satisfies every non-wildcard digit of this mask.</summary>
	public bool Matches(AccessCode code) {
		if (!IsSet || !code.IsValid) {
			return false;
		}

		int remaining = code.Value;
		for (int i = 5; i >= 0; i--) {
			int digit = remaining % 10;
			remaining /= 10;
			char m = Pattern[i];
			if (m != '*' && (m - '0') != digit) {
				return false;
			}
		}
		return true;
	}

	/// <summary>Returns the hyphenated mask (e.g. <c>04-12**</c>), or <c>NONE</c> when unset.</summary>
	public override string ToString() {
		return IsSet ? $"{Pattern[0]}{Pattern[1]}-{Pattern[2]}{Pattern[3]}{Pattern[4]}{Pattern[5]}" : "NONE";
	}

	/// <inheritdoc />
	public bool Equals(AccessMask other) => string.Equals(Pattern ?? string.Empty, other.Pattern ?? string.Empty, StringComparison.Ordinal);

	/// <inheritdoc />
	public override bool Equals(object obj) => obj is AccessMask other && Equals(other);

	/// <inheritdoc />
	public override int GetHashCode() => (Pattern ?? string.Empty).GetHashCode();

	/// <summary>Returns whether two masks have identical patterns.</summary>
	public static bool operator ==(AccessMask left, AccessMask right) => left.Equals(right);

	/// <summary>Returns whether two masks differ.</summary>
	public static bool operator !=(AccessMask left, AccessMask right) => !left.Equals(right);
}
