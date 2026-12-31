// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;

namespace AuthorisedPersonnel.Claims;

/// <summary>Built widget handles for <see cref="ClaimFlagModal"/>.</summary>
internal readonly struct ClaimFlagModalWidgets {
	/// <summary>Root modal <see cref="GameObject"/>.</summary>
	public readonly GameObject Root;

	/// <summary>Dropdown selecting the target Claim ID (<c>0</c> = Unassigned).</summary>
	public readonly TMP_Dropdown ClaimDropdown;

	/// <summary>Validation error label shown above the footer.</summary>
	public readonly TextMeshProUGUI ErrorLabel;

	/// <summary>Creates a widget handle bundle for <see cref="ClaimFlagModal"/>.</summary>
	public ClaimFlagModalWidgets(GameObject root, TMP_Dropdown claimDropdown, TextMeshProUGUI errorLabel) {
		Root = root;
		ClaimDropdown = claimDropdown;
		ErrorLabel = errorLabel;
	}
}

/// <summary>Constructs the UIKit layout for <see cref="ClaimFlagModal"/>.</summary>
internal static class ClaimFlagModalLayout {
	/// <summary>Creates the standalone Claim Flag dropdown modal wired to Cancel and Apply callbacks.</summary>
	public static ClaimFlagModalWidgets Build(Action onCancel, Action onSave) {
		(GameObject root, RectTransform content) = ModalBuilder.Create("AuthorisedPersonnelClaimFlagModal", 420f, 220f, autoFitHeight: true);
		ModalBuilder.CreateHeader(content, "CLAIM FLAG");

		ModalBuilder.CreateSectionHeader(content, "Claim");
		TMP_Dropdown dropdown = DropdownBuilder.Create(content, new (string, Sprite)[] { ("Unassigned", null) }, _ => { }, height: 34f);

		TextMeshProUGUI errorLabel = UiPrimitives.CreateLabel(content, string.Empty, 12f, UiTheme.TextDanger);
		UiPrimitives.SetFixedHeight(errorLabel, 20f, flexibleWidth: 1f);
		errorLabel.gameObject.SetActive(false);

		GameObject footer = ModalBuilder.CreateRow(content, "FooterRow", height: 38f, spacing: 8f);
		ButtonBuilder.Create(footer.transform, "Cancel", onCancel, height: 36f);
		ButtonBuilder.Create(footer.transform, "Apply", onSave, height: 36f, style: ButtonStyle.Primary);

		root.SetActive(false);
		return new ClaimFlagModalWidgets(root, dropdown, errorLabel);
	}
}

/// <summary>
/// Standalone UIKit modal for assigning a <see cref="ClaimFlag"/> to a live claim via dropdown
/// when Delightful Diegetics' diegetic Labeller screen is not installed.
/// </summary>
internal sealed class ClaimFlagModal : ModalWindowBase {
	private static readonly SingletonModalHost<ClaimFlagModal> Host =
		new("AuthorisedPersonnel_ClaimFlagModalHost");

	private readonly OwnedUnityResourceBag _resources = new();
	private readonly List<int> _optionClaimIds = new();
	private ClaimFlagModalWidgets _w;
	private bool _built;
	private ClaimFlag _flag;

	/// <inheritdoc />
	protected override string InputStateKey => "AuthorisedPersonnel_ClaimFlagModal";

	/// <summary>Opens the modal for <paramref name="flag"/>.</summary>
	public static void Show(ClaimFlag flag) {
		if (GameManager.IsBatchMode || !flag.IsAlive()) {
			return;
		}
		ClaimFlagModal instance = Host.GetOrCreate();
		if (instance == null) {
			return;
		}
		instance.EnsureBuilt();
		instance.OpenFor(flag);
	}

	/// <summary>Destroys the singleton modal on shutdown or world teardown.</summary>
	public static void Reset() => Host.Reset();

	/// <inheritdoc />
	protected override void OnEscapePressed() => CloseModal();

	/// <inheritdoc />
	protected override void OnSubmitPressed() => SaveAndClose();

	/// <inheritdoc />
	protected override void Update() {
		if (IsModalInputAcquired && !_flag.IsAlive()) {
			CloseModal();
			return;
		}
		base.Update();
	}

	/// <inheritdoc />
	protected override void OnDestroy() {
		base.OnDestroy();
		_resources.DestroyAll();
		_built = false;
		Host.NotifyDestroyed(this);
	}

	/// <inheritdoc />
	public override void CloseModal() {
		_flag = null;
		if (_built && _w.Root != null) {
			_w.Root.SetActive(false);
		}
		ReleaseModalInput();
	}

	private void EnsureBuilt() {
		if (_built) {
			return;
		}
		_w = ClaimFlagModalLayout.Build(CloseModal, SaveAndClose);
		_resources.Track(_w.Root);
		_built = true;
	}

	private void OpenFor(ClaimFlag flag) {
		_flag = flag;
		PopulateClaimOptions(flag);
		_w.ErrorLabel.gameObject.SetActive(false);
		_w.Root.SetActive(true);
		AcquireModalInput();
	}

	private void PopulateClaimOptions(ClaimFlag flag) {
		_optionClaimIds.Clear();
		List<TMP_Dropdown.OptionData> options = new();

		_optionClaimIds.Add(0);
		options.Add(new TMP_Dropdown.OptionData("Unassigned"));

		Human actor = InventoryManager.ParentHuman;
		List<ClaimMotherboard> boards = new();
		AreaClaimRegistry.CollectActiveBoards(boards);
		int selectedIdx = 0;
		bool currentFound = flag.ClaimId == 0;

		for (int i = 0; i < boards.Count; i++) {
			ClaimMotherboard board = boards[i];
			if (board.ClaimId != flag.ClaimId && !board.IsClaimMember(actor)) {
				continue;
			}
			string label = string.IsNullOrEmpty(board.ClaimName) ? $"#{board.ClaimId}" : $"#{board.ClaimId} {board.ClaimName}";
			if (board.ClaimId == flag.ClaimId) {
				selectedIdx = _optionClaimIds.Count;
				currentFound = true;
			}
			_optionClaimIds.Add(board.ClaimId);
			options.Add(new TMP_Dropdown.OptionData(label));
		}

		if (!currentFound && flag.ClaimId > 0) {
			selectedIdx = _optionClaimIds.Count;
			_optionClaimIds.Add(flag.ClaimId);
			options.Add(new TMP_Dropdown.OptionData($"#{flag.ClaimId} (Offline)"));
		}

		_w.ClaimDropdown.ClearOptions();
		_w.ClaimDropdown.AddOptions(options);
		_w.ClaimDropdown.SetValueWithoutNotify(selectedIdx);
		_w.ClaimDropdown.RefreshShownValue();
	}

	private void SaveAndClose() {
		if (!_flag.IsAlive()) {
			CloseModal();
			return;
		}
		int idx = _w.ClaimDropdown.value;
		int claimId = idx >= 0 && idx < _optionClaimIds.Count ? _optionClaimIds[idx] : 0;
		if (!AreaClaimRegistry.CanModifyClaimFlag(_flag, InventoryManager.ParentHuman, claimId)) {
			_w.ErrorLabel.text = "Not authorised.";
			_w.ErrorLabel.gameObject.SetActive(true);
			return;
		}

		AreaClaimNetwork.RequestSetFlag(_flag, claimId, _flag.FlagText ?? string.Empty);
		CloseModal();
	}
}
