// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Linq;
using AuthorisedPersonnel.Access;
using Xunit;

namespace AuthorisedPersonnel.Tests;

/// <summary>Unit tests for MkII access codes, wildcard masks, dual-code rules, and barcode encoding.</summary>
public sealed class AccessSystemTests {
	[Theory]
	[InlineData("04-1337", 4, 1337, "04-1337")]
	[InlineData("041337", 4, 1337, "04-1337")]
	[InlineData("00-0000", 0, 0, "00-0000")]
	[InlineData("99-9999", 99, 9999, "99-9999")]
	[InlineData(" 07 - 0042 ", 7, 42, "07-0042")]
	public void AccessCode_TryParse_ValidInputs(string input, int expectedIssuer, int expectedBadge, string expectedFormatted) {
		Assert.True(AccessCode.TryParse(input, out AccessCode code));
		Assert.True(code.IsValid);
		Assert.Equal(expectedIssuer, code.Issuer);
		Assert.Equal(expectedBadge, code.Badge);
		Assert.Equal(expectedFormatted, code.ToString());
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("12345")]
	[InlineData("1234567")]
	[InlineData("04-13A7")]
	[InlineData("04-13**")]
	public void AccessCode_TryParse_RejectsInvalidInputs(string input) {
		Assert.False(AccessCode.TryParse(input, out AccessCode code));
		Assert.False(code.IsValid);
	}

	[Theory]
	[InlineData("04-****", "04-1337", true)]
	[InlineData("04-****", "05-1337", false)]
	[InlineData("04-12**", "04-1201", true)]
	[InlineData("04-12**", "04-1299", true)]
	[InlineData("04-12**", "04-1301", false)]
	[InlineData("04-1201", "04-1201", true)]
	[InlineData("04-1201", "04-1202", false)]
	[InlineData("**-1337", "99-1337", true)]
	[InlineData("**-****", "00-0000", true)]
	public void AccessMask_Matches_ExpectedCodes(string maskStr, string codeStr, bool expected) {
		Assert.True(AccessMask.TryParse(maskStr, out AccessMask mask));
		Assert.True(mask.IsSet);
		Assert.True(AccessCode.TryParse(codeStr, out AccessCode code));
		Assert.Equal(expected, mask.Matches(code));
	}

	[Fact]
	public void AccessMask_EmptyOrNone_ParsesAsUnset() {
		Assert.True(AccessMask.TryParse("", out AccessMask empty));
		Assert.False(empty.IsSet);
		Assert.Equal("NONE", empty.ToString());

		Assert.True(AccessMask.TryParse("NONE", out AccessMask none));
		Assert.False(none.IsSet);
	}

	[Theory]
	[InlineData("04-123")]
	[InlineData("04-12345")]
	[InlineData("04-12A*")]
	[InlineData("invalid")]
	public void AccessMask_TryParse_RejectsInvalidPatterns(string input) {
		Assert.False(AccessMask.TryParse(input, out AccessMask mask));
		Assert.False(mask.IsSet);
	}

	[Fact]
	public void AccessMask_Factories_BuildExpectedPatterns() {
		AccessMask issuerMask = AccessMask.FromIssuer(4);
		Assert.Equal("04-****", issuerMask.ToString());
		Assert.True(issuerMask.Matches(AccessCode.FromParts(4, 9876)));
		Assert.False(issuerMask.Matches(AccessCode.FromParts(5, 9876)));

		AccessCode badge = AccessCode.FromParts(12, 345);
		AccessMask exactMask = AccessMask.FromCode(badge);
		Assert.Equal("12-0345", exactMask.ToString());
		Assert.True(exactMask.Matches(badge));
		Assert.False(exactMask.Matches(AccessCode.FromParts(12, 346)));
	}

	[Fact]
	public void DeviceAccessRule_DualAdminAndUser_EnforcesPermissions() {
		Assert.True(AccessMask.TryParse("01-00**", out AccessMask adminMask));
		Assert.True(AccessMask.TryParse("04-1***", out AccessMask userMask));
		DeviceAccessRule rule = new(adminMask, userMask);

		AccessCode securityAdmin = AccessCode.FromParts(1, 42);
		AccessCode engineerUser = AccessCode.FromParts(4, 1205);
		AccessCode outsider = AccessCode.FromParts(9, 9999);

		Assert.True(rule.HasLock);

		// Admin can both operate and edit the lock
		Assert.True(rule.CanOperate(securityAdmin));
		Assert.True(rule.CanAdminister(securityAdmin));

		// User can operate, but cannot edit the lock
		Assert.True(rule.CanOperate(engineerUser));
		Assert.False(rule.CanAdminister(engineerUser));

		// Outsider can do neither
		Assert.False(rule.CanOperate(outsider));
		Assert.False(rule.CanAdminister(outsider));

		// Holding both cards in inventory grants admin
		Assert.True(rule.CanAdminister(new[] { outsider, engineerUser, securityAdmin }));
	}

	[Fact]
	public void DeviceAccessRule_UserOnlyLock_AllowsUserToAdminister() {
		Assert.True(AccessMask.TryParse("04-12**", out AccessMask userMask));
		DeviceAccessRule rule = new(AccessMask.None, userMask);

		AccessCode user = AccessCode.FromParts(4, 1234);
		AccessCode outsider = AccessCode.FromParts(4, 9999);

		Assert.True(rule.CanOperate(user));
		Assert.True(rule.CanAdminister(user));
		Assert.False(rule.CanOperate(outsider));
		Assert.False(rule.CanAdminister(outsider));
	}

	[Fact]
	public void DeviceAccessRule_Unlocked_AllowsEveryone() {
		DeviceAccessRule rule = DeviceAccessRule.Unlocked;
		Assert.False(rule.HasLock);
		Assert.True(rule.CanOperate(AccessCode.None));
		Assert.True(rule.CanAdminister(AccessCode.None));
	}

	[Fact]
	public void BarcodePattern_PharmacodeRoundTripsRange() {
		AccessCode[] samples = {
			new(0),
			new(1),
			AccessCode.FromParts(4, 1337),
			AccessCode.FromParts(50, 0),
			new(999999)
		};

		foreach (AccessCode sample in samples) {
			bool[] bars = BarcodePattern.Encode(sample);
			Assert.Equal(BarcodePattern.BarCount, bars.Length);
			Assert.Equal(sample, BarcodePattern.Decode(bars));
		}

		bool[] a = BarcodePattern.Encode(AccessCode.FromParts(4, 1337));
		bool[] b = BarcodePattern.Encode(AccessCode.FromParts(4, 1338));
		Assert.False(a.SequenceEqual(b));
	}
}
