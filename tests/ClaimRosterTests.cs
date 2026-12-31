// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using AuthorisedPersonnel.Claims;
using Xunit;

namespace AuthorisedPersonnel.Tests;

public sealed class ClaimRosterTests {
	[Theory]
	[InlineData(true, false, false, true)]
	[InlineData(true, true, false, true)]
	[InlineData(true, true, true, true)]
	[InlineData(false, true, true, true)]
	[InlineData(false, true, false, false)]
	[InlineData(false, false, true, false)]
	[InlineData(false, false, false, false)]
	public void CanRegisterSelfEnforcesAdminOrOpenUserPolicy(
		bool isAdmin,
		bool isUser,
		bool registrationOpen,
		bool expected
	) {
		Assert.Equal(expected, ClaimRosterRules.CanRegisterSelf(isAdmin, isUser, registrationOpen));
	}

	[Fact]
	public void CanRemoveMemberAllowsAdminOrSelfOnly() {
		Assert.True(ClaimRosterRules.CanRemoveMember(actorIsAdmin: true, actorClientId: 100UL, targetClientId: 200UL));
		Assert.True(ClaimRosterRules.CanRemoveMember(actorIsAdmin: false, actorClientId: 200UL, targetClientId: 200UL));
		Assert.False(ClaimRosterRules.CanRemoveMember(actorIsAdmin: false, actorClientId: 100UL, targetClientId: 200UL));
		Assert.False(ClaimRosterRules.CanRemoveMember(actorIsAdmin: true, actorClientId: 100UL, targetClientId: 0UL));
	}

	[Fact]
	public void IsMemberEnforcesExplicitRosterOncePopulated() {
		List<ClaimMember> roster = new() {
			new ClaimMember { ClientId = 76561198000000001UL, Name = "Alice" }
		};

		Assert.True(ClaimRosterRules.IsMember(roster, 76561198000000001UL, hasMkIILock: true, actorIsAdmin: false));
		Assert.False(ClaimRosterRules.IsMember(roster, 76561198000000002UL, hasMkIILock: true, actorIsAdmin: true));
		Assert.False(ClaimRosterRules.IsMember(roster, 76561198000000002UL, hasMkIILock: false, actorIsAdmin: false));
		Assert.False(ClaimRosterRules.IsMember(roster, 0UL, hasMkIILock: false, actorIsAdmin: true));
	}

	[Fact]
	public void IsMemberFallsBackGracefullyWhenRosterIsEmpty() {
		List<ClaimMember> empty = new();

		Assert.True(ClaimRosterRules.IsMember(empty, 100UL, hasMkIILock: false, actorIsAdmin: false));
		Assert.True(ClaimRosterRules.IsMember(empty, 100UL, hasMkIILock: true, actorIsAdmin: true));
		Assert.False(ClaimRosterRules.IsMember(empty, 100UL, hasMkIILock: true, actorIsAdmin: false));
	}

	[Fact]
	public void UpsertMemberAddsUpdatesSanitisesAndRespectsMaxCap() {
		List<ClaimMember> roster = new();

		Assert.False(ClaimRosterRules.UpsertMember(null, 100UL, "Alice"));
		Assert.False(ClaimRosterRules.UpsertMember(roster, 0UL, "Alice"));

		Assert.True(ClaimRosterRules.UpsertMember(roster, 12345UL, "   "));
		Assert.Single(roster);
		Assert.Equal("Player 2345", roster[0].Name);

		Assert.True(ClaimRosterRules.UpsertMember(roster, 12345UL, "Aelita\u0001_LongDisplayNameExceedingLimit"));
		Assert.Single(roster);
		Assert.Equal(24, roster[0].Name.Length);
		Assert.DoesNotContain('\u0001', roster[0].Name);

		for (ulong id = 1; id < (ulong)ClaimRosterRules.MaxMembers; id++) {
			Assert.True(ClaimRosterRules.UpsertMember(roster, id, $"Member {id}"));
		}
		Assert.Equal(ClaimRosterRules.MaxMembers, roster.Count);

		// Adding a new player past capacity fails, while updating an existing member succeeds.
		Assert.False(ClaimRosterRules.UpsertMember(roster, 999999UL, "Overflow"));
		Assert.True(ClaimRosterRules.UpsertMember(roster, 12345UL, "Aelita"));
		Assert.Equal("Aelita", roster[0].Name);
	}

	[Fact]
	public void RemoveMemberDeletesMatchingClientId() {
		List<ClaimMember> roster = new() {
			new ClaimMember { ClientId = 10UL, Name = "One" },
			new ClaimMember { ClientId = 20UL, Name = "Two" }
		};

		Assert.False(ClaimRosterRules.RemoveMember(null, 10UL));
		Assert.False(ClaimRosterRules.RemoveMember(roster, 0UL));
		Assert.False(ClaimRosterRules.RemoveMember(roster, 99UL));

		Assert.True(ClaimRosterRules.RemoveMember(roster, 10UL));
		Assert.Single(roster);
		Assert.Equal(20UL, roster[0].ClientId);
	}
}
