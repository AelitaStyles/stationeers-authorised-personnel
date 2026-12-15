// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Bureaucracy.Access;
using Bureaucracy.Networking;
using Stationeers.ModKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Bureaucracy.Items;

/// <summary>
/// Save data for <see cref="CrackingCartridge"/> persisting its cloned card memory.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;CrackingCartridgeSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(CrackingCartridgeSaveData))]
public class CrackingCartridgeSaveData : DynamicThingSaveData {
	[XmlElement]
	public int ClonedCodeValue = -1;
}

/// <summary>
/// Tablet cartridge for brute-forcing MkII locks with an <see cref="AdvancedTablet"/> IC10 chip
/// + held <see cref="AccessCardCracker"/>, and for cloning held <see cref="AccessCardMkII"/> cards
/// into memory and writing them onto a <see cref="AccessCardCracker"/>.
/// </summary>
public class CrackingCartridge : Cartridge {
	private const float MaxProbeDistance = 3.5f;

	private volatile int _clonedCodeValue = -1;
	private volatile int _matchedCodeValue = -1;
	private volatile int _lastTriedCodeValue = -1;
	private volatile int _matchState; // 0 = none, 1 = user match, 2 = admin match
	private volatile int _attemptsCount;
	private string _statusMessage = "READY";

	private GameObject _uiRoot;
	private TextMeshProUGUI _targetLabel;
	private TextMeshProUGUI _probeLabel;
	private TextMeshProUGUI _matchLabel;
	private TextMeshProUGUI _memoryLabel;
	private TextMeshProUGUI _hintLabel;

	/// <summary>Cloned six-digit code stored in cartridge memory.</summary>
	public AccessCode ClonedCode => new(_clonedCodeValue);

	/// <summary>Most recent code that matched a targeted MkII lock.</summary>
	public AccessCode MatchedCode => new(_matchedCodeValue);

	/// <summary>Match state for IC10 readout: <c>0</c> = none, <c>1</c> = User match, <c>2</c> = Admin match.</summary>
	public int MatchState => _matchState;

	/// <inheritdoc />
	public override float ScanTime => 0.4f;

	/// <inheritdoc />
	public override string ScanActionText {
		get {
			AccessCardMkII otherHandCard = FindOtherHandCard();
			if (otherHandCard is AccessCardCracker) {
				return ClonedCode.IsValid ? $"Write {ClonedCode} to Cracking Card" : "No Cloned Code in Memory";
			}
			if (otherHandCard != null) {
				return $"Clone MkII Card ({otherHandCard.CardCode})";
			}
			return string.Empty;
		}
	}

	/// <inheritdoc />
	public override void Awake() {
		base.Awake();
		if (!GameManager.IsBatchMode) {
			BuildScreenUi();
		}
	}

	/// <inheritdoc />
	public override void OnScreenUpdate() {
		base.OnScreenUpdate();
		EvaluateLiveProbe();

		if (GameManager.IsBatchMode || _uiRoot == null) {
			return;
		}

		Thing target = GetAimedLockedTarget();
		AccessCardMkII otherCard = FindOtherHandCard();

		_targetLabel.text = target.IsAlive() ? $"TGT: {target.DisplayName.ToUpperInvariant()}" : "TGT: NONE";

		if (otherCard is AccessCardCracker cracker) {
			_probeLabel.text = $"PROBE: {cracker.CardCode}  (#{_attemptsCount})";
		} else if (otherCard != null) {
			_probeLabel.text = $"HELD: {otherCard.CardCode} (READY TO CLONE)";
		} else {
			_probeLabel.text = "OFF-HAND: EMPTY";
		}

		if (_matchState == 2) {
			_matchLabel.text = $"ADMIN MATCH: {MatchedCode}";
			_matchLabel.color = new Color(0.95f, 0.78f, 0.30f, 1f);
		} else if (_matchState == 1) {
			_matchLabel.text = $"USER MATCH: {MatchedCode}";
			_matchLabel.color = new Color(0.35f, 0.92f, 0.55f, 1f);
		} else {
			_matchLabel.text = _statusMessage;
			_matchLabel.color = UiTheme.TextMuted;
		}

		_memoryLabel.text = ClonedCode.IsValid ? $"MEM: {ClonedCode}" : "MEM: EMPTY";

		if (otherCard is AccessCardCracker) {
			_hintLabel.text = ClonedCode.IsValid
				? "Scan to write MEM, or run IC10 on d4/d5 to crack."
				: "Run IC10 on d4/d5 aimed at a MkII lock to crack.";
		} else if (otherCard != null) {
			_hintLabel.text = "Scan to clone held MkII card into MEM.";
		} else {
			_hintLabel.text = "Hold a MkII Card to clone, or Cracking Card to hack.";
		}
	}

	/// <inheritdoc />
	public override void OnTabletScanned(Thing thing) {
		base.OnTabletScanned(thing);
		AccessCardMkII otherCard = FindOtherHandCard();
		if (otherCard is AccessCardCracker) {
			if (ClonedCode.IsValid) {
				BureaucracyNetwork.RequestCrackingAction(this, CrackingActionKind.WriteToCrackingCard, ClonedCode.Value);
				_statusMessage = $"WROTE {ClonedCode}";
			}
		} else if (otherCard != null && otherCard.CardCode.IsValid) {
			BureaucracyNetwork.RequestCrackingAction(this, CrackingActionKind.CloneFromOtherHand);
			_statusMessage = $"CLONED {otherCard.CardCode}";
		}
	}

	/// <summary>Applies server-synced cloned code memory on a multiplayer client.</summary>
	internal void ApplySyncedMemory(int codeValue) {
		_clonedCodeValue = codeValue >= AccessCode.MinValue && codeValue <= AccessCode.MaxValue ? codeValue : -1;
	}

	/// <summary>Executes clone/write/clear actions authoritatively on the simulation host.</summary>
	internal void ExecuteActionAuthoritative(CrackingActionKind action, int codeOverride = -1) {
		if (!GameManager.RunSimulation) {
			return;
		}

		AccessCardMkII otherCard = FindOtherHandCard();
		switch (action) {
			case CrackingActionKind.CloneFromOtherHand:
				if (otherCard != null && otherCard is not AccessCardCracker && otherCard.CardCode.IsValid) {
					_clonedCodeValue = otherCard.CardCode.Value;
					_statusMessage = $"CLONED {ClonedCode}";
					BureaucracyNetwork.BroadcastCartridgeMemory(this);
				}
				break;

			case CrackingActionKind.WriteToCrackingCard:
				if (otherCard is AccessCardCracker cracker) {
					AccessCode overrideCode = new(codeOverride);
					AccessCode codeToWrite = overrideCode.IsValid ? overrideCode : ClonedCode;
					if (codeToWrite.IsValid) {
						if (_clonedCodeValue != codeToWrite.Value) {
							_clonedCodeValue = codeToWrite.Value;
							BureaucracyNetwork.BroadcastCartridgeMemory(this);
						}
						cracker.SetCardData(codeToWrite, expiryDay: 0, broadcast: true);
						_statusMessage = $"WROTE {codeToWrite}";
					}
				}
				break;

			case CrackingActionKind.ClearMemory:
				_clonedCodeValue = -1;
				_matchedCodeValue = -1;
				_matchState = 0;
				_attemptsCount = 0;
				_statusMessage = "CLEARED";
				BureaucracyNetwork.BroadcastCartridgeMemory(this);
				break;
		}
	}

	/// <summary>Evaluates the currently held <see cref="AccessCardCracker"/> against the aimed MkII lock.</summary>
	private void EvaluateLiveProbe() {
		Thing target = GetAimedLockedTarget();
		if (!target.IsAlive()) {
			_matchState = 0;
			return;
		}

		AccessCardMkII otherCard = FindOtherHandCard();
		if (otherCard is not AccessCardCracker cracker || !cracker.CardCode.IsValid) {
			_matchState = 0;
			return;
		}

		AccessCode candidate = cracker.CardCode;
		if (candidate.Value != _lastTriedCodeValue) {
			_lastTriedCodeValue = candidate.Value;
			_attemptsCount++;
		}

		DeviceAccessRule rule = DeviceLockRegistry.GetRule(target);
		if (rule.AdminMask.Matches(candidate)) {
			_matchState = 2;
			_matchedCodeValue = candidate.Value;
			_clonedCodeValue = candidate.Value;
		} else if (rule.UserMask.Matches(candidate)) {
			_matchState = 1;
			_matchedCodeValue = candidate.Value;
			_clonedCodeValue = candidate.Value;
		} else {
			_matchState = 0;
		}
	}

	private Thing GetAimedLockedTarget() {
		if (!RootParent.IsAlive() || !RootParent.HasAuthority) {
			return null;
		}
		Thing cursor = CursorManager.CursorThing;
		if (!cursor.IsAlive() || !cursor.HasAccessState || !DeviceLockRegistry.HasMkIILock(cursor)) {
			return null;
		}
		if (Vector3.Distance(RootParent.Position, cursor.Position) > MaxProbeDistance) {
			return null;
		}
		return cursor;
	}

	private AccessCardMkII FindOtherHandCard() {
		Human holder = Tablet?.RootParentHuman;
		if (!holder.IsAlive()) {
			return null;
		}

		Thing left = holder.LeftHandSlot?.Get();
		Thing right = holder.RightHandSlot?.Get();

		if (left == Tablet && right is AccessCardMkII rightCard) {
			return rightCard;
		}
		if (right == Tablet && left is AccessCardMkII leftCard) {
			return leftCard;
		}
		return null;
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData savedData = new CrackingCartridgeSaveData();
		InitialiseSaveData(ref savedData);
		return savedData;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is CrackingCartridgeSaveData data) {
			data.ClonedCodeValue = _clonedCodeValue;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData saveData) {
		base.DeserializeSave(saveData);
		if (saveData is CrackingCartridgeSaveData data) {
			_clonedCodeValue = data.ClonedCodeValue;
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteInt32(_clonedCodeValue);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		_clonedCodeValue = reader.ReadInt32();
	}

	private void BuildScreenUi() {
		if (RectTransform == null) {
			return;
		}

		TabletScreenHost.SoftHideChildren(RectTransform);

		_uiRoot = UiPrimitives.CreateChild(RectTransform, "CrackingScreen", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
		UiPrimitives.StretchFull(_uiRoot.GetComponent<RectTransform>());
		_uiRoot.GetComponent<Image>().color = ScreenTheme.LcdBlack;
		UiPrimitives.ConfigureVerticalLayout(_uiRoot.GetComponent<VerticalLayoutGroup>(), spacing: 8f, padding: new RectOffset(14, 14, 14, 14), expandHeight: false);

		TextMeshProUGUI header = UiPrimitives.CreateLabel(_uiRoot.transform, "ID CRACKER v2", 18f, UiTheme.TextSuccess, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(header.gameObject.AddComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		_targetLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "TGT: NONE", 14f, ScreenTheme.TextPrimary, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_targetLabel.gameObject.AddComponent<LayoutElement>(), 22f, flexibleWidth: 1f);

		_probeLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "OFF-HAND: EMPTY", 14f, ScreenTheme.TextPrimary);
		UiPrimitives.SetFixedHeight(_probeLabel.gameObject.AddComponent<LayoutElement>(), 22f, flexibleWidth: 1f);

		_matchLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "READY", 16f, ScreenTheme.TextMuted, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_matchLabel.gameObject.AddComponent<LayoutElement>(), 26f, flexibleWidth: 1f);

		_memoryLabel = UiPrimitives.CreateLabel(_uiRoot.transform, "MEM: EMPTY", 14f, UiTheme.TextWarning, FontStyles.Bold);
		UiPrimitives.SetFixedHeight(_memoryLabel.gameObject.AddComponent<LayoutElement>(), 22f, flexibleWidth: 1f);

		_hintLabel = UiPrimitives.CreateLabel(_uiRoot.transform, string.Empty, 11.5f, ScreenTheme.TextMuted);
		UiPrimitives.SetFixedHeight(_hintLabel.gameObject.AddComponent<LayoutElement>(), 38f, flexibleWidth: 1f);
	}
}
