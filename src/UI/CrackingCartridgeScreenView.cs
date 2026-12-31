// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Items;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.UI;

/// <summary>
/// Standalone uGUI tablet screen view owned by <see cref="CrackingCartridge"/>.
/// </summary>
internal sealed class CrackingCartridgeScreenView {
	private readonly GameObject _uiRoot;
	private readonly TextMeshProUGUI _targetLabel;
	private readonly TextMeshProUGUI _probeLabel;
	private readonly TextMeshProUGUI _matchLabel;
	private readonly TextMeshProUGUI _memoryLabel;

	/// <summary>Whether the underlying uGUI root object is still alive.</summary>
	public bool IsReady => _uiRoot != null;

	/// <summary>Builds the ID Cracker tablet screen layout beneath <paramref name="host"/>.</summary>
	public CrackingCartridgeScreenView(RectTransform host) {
		TabletScreenHost.SoftHideChildren(host);

		_uiRoot = UiPrimitives.CreateChild(host, "CrackingScreen", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
		UiPrimitives.StretchFull(_uiRoot.GetComponent<RectTransform>());
		_uiRoot.GetComponent<Image>().color = ScreenTheme.LcdBlack;
		UiPrimitives.ConfigureVerticalLayout(_uiRoot.GetComponent<VerticalLayoutGroup>(), spacing: 10f, padding: new RectOffset(14, 14, 14, 14), expandHeight: false);

		TextMeshProUGUI header = UiPrimitives.CreateLabel(_uiRoot.transform, "ID CRACKER", 18f, ScreenTheme.TextPrimary, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(header, 26f, flexibleWidth: 1f);

		_targetLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "TGT: NONE", 14f, ScreenTheme.TextMuted, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_targetLabel, 22f, flexibleWidth: 1f);

		_probeLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "CARD: NONE", 14f, ScreenTheme.TextPrimary);
		UiPrimitives.SetFixedHeight(_probeLabel, 22f, flexibleWidth: 1f);

		_matchLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "READY", 16f, ScreenTheme.TextMuted, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_matchLabel, 26f, flexibleWidth: 1f);

		_memoryLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "MEM: EMPTY", 14f, ScreenTheme.TextMuted, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_memoryLabel, 22f, flexibleWidth: 1f);
	}

	/// <summary>Updates all screen labels from the cartridge's live cracking and memory state.</summary>
	public void UpdateDisplay(
		string targetName,
		AccessCardMkII otherCard,
		int attemptsCount,
		int matchState,
		AccessCode matchedCode,
		string statusMessage,
		AccessCode clonedCode
	) {
		bool hasTarget = !string.IsNullOrEmpty(targetName);
		_targetLabel.text = hasTarget ? $"TGT: {targetName.ToUpperInvariant()}" : "TGT: NONE";
		_targetLabel.color = hasTarget ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;

		_probeLabel.text = FormatProbeLine(otherCard, attemptsCount);
		_probeLabel.color = otherCard != null ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;

		UpdateMatchLabel(matchState, matchedCode, statusMessage);

		_memoryLabel.text = clonedCode.IsValid ? $"MEM: {clonedCode}" : "MEM: EMPTY";
		_memoryLabel.color = clonedCode.IsValid ? ScreenTheme.TextPrimary : ScreenTheme.TextMuted;
	}

	/// <summary>Formats the off-hand card or cracking probe status line.</summary>
	private static string FormatProbeLine(AccessCardMkII otherCard, int attemptsCount) {
		if (otherCard is AccessCardCracker cracker) {
			return $"PROBE: {cracker.CardCode} (#{attemptsCount})";
		}
		if (otherCard != null) {
			return $"CARD: {otherCard.CardCode}";
		}
		return "CARD: NONE";
	}

	/// <summary>Updates the central match readout from User/Admin hit state or idle status text.</summary>
	private void UpdateMatchLabel(int matchState, AccessCode matchedCode, string statusMessage) {
		if (matchState == 2) {
			_matchLabel.text = $"ADMIN: {matchedCode}";
			_matchLabel.color = UiTheme.TextWarning;
		} else if (matchState == 1) {
			_matchLabel.text = $"USER: {matchedCode}";
			_matchLabel.color = UiTheme.TextSuccess;
		} else {
			_matchLabel.text = statusMessage;
			_matchLabel.color = ScreenTheme.TextMuted;
		}
	}
}
