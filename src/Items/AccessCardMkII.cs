// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Bureaucracy.Access;
using Bureaucracy.Networking;
using UnityEngine;

namespace Bureaucracy.Items;

/// <summary>
/// Save data for <see cref="AccessCardMkII"/> and its subclasses.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;AccessCardMkIISaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(AccessCardMkIISaveData))]
public class AccessCardMkIISaveData : DynamicThingSaveData {
	[XmlElement]
	public int AccessCodeValue = -1;

	[XmlElement]
	public int ExpiryDay;
}

/// <summary>
/// Bureaucracy MkII Access Card carrying a six-digit <see cref="AccessCode"/> (<c>00-0000</c>),
/// an optional in-game expiry day (<see cref="WorldManager.DaysPast"/>), and a procedural barcode decal.
/// Expired cards silently fail authorisation without any visual indicator.
/// </summary>
public class AccessCardMkII : AccessCard {
	private volatile int _codeValue = 1;
	private volatile int _expiryDay;
	private volatile bool _visualDirty = true;

	private MeshRenderer _barcodeRenderer;
	private Material _barcodeMaterial;

	/// <summary>MkII cards use six-digit IDs rather than vanilla colour bitmasks.</summary>
	public override int GetAccess => 0;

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
			BureaucracyNetwork.BroadcastCardData(this);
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
		base.Awake();
		_visualDirty = true;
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
		StringBuilder sb = base.GetExtendedText();
		sb.AppendLine($"ID: {CardCode}");
		if (_expiryDay > 0) {
			sb.AppendLine($"Valid Until: Day {_expiryDay}");
		} else {
			sb.AppendLine("Valid Until: Permanent");
		}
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
			_codeValue = cardData.AccessCodeValue >= 0 ? cardData.AccessCodeValue : 0;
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
		_codeValue = reader.ReadInt32();
		_expiryDay = reader.ReadInt32();
		_visualDirty = true;
	}

	/// <summary>Mounts or updates the procedural barcode quad on the front face of the card.</summary>
	protected virtual void ApplyBarcodeVisual() {
		if (GameManager.IsBatchMode || !ShowBarcodeDecal) {
			return;
		}

		Texture2D barcodeTex = AccessBarcodeGenerator.GetOrCreate(CardCode);
		if (barcodeTex == null) {
			return;
		}

		if (_barcodeRenderer == null) {
			Transform existing = transform.Find("BureaucracyBarcodeDecal");
			GameObject quad;
			if (existing != null) {
				quad = existing.gameObject;
				_barcodeRenderer = quad.GetComponent<MeshRenderer>();
			} else {
				quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
				quad.name = "BureaucracyBarcodeDecal";
				Collider col = quad.GetComponent<Collider>();
				if (col != null) {
					Destroy(col);
				}
				quad.transform.SetParent(transform, worldPositionStays: false);
				// Positioned flush on the vanilla AccessCard face; adjusts once the custom mesh arrives.
				quad.transform.localPosition = new Vector3(0f, 0.0045f, -0.022f);
				quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
				quad.transform.localScale = new Vector3(0.068f, 0.020f, 1f);
				_barcodeRenderer = quad.GetComponent<MeshRenderer>();
			}

			if (_barcodeRenderer != null) {
				Shader shader = Stationeers.PrefabKit.PrefabMaterialHelper.ResolveStationeersShader(this)
					?? Shader.Find("Standard")
					?? Shader.Find("Unlit/Texture");
				if (shader != null) {
					_barcodeMaterial = new Material(shader);
					_barcodeMaterial.SetFloat("_Glossiness", 0.15f);
					_barcodeMaterial.SetFloat("_Metallic", 0f);
					_barcodeRenderer.sharedMaterial = _barcodeMaterial;
					_barcodeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				}
			}
		}

		if (_barcodeMaterial != null) {
			_barcodeMaterial.mainTexture = barcodeTex;
		}
	}
}
