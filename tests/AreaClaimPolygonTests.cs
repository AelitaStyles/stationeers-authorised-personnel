// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Claims;
using Stationeers.ModKit;
using Xunit;

namespace AuthorisedPersonnel.Tests;

public sealed class AreaClaimPolygonTests {
	[Fact]
	public void FewerThanThreeFlagsIsInvalid() {
		AreaClaimPolygon two = new(new[] { new Vertex2D(0f, 0f), new Vertex2D(10f, 0f) });
		Assert.False(two.IsValid);
		Assert.False(two.ContainsPoint(5f, 0f));
	}

	[Fact]
	public void UnorderedSquareFlagsProduceCorrectAreaAndContainment() {
		// Pass 4 corners in scrambled order; centroid sort must reconstruct a valid 10x10 square.
		AreaClaimPolygon poly = new(new[] {
			new Vertex2D(10f, 10f),
			new Vertex2D(0f, 0f),
			new Vertex2D(0f, 10f),
			new Vertex2D(10f, 0f)
		});

		Assert.True(poly.IsValid);
		Assert.InRange(poly.AreaSquareMeters, 99.9f, 100.1f);
		Assert.True(poly.ContainsPoint(5f, 5f));
		Assert.True(poly.ContainsPoint(0f, 5f));
		Assert.False(poly.ContainsPoint(11f, 5f));
		Assert.False(poly.ContainsPoint(-1f, 5f));
	}

	[Fact]
	public void FiveVertexPentagonComputesAreaAndContainment() {
		AreaClaimPolygon pentagon = new(new[] {
			new Vertex2D(0f, 0f),
			new Vertex2D(10f, 0f),
			new Vertex2D(12f, 6f),
			new Vertex2D(5f, 12f),
			new Vertex2D(-2f, 6f)
		});

		Assert.True(pentagon.IsValid);
		Assert.True(pentagon.AreaSquareMeters > 100f);
		Assert.True(pentagon.ContainsPoint(5f, 5f));
		Assert.False(pentagon.ContainsPoint(15f, 15f));
	}

	[Fact]
	public void PowerDrawScalesSuperlinearlyWithAreaAndMultiplier() {
		float starter = AreaClaimPolygon.ComputePowerWatts(400f);     // 20m x 20m
		float modest = AreaClaimPolygon.ComputePowerWatts(900f);      // 30m x 30m
		float medium = AreaClaimPolygon.ComputePowerWatts(2500f);     // 50m x 50m
		float compound = AreaClaimPolygon.ComputePowerWatts(10000f);  // 100m x 100m
		float town = AreaClaimPolygon.ComputePowerWatts(40000f);      // 200m x 200m

		Assert.Equal(55f, starter);
		Assert.Equal(102f, modest);
		Assert.Equal(300f, medium);
		Assert.Equal(1725f, compound);
		Assert.Equal(11625f, town);
		Assert.Equal(0f, AreaClaimPolygon.ComputePowerWatts(2500f, powerMultiplier: 0f));
		Assert.Equal(150f, AreaClaimPolygon.ComputePowerWatts(2500f, powerMultiplier: 0.5f));
		Assert.Equal(600f, AreaClaimPolygon.ComputePowerWatts(2500f, powerMultiplier: 2f));
		Assert.Equal(AreaClaimPolygon.MaxPowerWatts, AreaClaimPolygon.ComputePowerWatts(1000000f));
	}

	[Fact]
	public void OversizedFlagEdgeInvalidatesClaimUntilIntermediateFlagAdded() {
		// 40m x 10m rectangle exceeds default 30m max spacing on its long edges.
		AreaClaimPolygon tooWide = new(new[] {
			new Vertex2D(0f, 0f),
			new Vertex2D(40f, 0f),
			new Vertex2D(40f, 10f),
			new Vertex2D(0f, 10f)
		});
		Assert.True(tooWide.HasOversizedEdge);
		Assert.False(tooWide.IsValid);
		Assert.Equal(0f, tooWide.RequiredPowerWatts);

		// Adding intermediate flags along both 40m edges brings every edge to <= 20m.
		AreaClaimPolygon valid = new(new[] {
			new Vertex2D(0f, 0f),
			new Vertex2D(20f, 0f),
			new Vertex2D(40f, 0f),
			new Vertex2D(40f, 10f),
			new Vertex2D(20f, 10f),
			new Vertex2D(0f, 10f)
		});
		Assert.False(valid.HasOversizedEdge);
		Assert.True(valid.IsValid);
		Assert.InRange(valid.AreaSquareMeters, 399.9f, 400.1f);
	}

	[Fact]
	public void RoomSubclaimRespectsMaskAndExpiry() {
		RoomSubclaim sub = new() {
			RoomId = 42,
			Label = "Shop A",
			TenantMask = "07-12**",
			ExpiryDay = 15
		};

		AccessCode validTenant = AccessCode.FromParts(7, 1205);
		AccessCode wrongTenant = AccessCode.FromParts(8, 1205);

		Assert.True(sub.MatchesCode(validTenant, currentDay: 10));
		Assert.True(sub.MatchesCode(validTenant, currentDay: 15));
		Assert.False(sub.MatchesCode(validTenant, currentDay: 16));
		Assert.False(sub.MatchesCode(wrongTenant, currentDay: 10));
	}

	[Fact]
	public void PolygonOverlapDetectsPartialContainmentWrappingAndCrossingEdges() {
		AreaClaimPolygon baseSquare = new(new[] {
			new Vertex2D(0f, 0f),
			new Vertex2D(10f, 0f),
			new Vertex2D(10f, 10f),
			new Vertex2D(0f, 10f)
		});

		// Disjoint neighbour separated by 5 m.
		AreaClaimPolygon disjoint = new(new[] {
			new Vertex2D(15f, 0f),
			new Vertex2D(25f, 0f),
			new Vertex2D(25f, 10f),
			new Vertex2D(15f, 10f)
		});
		Assert.False(baseSquare.Overlaps(disjoint));
		Assert.False(disjoint.Overlaps(baseSquare));

		// Partial corner overlap.
		AreaClaimPolygon partial = new(new[] {
			new Vertex2D(8f, 8f),
			new Vertex2D(18f, 8f),
			new Vertex2D(18f, 18f),
			new Vertex2D(8f, 18f)
		});
		Assert.True(baseSquare.Overlaps(partial));
		Assert.True(partial.Overlaps(baseSquare));

		// Larger polygon wrapping completely around baseSquare with zero shared edges.
		AreaClaimPolygon wrapper = new(new[] {
			new Vertex2D(-5f, -5f),
			new Vertex2D(15f, -5f),
			new Vertex2D(15f, 15f),
			new Vertex2D(-5f, 15f)
		});
		Assert.True(baseSquare.Overlaps(wrapper));
		Assert.True(wrapper.Overlaps(baseSquare));

		// Plus-shaped crossing rectangles where no vertex of either lies inside the other.
		AreaClaimPolygon horizontal = new(new[] {
			new Vertex2D(-5f, 3f),
			new Vertex2D(15f, 3f),
			new Vertex2D(15f, 7f),
			new Vertex2D(-5f, 7f)
		});
		AreaClaimPolygon vertical = new(new[] {
			new Vertex2D(3f, -5f),
			new Vertex2D(7f, -5f),
			new Vertex2D(7f, 15f),
			new Vertex2D(3f, 15f)
		});
		Assert.True(horizontal.Overlaps(vertical));
		Assert.True(vertical.Overlaps(horizontal));
	}

	[Fact]
	public void BlastCircleIntersectionDetectsInsideEdgeAndOutsideRadii() {
		AreaClaimPolygon square = new(new[] {
			new Vertex2D(0f, 0f),
			new Vertex2D(10f, 0f),
			new Vertex2D(10f, 10f),
			new Vertex2D(0f, 10f)
		});

		// Inside polygon.
		Assert.True(square.IntersectsCircle(5f, 5f, 1f));
		// Outside by 3 m, blast radius 4 m reaches edge.
		Assert.True(square.IntersectsCircle(13f, 5f, 4f));
		// Outside by 3 m, blast radius 2.5 m falls short.
		Assert.False(square.IntersectsCircle(13f, 5f, 2.5f));
		// Diagonal corner: distance from (13, 13) to (10, 10) is sqrt(18) ~= 4.24 m.
		Assert.True(square.IntersectsCircle(13f, 13f, 4.5f));
		Assert.False(square.IntersectsCircle(13f, 13f, 4.0f));
	}

	[Fact]
	public void CanisterProvenanceEnforcesImportedVsAllOutsiderVsAllowAllPolicies() {
		// Untouched canister sitting in claim 5 is never suppressed.
		Assert.False(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockImportedOutsider, null, 5, false));
		Assert.False(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockAllOutsider, null, 5, false));

		// Outsider (human 20) picks up canister outside (claim 0), walks into claim 5, drops it, and repicks it inside claim 5.
		CanisterProvenance imported = CanisterProvenance.RecordTouch(null, actorHumanId: 20, currentClaimId: 0, actorIsMemberOfCurrentClaim: false);
		CanisterProvenance launderAttempt = CanisterProvenance.RecordTouch(imported, actorHumanId: 21, currentClaimId: 5, actorIsMemberOfCurrentClaim: false);
		Assert.Equal(0, launderAttempt.OriginClaimId);
		Assert.True(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockImportedOutsider, launderAttempt, 5, false));
		Assert.True(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockAllOutsider, launderAttempt, 5, false));
		Assert.False(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.AllowAll, launderAttempt, 5, false));

		// Base owner (human 10) handles a bottle inside claim 5; outsider (human 20) nicks it inside claim 5 and puts it in a filler.
		CanisterProvenance ownedLocal = CanisterProvenance.RecordTouch(null, actorHumanId: 10, currentClaimId: 5, actorIsMemberOfCurrentClaim: true);
		CanisterProvenance nickedInside = CanisterProvenance.RecordTouch(ownedLocal, actorHumanId: 20, currentClaimId: 5, actorIsMemberOfCurrentClaim: false);
		Assert.Equal(5, nickedInside.OriginClaimId);
		Assert.False(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockImportedOutsider, nickedInside, 5, false));
		Assert.True(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockAllOutsider, nickedInside, 5, false));

		// If the outsider takes that nicked bottle outside (claim 0) to fill it externally, its origin resets to 0 (imported).
		CanisterProvenance filledOutside = CanisterProvenance.RecordTouch(nickedInside, actorHumanId: 20, currentClaimId: 0, actorIsMemberOfCurrentClaim: false);
		Assert.Equal(0, filledOutside.OriginClaimId);
		Assert.True(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockImportedOutsider, filledOutside, 5, false));

		// Claim member's own canister is always permitted under every policy.
		Assert.False(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockAllOutsider, ownedLocal, 5, lastHandlerIsMemberOfTarget: true));
	}

	[Fact]
	public void ClaimExpiryHelperTransitionsToDerelictAndResetsOnMemberActivity() {
		const float expiryDays = 7f;
		float halfWeek = 3.5f * ClaimExpiryHelper.SecondsPerDay;
		float fullWeek = 7f * ClaimExpiryHelper.SecondsPerDay;

		float elapsed = ClaimExpiryHelper.StepInactivity(0f, halfWeek, memberActive: false, expiryDays);
		Assert.False(ClaimExpiryHelper.IsDerelict(elapsed, expiryDays));

		// Advancing past 7 days transitions to Derelict and clamps at threshold.
		elapsed = ClaimExpiryHelper.StepInactivity(elapsed, fullWeek, memberActive: false, expiryDays);
		Assert.Equal(fullWeek, elapsed);
		Assert.True(ClaimExpiryHelper.IsDerelict(elapsed, expiryDays));

		// Returning member immediately resets inactivity back to zero.
		elapsed = ClaimExpiryHelper.StepInactivity(elapsed, 1f, memberActive: true, expiryDays);
		Assert.Equal(0f, elapsed);
		Assert.False(ClaimExpiryHelper.IsDerelict(elapsed, expiryDays));

		// Disabled expiry (0 days) never marks derelict and resets accumulated inactivity.
		Assert.False(ClaimExpiryHelper.IsDerelict(fullWeek * 10f, expiryDays: 0f));
		Assert.Equal(0f, ClaimExpiryHelper.StepInactivity(halfWeek, 10f, memberActive: false, expiryDays: 0f));

		// Negative dt never rewinds accumulated inactivity.
		Assert.Equal(halfWeek, ClaimExpiryHelper.StepInactivity(halfWeek, -60f, memberActive: false, expiryDays));
	}

	[Fact]
	public void CanisterProvenanceAdoptsMemberTouchAndResetsCrossClaimTransfer() {
		CanisterProvenance imported = CanisterProvenance.RecordTouch(null, actorHumanId: 20, currentClaimId: 0, actorIsMemberOfCurrentClaim: false);

		// A member of claim 5 picking up an imported canister inside claim 5 adopts it into claim 5.
		CanisterProvenance adopted = CanisterProvenance.RecordTouch(imported, actorHumanId: 10, currentClaimId: 5, actorIsMemberOfCurrentClaim: true);
		Assert.Equal(5, adopted.OriginClaimId);
		Assert.True(adopted.LastHandlerWasClaimMember);
		Assert.False(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockImportedOutsider, adopted, 5, lastHandlerIsMemberOfTarget: true));

		// An outsider carrying a canister first touched inside claim 5 into claim 6 resets origin to imported (0).
		CanisterProvenance localOutsider = CanisterProvenance.RecordTouch(null, actorHumanId: 20, currentClaimId: 5, actorIsMemberOfCurrentClaim: false);
		CanisterProvenance movedToOtherClaim = CanisterProvenance.RecordTouch(localOutsider, actorHumanId: 20, currentClaimId: 6, actorIsMemberOfCurrentClaim: false);
		Assert.Equal(0, movedToOtherClaim.OriginClaimId);
		Assert.True(CanisterProvenance.ShouldSuppressInPeacefulClaim(ClaimPortableCanisterPolicy.BlockImportedOutsider, movedToOtherClaim, 6, lastHandlerIsMemberOfTarget: false));
	}

	[Fact]
	public void RoomSubclaimSupportsPermanentExpiryAndRejectsEmptyMask() {
		RoomSubclaim permanent = new() {
			RoomId = 99,
			Label = "Workshop",
			TenantMask = "12-****",
			ExpiryDay = 0
		};
		Assert.True(permanent.MatchesCode(AccessCode.FromParts(12, 9999), currentDay: 10000));

		RoomSubclaim empty = new() {
			RoomId = 100,
			Label = "Vacant",
			TenantMask = string.Empty,
			ExpiryDay = 0
		};
		Assert.False(empty.MatchesCode(AccessCode.FromParts(12, 9999), currentDay: 1));
	}

	[Fact]
	public void RoomSubclaimPolicyLocksSnapshottedCellsAndEnforcesPerRoomMergeRules() {
		RoomCell shopACell1 = new(0, 0, 0);
		RoomCell shopACell2 = new(2, 0, 0);
		RoomCell shopBCell1 = new(4, 0, 0);
		RoomCell hotelCell1 = new(4, 0, 2);
		RoomCell otherTenantCell = new(6, 0, 0);
		RoomCell corridorCell = new(0, 0, 2);

		RoomSubclaim shopA = new() { RoomId = 1, Label = "Shop A", TenantMask = "04-1001", ExpiryDay = 20, AllowMerge = true };
		shopA.SetCells(new[] { shopACell1, shopACell2 });

		RoomSubclaim shopB = new() { RoomId = 2, Label = "Shop B", TenantMask = "04-1001", ExpiryDay = 20, AllowMerge = true };
		shopB.SetCells(new[] { shopBCell1 });

		RoomSubclaim hotel1 = new() { RoomId = 4, Label = "Hotel 1", TenantMask = "04-1001", ExpiryDay = 20, AllowMerge = false };
		hotel1.SetCells(new[] { hotelCell1 });

		RoomSubclaim shopC = new() { RoomId = 3, Label = "Shop C", TenantMask = "05-2002", ExpiryDay = 20, AllowMerge = true };
		shopC.SetCells(new[] { otherTenantCell });

		RoomSubclaim[] leases = { shopA, shopB, hotel1, shopC };
		AccessCode[] tenantA = { AccessCode.FromParts(4, 1001) };

		// Even if vanilla RoomController merged corridorCell into RoomId=1, snapshotted cells block access outside Shop A.
		Assert.True(RoomSubclaimPolicy.CanAccessCell(leases, shopACell1, liveRoomId: 1, tenantA, currentDay: 10));
		Assert.False(RoomSubclaimPolicy.CanAccessCell(leases, corridorCell, liveRoomId: 1, tenantA, currentDay: 10));

		// Interior wall completely inside Shop A is always allowed.
		Assert.True(RoomSubclaimPolicy.CanModifyFaceBetween(
			leases, shopACell1, 1, shopACell2, 1, tenantA, currentDay: 10));

		// Exterior wall between Shop A and unleased corridor is always blocked, even though Shop A allows merge.
		Assert.False(RoomSubclaimPolicy.CanModifyFaceBetween(
			leases, shopACell1, 1, corridorCell, 9, tenantA, currentDay: 10));

		// Dividing wall between Shop B (tenant A) and Shop C (tenant C) is blocked even though both allow merge.
		Assert.False(RoomSubclaimPolicy.CanModifyFaceBetween(
			leases, shopBCell1, 2, otherTenantCell, 3, tenantA, currentDay: 10));

		// Dividing wall between Shop A and Shop B (same tenant, both AllowMerge=true): allowed.
		Assert.True(RoomSubclaimPolicy.CanModifyFaceBetween(
			leases, shopACell2, 1, shopBCell1, 2, tenantA, currentDay: 10));

		// Dividing wall between Shop B (AllowMerge=true) and Hotel 1 (AllowMerge=false, same tenant): blocked.
		Assert.False(RoomSubclaimPolicy.CanModifyFaceBetween(
			leases, shopBCell1, 2, hotelCell1, 4, tenantA, currentDay: 10));

		// If Shop A and Shop B expire, the dividing wall is blocked again.
		Assert.False(RoomSubclaimPolicy.CanModifyFaceBetween(
			leases, shopACell2, 1, shopBCell1, 2, tenantA, currentDay: 25));
	}

	[Fact]
	public void RoomSubclaimPolicyFallsBackToLiveRoomIdForLegacyUnSnapshottedLeases() {
		RoomSubclaim legacy = new() { RoomId = 7, Label = "Legacy", TenantMask = "04-****", ExpiryDay = 0 };
		AccessCode[] tenant = { AccessCode.FromParts(4, 12) };

		Assert.True(RoomSubclaimPolicy.CanAccessCell(new[] { legacy }, new RoomCell(10, 0, 10), liveRoomId: 7, tenant, currentDay: 1));
		Assert.False(RoomSubclaimPolicy.CanAccessCell(new[] { legacy }, new RoomCell(10, 0, 10), liveRoomId: 8, tenant, currentDay: 1));
		Assert.False(RoomSubclaimPolicy.CanModifyFaceBetween(
			new[] { legacy }, new RoomCell(10, 0, 10), 7, new RoomCell(12, 0, 10), 8, tenant, currentDay: 1));
	}

	[Fact]
	public void ReconcileAutoSplitsPartitionedRoomCopiesPermissionsAndAllowsRemovingOwnWall() {
		RoomCell leftA = new(0, 0, 0);
		RoomCell leftB = new(2, 0, 0);
		RoomCell rightA = new(4, 0, 0);
		RoomCell solidFrame = new(0, 0, 2);

		RoomSubclaim original = new() {
			RoomId = 1,
			GroupId = 1,
			Label = "Suite 1",
			TenantMask = "04-1001",
			ExpiryDay = 30,
			AllowMerge = false
		};
		original.SetCells(new[] { leftA, leftB, rightA, solidFrame });
		List<RoomSubclaim> subclaims = new() { original };
		AccessCode[] tenant = { AccessCode.FromParts(4, 1001) };

		// Tenant builds a wall splitting original room #1 into live rooms #1 (leftA, leftB) and #9 (rightA).
		long LiveSplit(RoomCell c) {
			if (c == leftA || c == leftB) return 1L;
			if (c == rightA) return 9L;
			return 0L;
		}

		List<long> removed = new();
		List<RoomSubclaim> updated = new();
		Assert.True(RoomSubclaimPolicy.ReconcileWithLiveRooms(subclaims, LiveSplit, removed, updated));
		Assert.Empty(removed);
		Assert.Equal(2, subclaims.Count);

		RoomSubclaim kept = subclaims.Find(s => s.RoomId == 1L);
		RoomSubclaim split = subclaims.Find(s => s.RoomId == 9L);
		Assert.NotNull(kept);
		Assert.NotNull(split);

		// Permissions and GroupId were copied cleanly; solid frame cell stayed on the primary lease.
		Assert.Equal("Suite 1", split.Label);
		Assert.Equal("04-1001", split.TenantMask);
		Assert.Equal(30, split.ExpiryDay);
		Assert.False(split.AllowMerge);
		Assert.Equal(1L, kept.GroupId);
		Assert.Equal(1L, split.GroupId);
		Assert.True(kept.ContainsCell(solidFrame));
		Assert.True(split.ContainsCell(rightA));

		// Even with AllowMerge=false, the tenant can still remove the partition wall they built inside their original room.
		Assert.True(RoomSubclaimPolicy.CanModifyFaceBetween(subclaims, leftB, 1, rightA, 9, tenant, currentDay: 10));

		// Once the tenant removes that partition wall (all cells back in live room #1), the sibling split coalesces back.
		long LiveRejoined(RoomCell c) => c == solidFrame ? 0L : 1L;
		removed.Clear();
		updated.Clear();
		Assert.True(RoomSubclaimPolicy.ReconcileWithLiveRooms(subclaims, LiveRejoined, removed, updated));
		Assert.Single(subclaims);
		Assert.Contains(9L, removed);
		Assert.True(subclaims[0].ContainsCell(rightA));
		Assert.True(subclaims[0].ContainsCell(leftA));
	}

	[Fact]
	public void DistinctMergedLeasesDoNotCoalesceAndSuppressPhantomCoveredLiveRoom() {
		RoomCell shopACell = new(0, 0, 0);
		RoomCell shopBCell = new(2, 0, 0);

		RoomSubclaim shopA = new() { RoomId = 1, GroupId = 1, Label = "Shop A", TenantMask = "04-1001", ExpiryDay = 0, AllowMerge = true };
		shopA.SetCells(new[] { shopACell });

		RoomSubclaim shopB = new() { RoomId = 2, GroupId = 2, Label = "Shop B", TenantMask = "04-1001", ExpiryDay = 0, AllowMerge = true };
		shopB.SetCells(new[] { shopBCell });

		List<RoomSubclaim> subclaims = new() { shopA, shopB };

		// Tenant knocked down the wall between Shop A and Shop B; Stationeers assigned new merged live room #15.
		static long LiveMerged(RoomCell _) => 15L;

		List<long> removed = new();
		List<RoomSubclaim> updated = new();
		Assert.False(RoomSubclaimPolicy.ReconcileWithLiveRooms(subclaims, LiveMerged, removed, updated));
		Assert.Equal(2, subclaims.Count);
		Assert.True(RoomSubclaimPolicy.AreCellsCoveredBySubclaims(subclaims, new[] { shopACell, shopBCell }));
		Assert.False(RoomSubclaimPolicy.AreCellsCoveredBySubclaims(subclaims, new[] { shopACell, new RoomCell(99, 0, 0) }));
	}

	[Fact]
	public void ContestTimersProgressThroughPrepLockAndCeasefireCountdown() {
		ContestTimers t = ContestTimers.Start(prepSeconds: 120f, minDurationSeconds: 300f);
		Assert.True(t.IsPrepActive);
		Assert.True(t.IsCeasefireLocked);
		Assert.False(t.IsCeasefirePending);

		// Prep counts down while minimum lock stays untouched.
		t = t.Step(60f, hasContestPair: true, out bool done);
		Assert.False(done);
		Assert.Equal(60f, t.PrepRemaining);
		Assert.Equal(300f, t.LockRemaining);

		// Prep finishes; live contest starts with full minimum ceasefire lock.
		t = t.Step(60f, hasContestPair: true, out done);
		Assert.False(done);
		Assert.False(t.IsPrepActive);
		Assert.True(t.IsCeasefireLocked);
		Assert.Equal(300f, t.LockRemaining);

		// Lock expires; ceasefire can now be requested.
		t = t.Step(300f, hasContestPair: true, out done);
		Assert.False(done);
		Assert.False(t.IsCeasefireLocked);

		// Ceasefire wind-down counts down and signals completion at zero.
		t = ContestTimers.BeginCeasefire(120f);
		Assert.True(t.IsCeasefirePending);
		t = t.Step(90f, hasContestPair: true, out done);
		Assert.False(done);
		Assert.Equal(30f, t.CeasefireRemaining);

		t = t.Step(30f, hasContestPair: true, out done);
		Assert.True(done);
		Assert.False(t.IsCeasefirePending);
	}

	[Fact]
	public void OversizedEdgePolygonStillExposesGeometryForRoomDiscovery() {
		AreaClaimPolygon wide = new(new[] {
			new Vertex2D(-167.5f, -33.0f),
			new Vertex2D(-122.5f, -38.5f),
			new Vertex2D(-122.0f, 7.5f),
			new Vertex2D(-169.0f, 6.5f)
		}, maxEdgeLengthMeters: 30f);

		Assert.True(wide.HasOversizedEdge);
		Assert.False(wide.IsValid);
		Assert.True(wide.HasGeometry);
		Assert.True(wide.ContainsPoint(-147.0f, -9.0f));
		Assert.True(wide.ContainsPoint(-139.0f, -9.0f));
		Assert.False(wide.ContainsPoint(0f, 0f));
	}

	[Fact]
	public void PlacementPreviewLinksPickExactPerimeterNeighbours() {
		// Three corners of a 40m x 40m square; placing the fourth corner at (40, 40)
		// must link to (40, 0) and (0, 40) rather than the diagonal corner (0, 0).
		Vertex2D[] existing = {
			new Vertex2D(0f, 0f),
			new Vertex2D(40f, 0f),
			new Vertex2D(0f, 40f)
		};
		ClaimFlagPlacementMath.PreviewLinks links = ClaimFlagPlacementMath.FindAdjacentLinks(existing, new Vertex2D(40f, 40f));

		Assert.Equal(2, links.Count);
		Assert.DoesNotContain(0, new[] { links.FirstIndex, links.SecondIndex });
		Assert.InRange(links.FirstDistanceMeters, 39.9f, 40.1f);
		Assert.InRange(links.SecondDistanceMeters, 39.9f, 40.1f);
		Assert.Equal("40 m · 40 m / 60 m", ClaimFlagPlacementMath.FormatHudSummary(links, 60f));
	}

	[Fact]
	public void PlacementPreviewHandlesZeroAndOneExistingFlags() {
		ClaimFlagPlacementMath.PreviewLinks empty = ClaimFlagPlacementMath.FindAdjacentLinks(System.Array.Empty<Vertex2D>(), new Vertex2D(5f, 5f));
		Assert.Equal(0, empty.Count);
		Assert.Equal(string.Empty, ClaimFlagPlacementMath.FormatHudSummary(empty, 60f));

		ClaimFlagPlacementMath.PreviewLinks single = ClaimFlagPlacementMath.FindAdjacentLinks(new[] { new Vertex2D(0f, 0f) }, new Vertex2D(30f, 40f));
		Assert.Equal(1, single.Count);
		Assert.Equal(0, single.FirstIndex);
		Assert.InRange(single.FirstDistanceMeters, 49.9f, 50.1f);
		Assert.Equal("50 m / 60 m", ClaimFlagPlacementMath.FormatHudSummary(single, 60f));
	}
}
