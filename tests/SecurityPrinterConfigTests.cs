// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Bureaucracy.Access;
using Bureaucracy.Printer;
using Xunit;

namespace Bureaucracy.Tests;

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

		long notifiedId = 0;
		void Handler(long id, SecurityPrinterCardConfig _) => notifiedId = id;
		SecurityPrinterConfigStore.ConfigChanged += Handler;
		try {
			SecurityPrinterConfigStore.SetInternal(100, new SecurityPrinterCardConfig {
				Code = AccessCode.FromParts(3, 456),
				ExpiryDay = 25,
				AutoIncrementBadge = false
			});
		} finally {
			SecurityPrinterConfigStore.ConfigChanged -= Handler;
		}

		Assert.Equal(100, notifiedId);
		List<KeyValuePair<long, SecurityPrinterCardConfig>> snap = SecurityPrinterConfigStore.Snapshot();
		Assert.Single(snap);
		Assert.Equal(100, snap[0].Key);
		Assert.Equal("03-0456", snap[0].Value.Code.ToString());

		SecurityPrinterConfigStore.Remove(100);
		Assert.Equal(SecurityPrinterCardConfig.Default, SecurityPrinterConfigStore.Get(100));
		SecurityPrinterConfigStore.Reset();
	}
}
