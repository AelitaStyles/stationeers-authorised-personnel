// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace AuthorisedPersonnel.Access;

/// <summary>
/// Pure deterministic 20-bar Pharmacode encoder/decoder supporting six-digit
/// <see cref="AccessCode"/> values from <c>000000</c> to <c>999999</c>.
/// Each bar is either narrow (<c>false</c>, bit 0) or wide (<c>true</c>, bit 1),
/// encoding <c>code.Value + 1</c> from MSB (bit 19) to LSB (bit 0).
/// </summary>
public static class BarcodePattern {
	/// <summary>Fixed number of Pharmacode bars (20 bits covers 0..1,048,575).</summary>
	public const int BarCount = 20;

	/// <summary>
	/// Encodes <paramref name="code"/> into a <see cref="BarCount"/>-length boolean array
	/// where <c>false</c> is a narrow bar and <c>true</c> is a wide bar.
	/// </summary>
	public static bool[] Encode(AccessCode code) {
		bool[] bars = new bool[BarCount];
		int encoded = code.IsValid ? code.Value + 1 : 1;

		for (int i = 0; i < BarCount; i++) {
			int bitIndex = (BarCount - 1) - i;
			bars[i] = ((encoded >> bitIndex) & 1) != 0;
		}

		return bars;
	}

	/// <summary>
	/// Decodes a <see cref="BarCount"/>-length Pharmacode bar array back into an <see cref="AccessCode"/>,
	/// or <see cref="AccessCode.None"/> if invalid or out of range.
	/// </summary>
	public static AccessCode Decode(bool[] bars) {
		if (bars == null || bars.Length != BarCount) {
			return AccessCode.None;
		}

		int encoded = 0;
		for (int i = 0; i < BarCount; i++) {
			encoded = (encoded << 1) | (bars[i] ? 1 : 0);
		}

		int value = encoded - 1;
		return value >= AccessCode.MinValue && value <= AccessCode.MaxValue
			? new AccessCode(value)
			: AccessCode.None;
	}
}
