// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace Bureaucracy.Access;

/// <summary>
/// Pure deterministic 1D barcode module encoder for a six-digit <see cref="AccessCode"/>.
/// Produces a 53-module bar sequence: start guard (3), two issuer digits (14),
/// centre guard (5), four badge digits (28), and end guard (3).
/// </summary>
public static class BarcodePattern {
	/// <summary>Total number of binary modules in an encoded barcode.</summary>
	public const int ModuleCount = 3 + 14 + 5 + 28 + 3;

	// Standard EAN-style 7-module L-code patterns for digits 0..9 (each has 2 bars and 2 spaces).
	private static readonly string[] DigitPatterns = {
		"0001101", // 0
		"0011001", // 1
		"0010011", // 2
		"0111101", // 3
		"0100011", // 4
		"0110001", // 5
		"0101111", // 6
		"0111011", // 7
		"0110111", // 8
		"0001011"  // 9
	};

	/// <summary>
	/// Encodes <paramref name="code"/> into a <see cref="ModuleCount"/>-length boolean array
	/// where <c>true</c> is a dark bar and <c>false</c> is a light space.
	/// </summary>
	public static bool[] Encode(AccessCode code) {
		bool[] modules = new bool[ModuleCount];
		int pos = 0;

		// Start guard: 101
		WriteBits(modules, ref pos, "101");

		string digits = code.IsValid ? code.ToCompactString() : "000000";

		// Issuer (2 digits)
		WriteBits(modules, ref pos, DigitPatterns[digits[0] - '0']);
		WriteBits(modules, ref pos, DigitPatterns[digits[1] - '0']);

		// Centre guard separating issuer and badge: 01010
		WriteBits(modules, ref pos, "01010");

		// Badge (4 digits)
		WriteBits(modules, ref pos, DigitPatterns[digits[2] - '0']);
		WriteBits(modules, ref pos, DigitPatterns[digits[3] - '0']);
		WriteBits(modules, ref pos, DigitPatterns[digits[4] - '0']);
		WriteBits(modules, ref pos, DigitPatterns[digits[5] - '0']);

		// End guard: 101
		WriteBits(modules, ref pos, "101");

		return modules;
	}

	private static void WriteBits(bool[] target, ref int pos, string bits) {
		for (int i = 0; i < bits.Length; i++) {
			target[pos++] = bits[i] == '1';
		}
	}
}
