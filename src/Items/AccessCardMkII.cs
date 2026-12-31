// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using AuthorisedPersonnel.Access;
using AuthorisedPersonnel.Networking;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Items;

/// <summary>
/// Save data for <see cref="AccessCardMkII"/> and its subclasses.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;AccessCardMkIISaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(AccessCardMkIISaveData))]
public class AccessCardMkIISaveData : DynamicThingSaveData {
	/// <summary>Packed six-digit MkII access code, or <c>-1</c> if unset.</summary>
	[XmlElement]
	public int AccessCodeValue { get; set; } = -1;

	/// <summary>In-game expiry day, or <c>0</c> for permanent cards.</summary>
	[XmlElement]
	public int ExpiryDay { get; set; }
}

/// <summary>
/// AuthorisedPersonnel MkII Access Card carrying a six-digit <see cref="AccessCode"/> (<c>00-0000</c>),
/// an optional in-game expiry day (<see cref="WorldManager.DaysPast"/>), and a procedural barcode decal.
/// Expired cards silently fail authorisation without any visual indicator.
/// </summary>
public class AccessCardMkII : AccessCard {
	private volatile int _codeValue = 1;
	private volatile int _expiryDay;
	private volatile bool _visualDirty = true;

	private MeshRenderer _barcodeRenderer;
	private Material _barcodeMaterial;

	/// <summary>MkII cards use six-digit IDs rather than vanilla colour bitmasks; paint colour is purely cosmetic.</summary>
	public override int GetAccess => 0;

	/// <summary>Submesh index on the MkII card mesh mapped to the <c>card.png</c> barcode area.</summary>
	internal const int BarcodeMaterialIndex = 2;

	/// <summary>Six-digit ID stored on this card.</summary>
	public AccessCode CardCode => new(_codeValue);

	/// <summary>In-game day after which this card expires, or <c>0</c> if permanent.</summary>
	public int ExpiryDay => _expiryDay;

	/// <summary>Whether this card should render a corporate barcode strip on its face.</summary>
	protected virtual bool ShowBarcodeDecal => true;

	/// <summary>Returns whether this card has expired on <paramref name="currentDay"/>.</summary>
	public bool IsExpired(int currentDay) => _expiryDay > 0 && currentDay > _expiryDay;

	/// <summary>Authoritatively updates this card's ID and expiry day and broadcasts to multiplayer clients.</summary>
	public void SetCardData(AccessCode code, int expiryDay, bool broadcast = true) {
		_codeValue = code.IsValid ? code.Value : 0;
		_expiryDay = expiryDay > 0 ? expiryDay : 0;
		_visualDirty = true;

		if (broadcast && GameManager.RunSimulation) {
			AuthorisedPersonnelNetwork.BroadcastCardData(this);
		}
	}

	/// <summary>Applies server-synced card data on a multiplayer client.</summary>
	internal void ApplySyncedData(AccessCode code, int expiryDay) {
		_codeValue = code.IsValid ? code.Value : 0;
		_expiryDay = expiryDay > 0 ? expiryDay : 0;
		_visualDirty = true;
	}

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
		_visualDirty = true;
	}

	/// <inheritdoc />
	public override void SetCustomColor(int index, bool emissive = false) {
		base.SetCustomColor(index, emissive);
		_visualDirty = true;
	}

	/// <summary>
	/// Allows cosmetic spray-painting of MkII cards despite inheriting vanilla <see cref="AccessCard"/>'s
	/// <c>InteractColor</c> state (both <see cref="Thing.AttackWith"/> and <see cref="OnServer.SetCustomColor"/>
	/// skip painting when <see cref="Thing.HasColorState"/> is <c>true</c>).
	/// </summary>
	public override DelayedActionInstance AttackWith(Attack attack, bool doAction = true) {
		if (IsPaintable && attack.SourceItem is ISprayer sprayer) {
			return HandleSprayPaint(sprayer, doAction);
		}
		return base.AttackWith(attack, doAction);
	}

	/// <summary>Applies cosmetic spray-painting and updates the card's custom colour swatch.</summary>
	private DelayedActionInstance HandleSprayPaint(ISprayer sprayer, bool doAction) {
		DelayedActionInstance result = ISprayer.DoSpray(this, sprayer, doAction);
		if (doAction && GameManager.RunSimulation && result != null && !result.IsDisabled) {
			ColorSwatch swatch = GameManager.GetColorSwatch(sprayer.GetPaintMaterial());
			if (swatch != null && swatch.IsSet) {
				SetCustomColor(swatch.Index);
			}
		}
		return result;
	}

	/// <inheritdoc />
	public override void OnInteractableUpdated(Interactable interactable) {
		base.OnInteractableUpdated(interactable);
		if (interactable != null && interactable.Action == InteractableType.Color) {
			_visualDirty = true;
		}
	}

	/// <inheritdoc />
	protected virtual void Update() {
		if (_visualDirty && !GameManager.IsBatchMode) {
			_visualDirty = false;
			ApplyBarcodeVisual();
		}
	}

	/// <inheritdoc />
	public override void OnDestroy() {
		if (_barcodeMaterial != null) {
			Destroy(_barcodeMaterial);
			_barcodeMaterial = null;
		}
		base.OnDestroy();
	}

	/// <inheritdoc />
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText() ?? new StringBuilder();
		sb.AppendLine($"ID: {CardCode}");
		sb.AppendLine(_expiryDay > 0 ? $"Expires: Day {_expiryDay}" : "Permanent");
		return sb;
	}

	/// <inheritdoc />
	public override bool CanLogicRead(LogicType logicType) {
		if (logicType == LogicType.Setting || logicType == LogicType.Mode) {
			return true;
		}
		return base.CanLogicRead(logicType);
	}

	/// <inheritdoc />
	public override double GetLogicValue(LogicType logicType) {
		if (logicType == LogicType.Setting) {
			return _codeValue >= 0 ? _codeValue : 0;
		}
		if (logicType == LogicType.Mode) {
			return _expiryDay;
		}
		return base.GetLogicValue(logicType);
	}

	/// <inheritdoc />
	public override ThingSaveData SerializeSave() {
		ThingSaveData savedData = new AccessCardMkIISaveData();
		InitialiseSaveData(ref savedData);
		return savedData;
	}

	/// <inheritdoc />
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is AccessCardMkIISaveData cardData) {
			cardData.AccessCodeValue = _codeValue;
			cardData.ExpiryDay = _expiryDay;
		}
	}

	/// <inheritdoc />
	public override void DeserializeSave(ThingSaveData saveData) {
		base.DeserializeSave(saveData);
		if (saveData is AccessCardMkIISaveData cardData) {
			AccessCode loaded = new(cardData.AccessCodeValue);
			_codeValue = loaded.IsValid ? loaded.Value : 0;
			_expiryDay = cardData.ExpiryDay > 0 ? cardData.ExpiryDay : 0;
			_visualDirty = true;
		}
	}

	/// <inheritdoc />
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteInt32(_codeValue);
		writer.WriteInt32(_expiryDay);
	}

	/// <inheritdoc />
	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		AccessCode joined = new(reader.ReadInt32());
		_codeValue = joined.IsValid ? joined.Value : 0;
		int expiry = reader.ReadInt32();
		_expiryDay = expiry > 0 ? expiry : 0;
		_visualDirty = true;
	}

	/// <summary>Updates the UV-mapped Pharmacode barcode material (submesh 2) on the MkII card mesh.</summary>
	protected virtual void ApplyBarcodeVisual() {
		if (PrefabRegistryHelper.IsHeadless || !ShowBarcodeDecal) {
			return;
		}

		Texture2D barcodeTex = AccessBarcodeGenerator.GetOrCreate(CardCode, CustomColor);
		if (barcodeTex == null) {
			return;
		}

		EnsureBarcodeRenderer();
		if (_barcodeMaterial != null) {
			_barcodeMaterial.mainTexture = barcodeTex;
		}
	}

	/// <summary>Binds a per-instance matte material onto submesh 2 (<c>Barcodel</c>) of the MkII card mesh.</summary>
	private void EnsureBarcodeRenderer() {
		if (_barcodeRenderer != null) {
			return;
		}

		_barcodeRenderer = FindBarcodeRenderer();
		if (_barcodeRenderer == null) {
			return;
		}

		_barcodeMaterial = PrefabMaterialHelper.CreateMatteMaterial(
			this, "AuthorisedPersonnelBarcodeMat", glossiness: 0.15f, metallic: 0f);
		if (_barcodeMaterial == null) {
			return;
		}

		Material[] mats = _barcodeRenderer.sharedMaterials;
		mats[BarcodeMaterialIndex] = _barcodeMaterial;
		PrefabRegistryHelper.ApplySharedMaterials(this, _barcodeRenderer, mats, notifyRenderStateChanged: false);
	}

	/// <summary>Finds the first child <see cref="MeshRenderer"/> containing the barcode submesh.</summary>
	private MeshRenderer FindBarcodeRenderer() {
		MeshRenderer[] renderers = GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		for (int i = 0; i < renderers.Length; i++) {
			Material[] mats = renderers[i].sharedMaterials;
			if (mats != null && mats.Length > BarcodeMaterialIndex) {
				return renderers[i];
			}
		}
		return null;
	}
}
