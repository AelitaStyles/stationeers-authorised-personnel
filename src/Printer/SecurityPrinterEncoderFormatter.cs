// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Globalization;
using AuthorisedPersonnel.Access;

namespace AuthorisedPersonnel.Printer;

/// <summary>
/// Validity preset selection for the Security Printer Badge Encoder UIs.
/// </summary>
internal enum ValidityPreset : byte {
	/// <summary>Permanent card with no expiry day.</summary>
	Permanent = 0,
	/// <summary>Expires 1 in-game day after stamping.</summary>
	OneDay = 1,
	/// <summary>Expires 5 in-game days after stamping.</summary>
	FiveDays = 2,
	/// <summary>Expires 20 in-game days after stamping.</summary>
	TwentyDays = 3,
	/// <summary>User-specified relative duration in days.</summary>
	Custom = 4
}

/// <summary>
/// Pure domain helpers for formatting, stepping, and validating Issuer/Badge IDs
/// and human-readable card expiry readouts across both the UIKit modal and the
/// diegetic Security Printer screen.
/// </summary>
internal static class SecurityPrinterEncoderFormatter {
	/// <summary>Steps a badge number (<c>0..9999</c>) with wrap-around.</summary>
	public static int StepBadge(int badge, int delta) => WrapMod(badge + delta, 10000);

	/// <summary>Combines <paramref name="issuer"/> (<c>0..99</c>) and <paramref name="badge"/> (<c>0..9999</c>) into an <see cref="AccessCode"/>.</summary>
	public static AccessCode Combine(int issuer, int badge) =>
		AccessCode.FromParts(WrapMod(issuer, 100), WrapMod(badge, 10000));

	/// <summary>Parses separate Issuer and Badge text fields into a valid <see cref="AccessCode"/>.</summary>
	public static bool TryParseParts(string issuerText, string badgeText, out AccessCode code) {
		code = default;
		if (!TryParseBoundedInt(issuerText, 99, out int issuer) || !TryParseBoundedInt(badgeText, 9999, out int badge)) {
			return false;
		}
		code = AccessCode.FromParts(issuer, badge);
		return true;
	}

	/// <summary>Parses a non-negative integer within <c>[0, max]</c> from <paramref name="raw"/>.</summary>
	private static bool TryParseBoundedInt(string raw, int max, out int value) {
		value = 0;
		string trimmed = (raw ?? string.Empty).Trim();
		return trimmed.Length > 0
			&& int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out value)
			&& value >= 0
			&& value <= max;
	}

	/// <summary>Maps an expiry day and current world day onto a matching <see cref="ValidityPreset"/>.</summary>
	public static ValidityPreset DetectPreset(int expiryDay, int currentDay) {
		if (expiryDay <= 0) {
			return ValidityPreset.Permanent;
		}
		int remaining = expiryDay - currentDay;
		return remaining switch {
			1 => ValidityPreset.OneDay,
			5 => ValidityPreset.FiveDays,
			20 => ValidityPreset.TwentyDays,
			_ => ValidityPreset.Custom
		};
	}

	/// <summary>Computes the target expiry day for a non-custom <see cref="ValidityPreset"/>.</summary>
	public static int ComputeExpiryDay(ValidityPreset preset, int currentDay) => preset switch {
		ValidityPreset.OneDay => currentDay + 1,
		ValidityPreset.FiveDays => currentDay + 5,
		ValidityPreset.TwentyDays => currentDay + 20,
		_ => 0
	};

	/// <summary>Formats a plain-English validity summary without exposing internal sentinel numbers.</summary>
	public static string FormatValidityReadout(int expiryDay, int currentDay) {
		if (expiryDay <= 0) {
			return "Permanent";
		}
		int remaining = expiryDay - currentDay;
		if (remaining < 0) {
			return $"Expired (Day {expiryDay})";
		}
		if (remaining == 0) {
			return $"Expires today (Day {expiryDay})";
		}
		string unit = remaining == 1 ? "day" : "days";
		return $"Valid until Day {expiryDay} ({remaining} {unit})";
	}

	/// <summary>Formats a compact one-line badge summary for the diegetic Security Printer Idle screen.</summary>
	public static string FormatIdleStripSummary(SecurityPrinterCardConfig cfg, int currentDay) {
		string auto = cfg.AutoIncrementBadge ? " +" : string.Empty;
		if (cfg.ExpiryDay <= 0) {
			return $"{cfg.Code}{auto}  ·  Permanent";
		}
		int remaining = cfg.ExpiryDay - currentDay;
		if (remaining < 0) {
			return $"{cfg.Code}{auto}  ·  Expired";
		}
		return $"{cfg.Code}{auto}  ·  Day {cfg.ExpiryDay}";
	}

	/// <summary>Formats the preview subtitle showing validity and, when enabled, the next auto-incremented code.</summary>
	public static string FormatPreviewSubtitle(AccessCode code, int expiryDay, int currentDay, bool autoIncrement) {
		string validity = FormatValidityReadout(expiryDay, currentDay);
		if (!autoIncrement || !code.IsValid) {
			return validity;
		}
		AccessCode next = Combine(code.Issuer, StepBadge(code.Badge, 1));
		return $"{validity}  ·  Next: {next}";
	}

	/// <summary>Computes a non-negative modulo remainder so negative steps wrap cleanly.</summary>
	private static int WrapMod(int value, int modulus) {
		int rem = value % modulus;
		return rem < 0 ? rem + modulus : rem;
	}
}
