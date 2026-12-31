// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using AuthorisedPersonnel.Api;
using AuthorisedPersonnel.Restraints;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AuthorisedPersonnel.UI;

/// <summary>
/// Builds and updates the uGUI widgets for <see cref="FriskResultsModal"/>.
/// </summary>
internal sealed class FriskResultsModalView {
	private readonly OwnedUnityResourceBag _resources = new();
	private readonly List<GameObject> _rows = new();
	private readonly GameObject _modalRoot;
	private readonly TextMeshProUGUI _titleLabel;
	private readonly TextMeshProUGUI _summaryLabel;
	private readonly RectTransform _listContent;

	/// <summary>Builds the Frisk Results modal hierarchy.</summary>
	public FriskResultsModalView(Action onClose) {
		(_modalRoot, RectTransform content) = ModalBuilder.Create("AuthorisedPersonnelFriskModal", 560f, 420f, autoFitHeight: false);
		_resources.Track(_modalRoot);

		_titleLabel = ModalBuilder.CreateHeader(content, "FRISK RESULTS");

		_summaryLabel = UiPrimitives.CreateLabel(content, string.Empty, 12f, UiTheme.TextMuted);
		UiPrimitives.SetFixedHeight(_summaryLabel, 22f, flexibleWidth: 1f);

		(_, _listContent, _) = ScrollAreaBuilder.Create(content, height: 240f, flexibleHeight: true);

		GameObject footer = ModalBuilder.CreateRow(content, "FooterRow", height: 38f, spacing: 8f);
		ButtonBuilder.Create(footer.transform, "Close", onClose, height: 36f);

		_modalRoot.SetActive(false);
	}

	/// <summary>Populates the modal header, summary line, and per-item action rows.</summary>
	public void Populate(FriskOutcome outcome, Action<long, bool> onItemAction) {
		string rawName = !string.IsNullOrEmpty(outcome.TargetName) ? outcome.TargetName.ToUpperInvariant() : "SUSPECT";
		_titleLabel.text = $"FRISK: {UiTextFormatter.EscapeRichText(rawName)}";

		int confiscated = outcome.DroppedToFloorCount + outcome.PlacedInContainerCount;
		bool showSummary = confiscated > 0;
		_summaryLabel.gameObject.SetActive(showSummary);
		if (showSummary) {
			_summaryLabel.text = $"Confiscated {confiscated} contraband.";
			_summaryLabel.color = UiTheme.TextWarning;
		}

		ClearRows();
		FriskFoundItem[] items = outcome.ModalItems ?? Array.Empty<FriskFoundItem>();
		for (int i = 0; i < items.Length; i++) {
			_rows.Add(FriskItemRowBuilder.Create(_listContent, items[i], onItemAction));
		}
	}

	/// <summary>Shows or hides the modal root.</summary>
	public void SetVisible(bool visible) {
		if (_modalRoot != null) {
			_modalRoot.SetActive(visible);
		}
	}

	/// <summary>Destroys all owned UI resources.</summary>
	public void Destroy() {
		ClearRows();
		_resources.DestroyAll();
	}

	/// <summary>Destroys all currently instantiated item rows in the scroll container.</summary>
	private void ClearRows() {
		for (int i = 0; i < _rows.Count; i++) {
			if (_rows[i] != null) {
				Object.Destroy(_rows[i]);
			}
		}
		_rows.Clear();
	}
}

/// <summary>Constructs a single item action row inside <see cref="FriskResultsModalView"/>.</summary>
internal static class FriskItemRowBuilder {
	/// <summary>Builds a row showing an item's name, slot, classification tag, and Take/Drop buttons.</summary>
	public static GameObject Create(RectTransform listContent, FriskFoundItem item, Action<long, bool> onItemAction) {
		GameObject row = ModalBuilder.CreateRow(listContent, $"FriskItem_{item.ItemId}", height: 42f, spacing: 8f);

		GameObject textCol = UiPrimitives.CreateChild(row.transform, "TextCol", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
		UiPrimitives.ConfigureVerticalLayout(textCol.GetComponent<VerticalLayoutGroup>(), spacing: 2f, padding: new RectOffset(4, 4, 2, 2));
		LayoutElement textLayout = textCol.GetComponent<LayoutElement>();
		textLayout.flexibleWidth = 1f;
		textLayout.minWidth = 220f;

		TextMeshProUGUI nameLabel = UiPrimitives.CreateLabel(textCol.transform, UiTextFormatter.EscapeRichText(item.DisplayName), 14f, UiTheme.TextPrimary);
		UiPrimitives.SetFixedHeight(nameLabel, 19f, flexibleWidth: 1f);

		(string tag, Color tagColor) = FormatKindTag(item.Kind);
		string safeSlot = UiTextFormatter.EscapeRichText(item.SlotLabel);
		string subtitle = string.IsNullOrEmpty(safeSlot) ? tag : $"{safeSlot}  |  {tag}";
		TextMeshProUGUI metaLabel = UiPrimitives.CreateLabel(textCol.transform, subtitle, 11f, tagColor);
		UiPrimitives.SetFixedHeight(metaLabel, 16f, flexibleWidth: 1f);

		long capturedId = item.ItemId;
		ButtonBuilder.Create(row.transform, "Take", () => onItemAction(capturedId, true), height: 34f, width: 78f, style: ButtonStyle.Primary);
		ButtonBuilder.Create(row.transform, "Drop", () => onItemAction(capturedId, false), height: 34f, width: 78f, style: ButtonStyle.Default);

		return row;
	}

	/// <summary>Maps a <see cref="FriskItemKind"/> classification to its display tag and colour.</summary>
	private static (string Tag, Color Color) FormatKindTag(FriskItemKind kind) => kind switch {
		FriskItemKind.Contraband => ("CONTRABAND", UiTheme.TextDanger),
		FriskItemKind.LicensedContraband => ("LICENSED", UiTheme.TextWarning),
		FriskItemKind.Credential => ("CREDENTIAL", UiTheme.TextSuccess),
		FriskItemKind.TroubleItem => ("TOOL", UiTheme.TextMuted),
		_ => ("ITEM", UiTheme.TextMuted)
	};
}
