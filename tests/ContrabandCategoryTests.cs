// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using AuthorisedPersonnel.Api;
using Xunit;

namespace AuthorisedPersonnel.Tests;

public class ContrabandCategoryTests {
	[Theory]
	[InlineData("ItemSecurityPistol", ContrabandCategory.Firearms)]
	[InlineData("ItemPistolMagazine", ContrabandCategory.Firearms)]
	[InlineData("ItemTaser", ContrabandCategory.StunAndRestraints)]
	[InlineData("ItemHandcuffs", ContrabandCategory.StunAndRestraints)]
	[InlineData("ItemMiningCharge", ContrabandCategory.Explosives)]
	[InlineData("AccessCardCracker", ContrabandCategory.HackingAndFirmware)]
	[InlineData("ItemBootlegSecurityPrinterFirmwareDisk", ContrabandCategory.HackingAndFirmware)]
	[InlineData("ItemKitMusicMachines", ContrabandCategory.MusicAndMedia)]
	[InlineData("ItemSoundCartridgeSynth", ContrabandCategory.MusicAndMedia)]
	[InlineData("ItemCrowbar", ContrabandCategory.None)]
	[InlineData("ItemSecurityLicense", ContrabandCategory.None)]
	[InlineData("AccessCardMkII", ContrabandCategory.None)]
	[InlineData("AccessCardRed", ContrabandCategory.None)]
	public void BuiltInPrefabsResolveExpectedCategories(string prefabName, ContrabandCategory expected) {
		Assert.Equal(expected, ContrabandRegistry.GetPrefabCategory(prefabName));
	}

	[Theory]
	[InlineData("ItemMiningCharge", ContrabandPolicy.AlwaysContraband, FriskItemKind.Contraband, false)]
	[InlineData("AccessCardCracker", ContrabandPolicy.AlwaysContraband, FriskItemKind.Contraband, true)]
	[InlineData("ItemSecurityPistol", ContrabandPolicy.ConditionalContraband, FriskItemKind.Contraband, false)]
	[InlineData("ItemPistolMagazine", ContrabandPolicy.ConditionalContraband, FriskItemKind.Contraband, true)]
	[InlineData("ItemSecurityLicense", ContrabandPolicy.FriskOnly, FriskItemKind.Credential, true)]
	[InlineData("AccessCardMkII", ContrabandPolicy.FriskOnly, FriskItemKind.Credential, true)]
	[InlineData("AccessCardWhite", ContrabandPolicy.FriskOnly, FriskItemKind.Credential, true)]
	[InlineData("ItemCrowbar", ContrabandPolicy.FriskOnly, FriskItemKind.TroubleItem, false)]
	[InlineData("ItemWireCutters", ContrabandPolicy.FriskOnly, FriskItemKind.TroubleItem, true)]
	[InlineData("ItemPotato", ContrabandPolicy.None, FriskItemKind.None, false)]
	public void BuiltInPrefabsResolveExpectedFriskRules(
		string prefabName,
		ContrabandPolicy expectedPolicy,
		FriskItemKind expectedKind,
		bool expectedConcealable
	) {
		ContrabandRule rule = ContrabandRegistry.GetPrefabRule(prefabName);
		Assert.Equal(expectedPolicy, rule.Policy);
		Assert.Equal(expectedKind, rule.FriskKind);
		Assert.Equal(expectedConcealable, rule.IsConcealable);
	}

	[Fact]
	public void FilterMaskExcludesDisabledCategories() {
		ContrabandCategory miningCheckpoint = ContrabandCategory.All & ~ContrabandCategory.Explosives;

		Assert.False(ContrabandRegistry.Matches("ItemMiningCharge", miningCheckpoint));
		Assert.True(ContrabandRegistry.Matches("ItemSecurityPistol", miningCheckpoint));
		Assert.True(ContrabandRegistry.Matches("AccessCardCracker", miningCheckpoint));
		Assert.False(ContrabandRegistry.Matches("ItemSecurityPistol", ContrabandCategory.None));
	}

	[Fact]
	public void SanitiseMaskStripsOutOfRangeBits() {
		Assert.Equal(ContrabandCategory.All, ContrabandRegistry.SanitiseMask(0xFFFF));
		Assert.Equal(ContrabandCategory.None, ContrabandRegistry.SanitiseMask(0));
		Assert.Equal(ContrabandCategory.Firearms | ContrabandCategory.Explosives, ContrabandRegistry.SanitiseMask(1 | 4 | 128));
	}

	[Fact]
	public void CustomRegistrationsSupportAllThreePoliciesAndPrefixes() {
		const string alwaysPrefab = "ItemTestAlwaysBomb";
		const string conditionalPrefab = "ItemTestLicensedDrug";
		const string friskCredential = "ItemTestPilotLicence";
		const string friskPrefix = "ItemTestKeycard";
		try {
			ContrabandRegistry.RegisterPrefabRule(alwaysPrefab, ContrabandRule.Always(ContrabandCategory.Explosives, concealable: false));
			ContrabandRule alwaysRule = ContrabandRegistry.GetPrefabRule(alwaysPrefab);
			Assert.Equal(ContrabandPolicy.AlwaysContraband, alwaysRule.Policy);
			Assert.True(alwaysRule.IsScannerContraband);
			Assert.False(alwaysRule.IsConcealable);

			ContrabandRegistry.RegisterPrefabRule(conditionalPrefab, ContrabandRule.Conditional(ContrabandCategory.Other, concealable: true));
			ContrabandRule condRule = ContrabandRegistry.GetPrefabRule(conditionalPrefab);
			Assert.Equal(ContrabandPolicy.ConditionalContraband, condRule.Policy);
			Assert.True(condRule.IsScannerContraband);
			Assert.True(condRule.IsConcealable);

			ContrabandRegistry.RegisterPrefabRule(friskCredential, ContrabandRule.Frisk(isCredential: true, concealable: true));
			ContrabandRule credRule = ContrabandRegistry.GetPrefabRule(friskCredential);
			Assert.Equal(ContrabandPolicy.FriskOnly, credRule.Policy);
			Assert.False(credRule.IsScannerContraband);
			Assert.True(credRule.IsFriskRelevant);
			Assert.Equal(FriskItemKind.Credential, credRule.FriskKind);
			Assert.Equal(ContrabandCategory.None, ContrabandRegistry.GetPrefabCategory(friskCredential));

			ContrabandRegistry.RegisterPrefixRule(friskPrefix, ContrabandRule.Frisk(isCredential: true, concealable: true));
			ContrabandRule prefixRule = ContrabandRegistry.GetPrefabRule("ItemTestKeycardGold");
			Assert.Equal(ContrabandPolicy.FriskOnly, prefixRule.Policy);
			Assert.Equal(FriskItemKind.Credential, prefixRule.FriskKind);
		} finally {
			ContrabandRegistry.UnregisterPrefab(alwaysPrefab);
			ContrabandRegistry.UnregisterPrefab(conditionalPrefab);
			ContrabandRegistry.UnregisterPrefab(friskCredential);
			ContrabandRegistry.UnregisterPrefix(friskPrefix);
		}
	}

	[Fact]
	public void FriskConcealmentRespectsExposureScannerRevealAndDeterminism() {
		// Exposed items, non-concealable items, and scanner-revealed items are never missed.
		Assert.Equal(0f, FriskConcealment.GetMissChance(isConcealable: true, FriskSlotExposure.Exposed, revealedByScanner: false));
		Assert.Equal(0f, FriskConcealment.GetMissChance(isConcealable: false, FriskSlotExposure.DeepNested, revealedByScanner: false));
		Assert.Equal(0f, FriskConcealment.GetMissChance(isConcealable: true, FriskSlotExposure.DeepNested, revealedByScanner: true));
		Assert.True(FriskConcealment.GetMissChance(isConcealable: true, FriskSlotExposure.Stashed, revealedByScanner: false) > 0f);
		Assert.True(
			FriskConcealment.GetMissChance(isConcealable: true, FriskSlotExposure.DeepNested, revealedByScanner: false)
			> FriskConcealment.GetMissChance(isConcealable: true, FriskSlotExposure.Stashed, revealedByScanner: false)
		);

		// Deterministic per (sessionSeed, officerId, itemId) to prevent frisk-spam.
		bool first = FriskConcealment.ShouldMiss(12345, officerId: 100L, itemId: 9001L, true, FriskSlotExposure.DeepNested, false);
		bool second = FriskConcealment.ShouldMiss(12345, officerId: 100L, itemId: 9001L, true, FriskSlotExposure.DeepNested, false);
		Assert.Equal(first, second);

		// Across many items, a deep-nested concealable item should have both hits and misses.
		int misses = 0;
		const int samples = 200;
		for (long id = 1; id <= samples; id++) {
			if (FriskConcealment.ShouldMiss(42, officerId: 7L, itemId: id, true, FriskSlotExposure.DeepNested, false)) {
				misses++;
			}
		}
		Assert.InRange(misses, 35, 110);

		// Scanner reveal clears all misses immediately.
		for (long id = 1; id <= samples; id++) {
			Assert.False(FriskConcealment.ShouldMiss(42, officerId: 7L, itemId: id, true, FriskSlotExposure.DeepNested, revealedByScanner: true));
		}
	}
}
