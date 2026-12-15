// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Bureaucracy.Items;
using HarmonyLib;

namespace Bureaucracy.Patches;

/// <summary>
/// Exposes <see cref="CrackingCartridge"/> state on <see cref="AdvancedTablet"/>'s <c>db</c>
/// IC10 logic interface:
/// <list type="bullet">
/// <item><description><c>Setting</c>: Match state (<c>0</c> = none, <c>1</c> = User match, <c>2</c> = Admin match).</description></item>
/// <item><description><c>Ratio</c>: Last matched 6-digit code (or <c>-1</c>).</description></item>
/// <item><description><c>Mode</c>: Cloned code in cartridge memory (or <c>-1</c>).</description></item>
/// </list>
/// </summary>
[HarmonyPatch]
internal static class AdvancedTabletCrackingPatches {
	[HarmonyPatch(typeof(AdvancedTablet), nameof(AdvancedTablet.CanLogicRead))]
	[HarmonyPostfix]
	private static void AdvancedTablet_CanLogicRead_Postfix(AdvancedTablet __instance, LogicType logicType, ref bool __result) {
		if (__instance?.Cartridge is not CrackingCartridge) {
			return;
		}
		if (logicType == LogicType.Setting || logicType == LogicType.Ratio || logicType == LogicType.Mode) {
			__result = true;
		}
	}

	[HarmonyPatch(typeof(AdvancedTablet), nameof(AdvancedTablet.GetLogicValue))]
	[HarmonyPrefix]
	private static bool AdvancedTablet_GetLogicValue_Prefix(AdvancedTablet __instance, LogicType logicType, ref double __result) {
		if (__instance?.Cartridge is not CrackingCartridge cracker) {
			return true;
		}

		switch (logicType) {
			case LogicType.Setting:
				__result = cracker.MatchState;
				return false;
			case LogicType.Ratio:
				__result = cracker.MatchedCode.IsValid ? cracker.MatchedCode.Value : -1;
				return false;
			case LogicType.Mode:
				__result = cracker.ClonedCode.IsValid ? cracker.ClonedCode.Value : -1;
				return false;
			default:
				return true;
		}
	}
}
