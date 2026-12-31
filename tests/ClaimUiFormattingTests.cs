// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using AuthorisedPersonnel.Claims;
using Xunit;

namespace AuthorisedPersonnel.Tests;

public sealed class ClaimUiFormattingTests {
	[Fact]
	public void LeasePresetDetectionSteppingAndFormattingWorkCleanly() {
		Assert.Equal(RoomLeasePreset.Permanent, ClaimUiFormatting.DetectLeasePreset(0, currentDay: 14));
		Assert.Equal(RoomLeasePreset.FiveDays, ClaimUiFormatting.DetectLeasePreset(19, currentDay: 14));
		Assert.Equal(RoomLeasePreset.ThirtyDays, ClaimUiFormatting.DetectLeasePreset(44, currentDay: 14));
		Assert.Equal(RoomLeasePreset.Custom, ClaimUiFormatting.DetectLeasePreset(25, currentDay: 14));

		Assert.Equal(RoomLeasePreset.OneDay, ClaimUiFormatting.StepLeasePreset(RoomLeasePreset.Permanent, +1));
		Assert.Equal(RoomLeasePreset.ThirtyDays, ClaimUiFormatting.StepLeasePreset(RoomLeasePreset.Permanent, -1));
		Assert.Equal(RoomLeasePreset.Permanent, ClaimUiFormatting.StepLeasePreset(RoomLeasePreset.Custom, +1));

		Assert.Equal(0, ClaimUiFormatting.ComputeLeaseExpiryDay(RoomLeasePreset.Permanent, 14));
		Assert.Equal(19, ClaimUiFormatting.ComputeLeaseExpiryDay(RoomLeasePreset.FiveDays, 14));
		Assert.Equal(44, ClaimUiFormatting.ComputeLeaseExpiryDay(RoomLeasePreset.ThirtyDays, 14));

		Assert.Equal("Permanent", ClaimUiFormatting.FormatLeaseStepperLabel(0, 14));
		Assert.Equal("5 Days", ClaimUiFormatting.FormatLeaseStepperLabel(19, 14));
		Assert.Equal("Expired (Day 10)", ClaimUiFormatting.FormatLeaseStepperLabel(10, 14));
		Assert.Equal("Day 14 -> Day 19", ClaimUiFormatting.FormatLeaseCaption(19, 14));
		Assert.Equal("Expired Day 10", ClaimUiFormatting.FormatLeaseCaption(10, 14));
		Assert.Equal("Permanent", ClaimUiFormatting.FormatLeaseCaption(0, 14));
	}

	[Fact]
	public void SortRoomIdsPinsActiveLeasesThenExpiredThenUnleased() {
		List<long> ids = new() { 5, 2, 4, 1, 3 };
		List<RoomSubclaim> subclaims = new() {
			new RoomSubclaim { RoomId = 4, Label = "Bay A", TenantMask = "01-****", ExpiryDay = 0 },
			new RoomSubclaim { RoomId = 3, Label = "Expired Shop", TenantMask = "02-****", ExpiryDay = 5 },
			new RoomSubclaim { RoomId = 2, Label = "Lab", TenantMask = "03-****", ExpiryDay = 20 }
		};

		ClaimUiFormatting.SortRoomIds(ids, subclaims, currentDay: 10);

		Assert.Equal(new long[] { 2, 4, 3, 1, 5 }, ids);
		Assert.Equal("8 m³", ClaimUiFormatting.FormatRoomVolume(1));
		Assert.Equal("1504 m³", ClaimUiFormatting.FormatRoomVolume(188));
		Assert.Equal(string.Empty, ClaimUiFormatting.FormatRoomVolume(0));
	}

	[Fact]
	public void ContestRulesSummaryAndOwnershipGatesWorkCleanly() {
		ContestRulesSummary peaceful = ClaimUiFormatting.BuildContestRulesSummary(AreaClaimStatus.Active, isServerClaim: false);
		Assert.Equal("FULL", peaceful.Protection);
		Assert.False(peaceful.CombatOpen);
		Assert.False(peaceful.CrackingOpen);

		ContestRulesSummary contested = ClaimUiFormatting.BuildContestRulesSummary(AreaClaimStatus.Contested, isServerClaim: false);
		Assert.Equal("DISABLED", contested.Protection);
		Assert.True(contested.CombatOpen);
		Assert.True(contested.CrackingOpen);

		ContestRulesSummary derelict = ClaimUiFormatting.BuildContestRulesSummary(AreaClaimStatus.Derelict, isServerClaim: false);
		Assert.Equal("COMBAT ONLY", derelict.Protection);
		Assert.False(derelict.CombatOpen);
		Assert.True(derelict.CrackingOpen);

		ContestRulesSummary server = ClaimUiFormatting.BuildContestRulesSummary(AreaClaimStatus.Active, isServerClaim: true);
		Assert.Equal("EXEMPT", server.Protection);
		Assert.False(server.CrackingOpen);

		// Members cannot seize a claim they already own; non-members can seize live-contested or derelict claims.
		Assert.False(ClaimUiFormatting.CanSeizeClaim(AreaClaimStatus.Contested, isServerClaim: false, isLiveContest: true, actorIsMember: true));
		Assert.True(ClaimUiFormatting.CanSeizeClaim(AreaClaimStatus.Contested, isServerClaim: false, isLiveContest: true, actorIsMember: false));
		Assert.False(ClaimUiFormatting.CanSeizeClaim(AreaClaimStatus.Active, isServerClaim: false, isLiveContest: false, actorIsMember: false));
		Assert.True(ClaimUiFormatting.CanSeizeClaim(AreaClaimStatus.Derelict, isServerClaim: false, isLiveContest: false, actorIsMember: false));

		// Ceasefire requires active contest and roster membership (or an empty roster).
		Assert.True(ClaimUiFormatting.CanCallCeasefire(contestedWithClaimId: 1, memberCount: 2, actorIsMember: true));
		Assert.False(ClaimUiFormatting.CanCallCeasefire(contestedWithClaimId: 1, memberCount: 2, actorIsMember: false));
		Assert.True(ClaimUiFormatting.CanCallCeasefire(contestedWithClaimId: 1, memberCount: 0, actorIsMember: false));

		// Owners can dissolve their own claim at any time; non-members only during a live contest or when derelict.
		Assert.True(ClaimUiFormatting.CanDissolveClaim(AreaClaimStatus.Active, isServerClaim: false, isLiveContest: false, memberCount: 1, actorIsMember: true));
		Assert.False(ClaimUiFormatting.CanDissolveClaim(AreaClaimStatus.Active, isServerClaim: false, isLiveContest: false, memberCount: 1, actorIsMember: false));
		Assert.True(ClaimUiFormatting.CanDissolveClaim(AreaClaimStatus.Contested, isServerClaim: false, isLiveContest: true, memberCount: 1, actorIsMember: false));
		Assert.True(ClaimUiFormatting.CanDissolveClaim(AreaClaimStatus.Derelict, isServerClaim: false, isLiveContest: false, memberCount: 1, actorIsMember: false));
		Assert.False(ClaimUiFormatting.CanDissolveClaim(AreaClaimStatus.Active, isServerClaim: true, isLiveContest: false, memberCount: 1, actorIsMember: true));

		Assert.Equal("2:00", ClaimUiFormatting.FormatCountdown(120f));
		Assert.Equal("1:05", ClaimUiFormatting.FormatCountdown(64.2f));
		Assert.Equal("45s", ClaimUiFormatting.FormatCountdown(44.1f));
	}
}
