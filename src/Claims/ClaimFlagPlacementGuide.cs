// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Stationeers.ModKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.Rendering;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Client-side placement guide rendered while aiming <c>Kit (Claim Flag)</c>: draws high-contrast
/// world-space distance lines to adjacent perimeter flags and displays a concise HUD distance readout.
/// </summary>
internal static class ClaimFlagPlacementGuide {
	private const float LineHeightOffsetMeters = 1.25f;
	private const float LineWidthMeters = 0.08f;
	private const float WarningRatio = 0.85f;

	private static readonly Color ColorOk = UiTheme.WithAlpha(UiTheme.TextSuccess, 0.92f);
	private static readonly Color ColorWarn = UiTheme.WithAlpha(UiTheme.TextWarning, 0.92f);
	private static readonly Color ColorTooFar = UiTheme.WithAlpha(UiTheme.TextDanger, 0.95f);

	private static readonly List<ClaimFlag> PlacedBuffer = new();
	private static readonly List<ClaimFlag> GroupFlags = new();
	private static readonly List<Vertex2D> GroupVertices = new();
	private static readonly ScreenHudPrompt HudPrompt = new("AuthorisedPersonnel_ClaimFlagGuideCanvas", fontSize: 20f, sortingOrder: 48);
	private static readonly OwnedUnityResourceBag Resources = new();

	private static Material _lineMaterial;
	private static LineRenderer _lineA;
	private static LineRenderer _lineB;

	/// <summary>Updates placement distance lines and HUD prompt on client frames.</summary>
	public static void Tick() {
		if (GameManager.IsBatchMode || GameManager.GameState != GameState.Running) {
			Hide();
			return;
		}
		if (!TryGetActiveFlagCursor(out ClaimFlag cursor)) {
			Hide();
			return;
		}

		Vector3 cursorPos = cursor.transform.position;
		Vertex2D cursorVertex = new(cursorPos.x, cursorPos.z);
		float maxSpacing = AuthorisedPersonnelConfig.ClaimMaxFlagSpacingMeters;

		BuildRelevantFlagGroup(cursor, cursorVertex, maxSpacing);
		ClaimFlagPlacementMath.PreviewLinks links = ClaimFlagPlacementMath.FindAdjacentLinks(GroupVertices, cursorVertex);

		UpdateLines(cursorPos, in links, maxSpacing);
		if (links.Count == 0) {
			HudPrompt.Hide();
		} else {
			HudPrompt.Show(FormatRichHudSummary(in links, maxSpacing));
		}
	}

	/// <summary>Destroys guide line renderers, cached material, and HUD overlay on world unload or shutdown.</summary>
	public static void Reset() {
		Resources.DestroyAll();
		_lineA = null;
		_lineB = null;
		_lineMaterial = null;
		HudPrompt.Destroy();
		PlacedBuffer.Clear();
		GroupFlags.Clear();
		GroupVertices.Clear();
	}

	/// <summary>Returns the active <see cref="ClaimFlag"/> construction cursor when the player is placing a Claim Flag.</summary>
	private static bool TryGetActiveFlagCursor(out ClaimFlag cursor) {
		cursor = InventoryManager.ConstructionCursor as ClaimFlag;
		return cursor != null
			&& cursor.gameObject.activeInHierarchy
			&& InventoryManager.CurrentMode is InventoryManager.Mode.Placement or InventoryManager.Mode.PrecisionPlacement;
	}

	/// <summary>
	/// Selects the nearest placed Claim Flag group (either the nearest claim's flags or nearby
	/// unassigned flags) so distance lines preview the exact perimeter being extended.
	/// </summary>
	private static void BuildRelevantFlagGroup(ClaimFlag cursor, Vertex2D cursorVertex, float maxSpacing) {
		GroupFlags.Clear();
		GroupVertices.Clear();
		AreaClaimRegistry.CollectPlacedFlags(PlacedBuffer, cursor);
		if (PlacedBuffer.Count == 0) {
			return;
		}

		float searchRadius = Math.Max(120f, maxSpacing * 2.5f);
		ClaimFlag nearest = FindNearestFlag(PlacedBuffer, cursorVertex, searchRadius);
		if (nearest == null) {
			return;
		}

		int targetClaimId = nearest.ClaimId;
		float groupRadius = targetClaimId > 0 ? Math.Max(240f, maxSpacing * 4f) : searchRadius;
		for (int i = 0; i < PlacedBuffer.Count; i++) {
			ClaimFlag flag = PlacedBuffer[i];
			if (flag.ClaimId != targetClaimId) {
				continue;
			}
			Vector3 pos = flag.Position;
			Vertex2D vertex = new(pos.x, pos.z);
			if (ClaimFlagPlacementMath.DistanceXZ(cursorVertex, vertex) <= groupRadius) {
				GroupFlags.Add(flag);
				GroupVertices.Add(vertex);
			}
		}
	}

	/// <summary>Finds the horizontally closest placed flag within <paramref name="maxDistance"/> metres.</summary>
	private static ClaimFlag FindNearestFlag(List<ClaimFlag> flags, Vertex2D cursorVertex, float maxDistance) {
		ClaimFlag best = null;
		float bestDist = maxDistance;
		for (int i = 0; i < flags.Count; i++) {
			Vector3 pos = flags[i].Position;
			float dist = ClaimFlagPlacementMath.DistanceXZ(cursorVertex, new Vertex2D(pos.x, pos.z));
			if (dist <= bestDist) {
				bestDist = dist;
				best = flags[i];
			}
		}
		return best;
	}

	/// <summary>Positions and colours the 0, 1, or 2 world-space preview lines from <paramref name="cursorPos"/>.</summary>
	private static void UpdateLines(Vector3 cursorPos, in ClaimFlagPlacementMath.PreviewLinks links, float maxSpacing) {
		Vector3 lift = Vector3.up * LineHeightOffsetMeters;
		if (links.Count >= 1) {
			ApplyLine(ref _lineA, "AuthorisedPersonnel_ClaimGuideLineA", cursorPos + lift, GroupFlags[links.FirstIndex].Position + lift, links.FirstDistanceMeters, maxSpacing);
		} else {
			SetLineVisible(_lineA, false);
		}

		if (links.Count >= 2) {
			ApplyLine(ref _lineB, "AuthorisedPersonnel_ClaimGuideLineB", cursorPos + lift, GroupFlags[links.SecondIndex].Position + lift, links.SecondDistanceMeters, maxSpacing);
		} else {
			SetLineVisible(_lineB, false);
		}
	}

	/// <summary>Creates or updates a world-space <see cref="LineRenderer"/> between <paramref name="start"/> and <paramref name="end"/>.</summary>
	private static void ApplyLine(
		ref LineRenderer line,
		string name,
		Vector3 start,
		Vector3 end,
		float distanceMeters,
		float maxSpacing
	) {
		if (line == null) {
			GameObject go = Resources.Track(new GameObject(name));
			line = go.AddComponent<LineRenderer>();
			line.sharedMaterial = GetOrCreateLineMaterial();
			line.useWorldSpace = true;
			line.shadowCastingMode = ShadowCastingMode.Off;
			line.receiveShadows = false;
			line.startWidth = LineWidthMeters;
			line.endWidth = LineWidthMeters;
			line.positionCount = 2;
		}
		Color color = ResolveLineColor(distanceMeters, maxSpacing);
		line.startColor = color;
		line.endColor = color;
		line.SetPosition(0, start);
		line.SetPosition(1, end);
		if (!line.enabled) {
			line.enabled = true;
		}
	}

	/// <summary>Resolves emerald green (safe), amber (near limit), or red (too far) for an edge length.</summary>
	private static Color ResolveLineColor(float distanceMeters, float maxSpacing) {
		if (distanceMeters > maxSpacing) {
			return ColorTooFar;
		}
		return distanceMeters >= maxSpacing * WarningRatio ? ColorWarn : ColorOk;
	}

	/// <summary>Formats a colour-coded distance readout for <see cref="HudPrompt"/>.</summary>
	private static string FormatRichHudSummary(in ClaimFlagPlacementMath.PreviewLinks links, float maxSpacing) {
		string plain = ClaimFlagPlacementMath.FormatHudSummary(in links, maxSpacing);
		if (string.IsNullOrEmpty(plain)) {
			return string.Empty;
		}
		bool tooFar = links.FirstDistanceMeters > maxSpacing
			|| (links.Count >= 2 && links.SecondDistanceMeters > maxSpacing);
		return tooFar ? $"<color=#E04840>{plain}</color>" : plain;
	}

	/// <summary>Hides the preview lines and HUD prompt when not placing a Claim Flag.</summary>
	private static void Hide() {
		SetLineVisible(_lineA, false);
		SetLineVisible(_lineB, false);
		HudPrompt.Hide();
	}

	/// <summary>Toggles visibility on an existing <see cref="LineRenderer"/> without destroying it.</summary>
	private static void SetLineVisible(LineRenderer line, bool visible) {
		if (line != null && line.enabled != visible) {
			line.enabled = visible;
		}
	}

	/// <summary>Creates and caches the unlit vertex-coloured material shared by guide lines.</summary>
	private static Material GetOrCreateLineMaterial() {
		if (_lineMaterial != null) {
			return _lineMaterial;
		}
		Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
		_lineMaterial = Resources.Track(new Material(shader) {
			name = "AuthorisedPersonnel_ClaimGuideLineMat",
			color = Color.white
		});
		return _lineMaterial;
	}
}
