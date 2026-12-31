// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.UI;

/// <summary>
/// Standalone uGUI tablet screen view owned by <see cref="Items.AccessControllerMkII"/>.
/// </summary>
internal sealed class AccessControllerScreenView {
	private readonly GameObject _uiRoot;
	private readonly TextMeshProUGUI _targetLabel;
	private readonly TextMeshProUGUI _adminLabel;
	private readonly TextMeshProUGUI _userLabel;
	private readonly TextMeshProUGUI _statusLabel;

	/// <summary>Whether the underlying uGUI root object is still alive.</summary>
	public bool IsReady => _uiRoot != null;

	/// <summary>Builds the MkII Access Controller tablet screen layout beneath <paramref name="host"/>.</summary>
	public AccessControllerScreenView(RectTransform host) {
		TabletScreenHost.SoftHideChildren(host);

		_uiRoot = UiPrimitives.CreateChild(host, "MkIIAccessScreen", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
		UiPrimitives.StretchFull(_uiRoot.GetComponent<RectTransform>());
		_uiRoot.GetComponent<Image>().color = ScreenTheme.LcdBlack;
		UiPrimitives.ConfigureVerticalLayout(_uiRoot.GetComponent<VerticalLayoutGroup>(), spacing: 10f, padding: new RectOffset(14, 14, 14, 14), expandHeight: false);

		TextMeshProUGUI header = UiPrimitives.CreateLabel(_uiRoot.transform, "ACCESS MKII", 18f, ScreenTheme.TextPrimary, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(header, 26f, flexibleWidth: 1f);

		_targetLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "NO TARGET", 15f, ScreenTheme.TextMuted, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_targetLabel, 24f, flexibleWidth: 1f);

		_adminLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "ADMIN: ----", 16f, ScreenTheme.TextPrimary, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_adminLabel, 26f, flexibleWidth: 1f);

		_userLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "USER:  ----", 16f, ScreenTheme.TextPrimary, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_userLabel, 26f, flexibleWidth: 1f);

		_statusLabel = UiPrimitives.CreateLabel(_uiRoot.transform, string.Empty, 13f, ScreenTheme.VariantDanger, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_statusLabel, 24f, flexibleWidth: 1f);
		_statusLabel.gameObject.SetActive(false);
	}

	/// <summary>Updates all screen text lines in one call.</summary>
	public void SetText(string target, string adminLine, string userLine, string status = null) {
		_targetLabel.text = target;
		_targetLabel.color = string.Equals(target, "NO TARGET", System.StringComparison.Ordinal)
			? ScreenTheme.TextMuted
			: ScreenTheme.TextPrimary;
		_adminLabel.text = adminLine;
		_userLabel.text = userLine;

		bool hasStatus = !string.IsNullOrEmpty(status);
		_statusLabel.text = status ?? string.Empty;
		if (_statusLabel.gameObject.activeSelf != hasStatus) {
			_statusLabel.gameObject.SetActive(hasStatus);
		}
	}
}
