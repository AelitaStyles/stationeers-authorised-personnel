// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// 2D top-down vector schematic rendered on the <c>STATUS</c> tab of <see cref="ClaimMotherboard"/>:
/// draws a subtle graticule, translucent claim fill, colour-coded perimeter edges (green within spacing,
/// red on oversized gaps), square flag markers, and a hollow diamond reticle for the hosting Computer.
/// </summary>
internal sealed class ClaimPerimeterGraphic : MaskableGraphic {
	private static readonly Color GridColor = new(0.55f, 0.58f, 0.64f, 0.14f);
	private static readonly Color AxisColor = new(0.68f, 0.72f, 0.78f, 0.26f);
	private static readonly Color EdgeOkColor = UiTheme.WithAlpha(UiTheme.TextSuccess, 0.85f);
	private static readonly Color EdgeGapColor = UiTheme.WithAlpha(ScreenTheme.VariantDanger, 0.92f);
	private static readonly Color FlagNodeColor = ScreenTheme.TextPrimary;
	private static readonly Color ComputerReticleColor = ScreenTheme.VariantAccent;

	private readonly List<Vertex2D> _flags = new();
	private Vertex2D _computerPos;
	private bool _hasComputer;
	private float _maxSpacingMeters = AreaClaimPolygon.DefaultMaxEdgeLengthMeters;
	private AreaClaimStatus _status;
	private bool _hasOversizedEdge;
	private bool _hasOverlap;
	private int _fingerprint;

	/// <summary>Updates flag coordinates, host Computer position, and claim status, redrawing only on change.</summary>
	public void SetPlotData(
		IReadOnlyList<Vertex2D> flags,
		bool hasComputer,
		Vertex2D computerPos,
		float maxSpacingMeters,
		AreaClaimStatus status,
		bool hasOversizedEdge,
		bool hasOverlap
	) {
		int nextFingerprint = ComputeFingerprint(flags, hasComputer, computerPos, maxSpacingMeters, status, hasOversizedEdge, hasOverlap);
		if (nextFingerprint == _fingerprint) {
			return;
		}
		_fingerprint = nextFingerprint;
		_flags.Clear();
		if (flags != null) {
			for (int i = 0; i < flags.Count; i++) {
				_flags.Add(flags[i]);
			}
		}
		_hasComputer = hasComputer;
		_computerPos = computerPos;
		_maxSpacingMeters = Math.Max(4f, maxSpacingMeters);
		_status = status;
		_hasOversizedEdge = hasOversizedEdge;
		_hasOverlap = hasOverlap;
		SetVerticesDirty();
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();
		Rect rect = rectTransform.rect;
		if (rect.width <= 24f || rect.height <= 24f) {
			return;
		}

		DrawGraticule(vh, rect);
		if (_flags.Count == 0 && !_hasComputer) {
			return;
		}

		ComputeProjection(rect, out float centerX, out float centerZ, out float scale, out Vector2 rectCenter);
		Vector2[] screenPts = ProjectFlags(centerX, centerZ, scale, rectCenter);

		if (screenPts.Length >= 3 && !_hasOversizedEdge) {
			ScreenVectorMesh.AddCentroidFan(vh, screenPts, ResolveFillColor());
		}
		if (screenPts.Length >= 2) {
			DrawPerimeterEdges(vh, screenPts);
		}
		DrawFlagNodes(vh, screenPts);
		if (_hasComputer) {
			Vector2 compPt = ProjectPoint(_computerPos, centerX, centerZ, scale, rectCenter);
			DrawComputerReticle(vh, compPt);
		}
	}

	private void ComputeProjection(Rect rect, out float centerX, out float centerZ, out float scale, out Vector2 rectCenter) {
		float minX = float.MaxValue;
		float maxX = float.MinValue;
		float minZ = float.MaxValue;
		float maxZ = float.MinValue;

		for (int i = 0; i < _flags.Count; i++) {
			ExpandBounds(_flags[i], ref minX, ref maxX, ref minZ, ref maxZ);
		}
		if (_hasComputer) {
			ExpandBounds(_computerPos, ref minX, ref maxX, ref minZ, ref maxZ);
		}

		centerX = (minX + maxX) * 0.5f;
		centerZ = (minZ + maxZ) * 0.5f;
		float spanX = Math.Max(12f, maxX - minX);
		float spanZ = Math.Max(12f, maxZ - minZ);

		float usableW = rect.width * 0.76f;
		float usableH = rect.height * 0.76f;
		scale = Math.Min(usableW / spanX, usableH / spanZ);
		rectCenter = rect.center;
	}

	private Vector2[] ProjectFlags(float centerX, float centerZ, float scale, Vector2 rectCenter) {
		Vector2[] pts = new Vector2[_flags.Count];
		for (int i = 0; i < _flags.Count; i++) {
			pts[i] = ProjectPoint(_flags[i], centerX, centerZ, scale, rectCenter);
		}
		return pts;
	}

	private static Vector2 ProjectPoint(Vertex2D world, float centerX, float centerZ, float scale, Vector2 rectCenter) =>
		new(rectCenter.x + ((world.X - centerX) * scale), rectCenter.y + ((world.Z - centerZ) * scale));

	private static void ExpandBounds(Vertex2D p, ref float minX, ref float maxX, ref float minZ, ref float maxZ) {
		if (p.X < minX) minX = p.X;
		if (p.X > maxX) maxX = p.X;
		if (p.Z < minZ) minZ = p.Z;
		if (p.Z > maxZ) maxZ = p.Z;
	}

	private Color ResolveFillColor() {
		if (_hasOverlap || _status == AreaClaimStatus.Contested) {
			return UiTheme.WithAlpha(ScreenTheme.VariantDanger, 0.14f);
		}
		if (_status is AreaClaimStatus.GracePeriod or AreaClaimStatus.Derelict) {
			return UiTheme.WithAlpha(UiTheme.TextWarning, 0.14f);
		}
		if (_status == AreaClaimStatus.Active) {
			return UiTheme.WithAlpha(UiTheme.TextSuccess, 0.13f);
		}
		return UiTheme.WithAlpha(ScreenTheme.TextMuted, 0.08f);
	}

	private static void DrawGraticule(VertexHelper vh, Rect rect) {
		float halfW = rect.width * 0.5f;
		float halfH = rect.height * 0.5f;
		Vector2 c = rect.center;
		for (int i = -3; i <= 3; i++) {
			float f = i / 4f;
			Color col = i == 0 ? AxisColor : GridColor;
			float x = c.x + (f * halfW);
			float y = c.y + (f * halfH);
			ScreenVectorMesh.AddLine(vh, new Vector2(x, rect.yMin), new Vector2(x, rect.yMax), 1f, col);
			ScreenVectorMesh.AddLine(vh, new Vector2(rect.xMin, y), new Vector2(rect.xMax, y), 1f, col);
		}
	}

	private void DrawPerimeterEdges(VertexHelper vh, Vector2[] pts) {
		int edgeCount = pts.Length >= 3 ? pts.Length : 1;
		for (int i = 0; i < edgeCount; i++) {
			int next = (i + 1) % pts.Length;
			float dist = ClaimFlagPlacementMath.DistanceXZ(_flags[i], _flags[next]);
			bool isGap = dist > _maxSpacingMeters;
			Color color = _hasOverlap || isGap ? EdgeGapColor : EdgeOkColor;
			ScreenVectorMesh.AddLine(vh, pts[i], pts[next], isGap ? 2.4f : 1.8f, color);
		}
	}

	private static void DrawFlagNodes(VertexHelper vh, Vector2[] pts) {
		for (int i = 0; i < pts.Length; i++) {
			ScreenVectorMesh.AddSquare(vh, pts[i], 2.8f, FlagNodeColor);
		}
	}

	private static void DrawComputerReticle(VertexHelper vh, Vector2 pos) {
		const float r = 6.5f;
		Vector2 top = pos + new Vector2(0f, r);
		Vector2 right = pos + new Vector2(r, 0f);
		Vector2 bottom = pos + new Vector2(0f, -r);
		Vector2 left = pos + new Vector2(-r, 0f);
		ScreenVectorMesh.AddLine(vh, top, right, 1.5f, ComputerReticleColor);
		ScreenVectorMesh.AddLine(vh, right, bottom, 1.5f, ComputerReticleColor);
		ScreenVectorMesh.AddLine(vh, bottom, left, 1.5f, ComputerReticleColor);
		ScreenVectorMesh.AddLine(vh, left, top, 1.5f, ComputerReticleColor);
		ScreenVectorMesh.AddSquare(vh, pos, 1.6f, ComputerReticleColor);
	}

	private static int ComputeFingerprint(
		IReadOnlyList<Vertex2D> flags,
		bool hasComputer,
		Vertex2D computerPos,
		float maxSpacing,
		AreaClaimStatus status,
		bool hasOversized,
		bool hasOverlap
	) {
		unchecked {
			int hash = 17;
			hash = (hash * 31) + (int)status;
			hash = (hash * 31) + (hasOversized ? 1 : 0);
			hash = (hash * 31) + (hasOverlap ? 1 : 0);
			hash = (hash * 31) + Mathf.RoundToInt(maxSpacing * 10f);
			hash = (hash * 31) + (hasComputer ? 1 : 0);
			if (hasComputer) {
				hash = (hash * 31) + Mathf.RoundToInt(computerPos.X * 10f);
				hash = (hash * 31) + Mathf.RoundToInt(computerPos.Z * 10f);
			}
			if (flags != null) {
				hash = (hash * 31) + flags.Count;
				for (int i = 0; i < flags.Count; i++) {
					hash = (hash * 31) + Mathf.RoundToInt(flags[i].X * 10f);
					hash = (hash * 31) + Mathf.RoundToInt(flags[i].Z * 10f);
				}
			}
			return hash;
		}
	}
}
