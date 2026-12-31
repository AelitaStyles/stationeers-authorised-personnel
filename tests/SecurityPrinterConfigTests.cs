// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Printer;
using Xunit;

namespace AuthorisedPersonnel.Tests;

/// <summary>Unit tests for <see cref="SecurityPrinterCardConfig"/> and <see cref="SecurityPrinterConfigStore"/>.</summary>
public sealed class SecurityPrinterConfigTests {
	[Fact]
	public void AdvanceIfEnabled_IncrementsBadgeAndPreservesIssuer() {
		SecurityPrinterCardConfig cfg = new() {
			Code = AccessCode.FromParts(4, 1337),
			ExpiryDay = 12,
			AutoIncrementBadge = true
		};

		SecurityPrinterCardConfig next = cfg.AdvanceIfEnabled();

		Assert.Equal(4, next.Code.Issuer);
		Assert.Equal(1338, next.Code.Badge);
		Assert.Equal(12, next.ExpiryDay);
		Assert.True(next.AutoIncrementBadge);
	}

	[Fact]
	public void AdvanceIfEnabled_WrapsBadgeAt9999WithoutChangingIssuer() {
		SecurityPrinterCardConfig cfg = new() {
			Code = AccessCode.FromParts(7, 9999),
			ExpiryDay = 0,
			AutoIncrementBadge = true
		};

		SecurityPrinterCardConfig next = cfg.AdvanceIfEnabled();

		Assert.Equal(7, next.Code.Issuer);
		Assert.Equal(0, next.Code.Badge);
	}

	[Fact]
	public void AdvanceIfEnabled_ReturnsUnchangedWhenDisabledOrInvalidCode() {
		SecurityPrinterCardConfig disabled = new() {
			Code = AccessCode.FromParts(2, 50),
			ExpiryDay = 5,
			AutoIncrementBadge = false
		};
		Assert.Equal(disabled, disabled.AdvanceIfEnabled());

		SecurityPrinterCardConfig invalid = new() {
			Code = AccessCode.None,
			ExpiryDay = 0,
			AutoIncrementBadge = true
		};
		Assert.Equal(invalid, invalid.AdvanceIfEnabled());
	}

	[Fact]
	public void Store_ClampsNegativeExpiryAndInvalidCode() {
		SecurityPrinterConfigStore.Reset();

		SecurityPrinterConfigStore.SetInternal(42, new SecurityPrinterCardConfig {
			Code = AccessCode.None,
			ExpiryDay = -15,
			AutoIncrementBadge = true
		});

		SecurityPrinterCardConfig stored = SecurityPrinterConfigStore.Get(42);
		Assert.Equal(SecurityPrinterCardConfig.Default.Code, stored.Code);
		Assert.Equal(0, stored.ExpiryDay);
		Assert.True(stored.AutoIncrementBadge);

		SecurityPrinterConfigStore.Reset();
	}

	[Fact]
	public void Store_IgnoresNonPositiveIdsAndSupportsRemoveAndSnapshot() {
		SecurityPrinterConfigStore.Reset();

		SecurityPrinterConfigStore.SetInternal(0, new SecurityPrinterCardConfig {
			Code = AccessCode.FromParts(1, 234),
			ExpiryDay = 10
		});
		SecurityPrinterConfigStore.SetInternal(-5, new SecurityPrinterCardConfig {
			Code = AccessCode.FromParts(1, 234),
			ExpiryDay = 10
		});
		Assert.Empty(SecurityPrinterConfigStore.Snapshot());

		SecurityPrinterConfigStore.SetInternal(100, new SecurityPrinterCardConfig {
			Code = AccessCode.FromParts(3, 456),
			ExpiryDay = 25,
			AutoIncrementBadge = false
		});
		List<KeyValuePair<long, SecurityPrinterCardConfig>> snap = SecurityPrinterConfigStore.Snapshot();
		Assert.Single(snap);
		Assert.Equal(100, snap[0].Key);
		Assert.Equal("03-0456", snap[0].Value.Code.ToString());

		SecurityPrinterConfigStore.Remove(100);
		Assert.Equal(SecurityPrinterCardConfig.Default, SecurityPrinterConfigStore.Get(100));
		SecurityPrinterConfigStore.Reset();
	}

	[Fact]
	public void Config_EqualityOperators_CompareAllFields() {
		SecurityPrinterCardConfig a = new() {
			Code = AccessCode.FromParts(4, 1337),
			ExpiryDay = 10,
			AutoIncrementBadge = true
		};
		SecurityPrinterCardConfig b = a;
		SecurityPrinterCardConfig c = a;
		c.ExpiryDay = 11;

		Assert.True(a == b);
		Assert.False(a != b);
		Assert.True(a != c);
		Assert.False(a == c);
	}

	[Fact]
	public void EncoderFormatter_StepsBadgeWithWrapAround() {
		Assert.Equal(9999, SecurityPrinterEncoderFormatter.StepBadge(0, -1));
		Assert.Equal(50, SecurityPrinterEncoderFormatter.StepBadge(9950, 100));
	}

	[Fact]
	public void EncoderFormatter_ParsesSplitIssuerAndBadgeParts() {
		Assert.True(SecurityPrinterEncoderFormatter.TryParseParts("04", "0042", out AccessCode parsed));
		Assert.Equal("04-0042", parsed.ToString());

		Assert.False(SecurityPrinterEncoderFormatter.TryParseParts("100", "0001", out _));
		Assert.False(SecurityPrinterEncoderFormatter.TryParseParts("01", "10000", out _));
		Assert.False(SecurityPrinterEncoderFormatter.TryParseParts("", "0001", out _));
	}

	[Fact]
	public void EncoderFormatter_DetectsPresetsAndFormatsPlainEnglishValidity() {
		Assert.Equal(ValidityPreset.Permanent, SecurityPrinterEncoderFormatter.DetectPreset(0, 13));
		Assert.Equal(ValidityPreset.OneDay, SecurityPrinterEncoderFormatter.DetectPreset(14, 13));
		Assert.Equal(ValidityPreset.FiveDays, SecurityPrinterEncoderFormatter.DetectPreset(18, 13));
		Assert.Equal(ValidityPreset.TwentyDays, SecurityPrinterEncoderFormatter.DetectPreset(33, 13));
		Assert.Equal(ValidityPreset.Custom, SecurityPrinterEncoderFormatter.DetectPreset(25, 13));

		Assert.Equal("Permanent", SecurityPrinterEncoderFormatter.FormatValidityReadout(0, 13));
		Assert.Equal("Expires today (Day 13)", SecurityPrinterEncoderFormatter.FormatValidityReadout(13, 13));
		Assert.Equal("Valid until Day 14 (1 day)", SecurityPrinterEncoderFormatter.FormatValidityReadout(14, 13));
		Assert.Equal("Valid until Day 18 (5 days)", SecurityPrinterEncoderFormatter.FormatValidityReadout(18, 13));
		Assert.Equal("Expired (Day 10)", SecurityPrinterEncoderFormatter.FormatValidityReadout(10, 13));
	}

	[Fact]
	public void EncoderFormatter_ComputesExpiryDaysAndFormatsSummaries() {
		Assert.Equal(0, SecurityPrinterEncoderFormatter.ComputeExpiryDay(ValidityPreset.Permanent, 10));
		Assert.Equal(11, SecurityPrinterEncoderFormatter.ComputeExpiryDay(ValidityPreset.OneDay, 10));
		Assert.Equal(15, SecurityPrinterEncoderFormatter.ComputeExpiryDay(ValidityPreset.FiveDays, 10));
		Assert.Equal(30, SecurityPrinterEncoderFormatter.ComputeExpiryDay(ValidityPreset.TwentyDays, 10));

		SecurityPrinterCardConfig perm = new() {
			Code = AccessCode.FromParts(4, 1337),
			ExpiryDay = 0,
			AutoIncrementBadge = true
		};
		Assert.Equal("04-1337 +  ·  Permanent", SecurityPrinterEncoderFormatter.FormatIdleStripSummary(perm, 10));
		Assert.Equal("Permanent  ·  Next: 04-1338", SecurityPrinterEncoderFormatter.FormatPreviewSubtitle(perm.Code, 0, 10, autoIncrement: true));

		SecurityPrinterCardConfig expired = new() {
			Code = AccessCode.FromParts(4, 1337),
			ExpiryDay = 8,
			AutoIncrementBadge = false
		};
		Assert.Equal("04-1337  ·  Expired", SecurityPrinterEncoderFormatter.FormatIdleStripSummary(expired, 10));

		SecurityPrinterCardConfig active = new() {
			Code = AccessCode.FromParts(4, 1337),
			ExpiryDay = 20,
			AutoIncrementBadge = false
		};
		Assert.Equal("04-1337  ·  Day 20", SecurityPrinterEncoderFormatter.FormatIdleStripSummary(active, 10));
	}
}
