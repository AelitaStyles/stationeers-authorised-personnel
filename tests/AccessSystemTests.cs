// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Linq;
using Bureaucracy.Access;
using Xunit;

namespace Bureaucracy.Tests;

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
	public void BarcodePattern_IsDeterministicAndHasValidGuards() {
		AccessCode a = AccessCode.FromParts(4, 1337);
		AccessCode b = AccessCode.FromParts(4, 1338);

		bool[] patA1 = BarcodePattern.Encode(a);
		bool[] patA2 = BarcodePattern.Encode(a);
		bool[] patB = BarcodePattern.Encode(b);

		Assert.Equal(BarcodePattern.ModuleCount, patA1.Length);
		Assert.True(patA1.SequenceEqual(patA2));
		Assert.False(patA1.SequenceEqual(patB));

		// Start guard: 101
		Assert.True(patA1[0]);
		Assert.False(patA1[1]);
		Assert.True(patA1[2]);

		// End guard: 101
		Assert.True(patA1[^3]);
		Assert.False(patA1[^2]);
		Assert.True(patA1[^1]);
	}
}
