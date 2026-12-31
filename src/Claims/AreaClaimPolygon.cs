// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Stationeers.ModKit;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Arbitrary 3+ vertex XZ polygon formed by Claim Flags sharing a Claim ID.
/// Wraps <see cref="Polygon2D"/> with superlinear (<c>area^1.5</c>) area-scaled power draw for <see cref="ClaimMotherboard"/>.
/// </summary>
public sealed class AreaClaimPolygon {
	/// <summary>Base power draw (watts) for any active claim motherboard.</summary>
	public const float BasePowerWatts = 25f;

	/// <summary>Linear power cost per square metre (watts / m²).</summary>
	public const float LinearWattsPerSqM = 0.05f;

	/// <summary>Superlinear power coefficient applied to <c>area^1.5</c> to deter map-wide land-grabs without punishing large bases.</summary>
	public const float SuperlinearWattsPerSqM15 = 0.0012f;

	/// <summary>Maximum claim power cap (watts) to avoid numeric overflow on extreme polygons.</summary>
	public const float MaxPowerWatts = 100000f;

	/// <summary>Default maximum distance (metres) between consecutive perimeter flags so adjacent flags remain in visual range.</summary>
	public const float DefaultMaxEdgeLengthMeters = 30f;

	private readonly Polygon2D _polygon;

	/// <summary>Ordered perimeter vertices in the XZ plane.</summary>
	public IReadOnlyList<Vertex2D> Vertices => _polygon.Vertices;

	/// <summary>Longest edge length (metres) between consecutive perimeter flags.</summary>
	public float MaxEdgeLengthMeters { get; }

	/// <summary><c>true</c> when any perimeter edge exceeds the configured maximum flag spacing.</summary>
	public bool HasOversizedEdge { get; }

	/// <summary><c>true</c> when at least 3 non-collinear vertices form a positive-area polygon, regardless of edge spacing.</summary>
	public bool HasGeometry => _polygon.IsValid;

	/// <summary><c>true</c> when at least 3 non-collinear vertices form a positive-area polygon with all edges within spacing limits.</summary>
	public bool IsValid => _polygon.IsValid && !HasOversizedEdge;

	/// <summary>Enclosed horizontal area in square metres.</summary>
	public float AreaSquareMeters => _polygon.AreaSquareMeters;

	/// <summary>Required electrical power draw in watts scaled by <see cref="AreaSquareMeters"/>.</summary>
	public float RequiredPowerWatts { get; }

	/// <summary>Builds a claim polygon from an arbitrary list of flag XZ coordinates.</summary>
	public AreaClaimPolygon(
		IReadOnlyList<Vertex2D> points,
		float maxEdgeLengthMeters = DefaultMaxEdgeLengthMeters,
		float powerMultiplier = 1f
	) {
		_polygon = new Polygon2D(points);
		MaxEdgeLengthMeters = ComputeMaxEdgeLength(_polygon.Vertices);
		HasOversizedEdge = _polygon.Vertices.Count >= 3 && maxEdgeLengthMeters > 0f && MaxEdgeLengthMeters > maxEdgeLengthMeters;
		RequiredPowerWatts = IsValid ? ComputePowerWatts(_polygon.AreaSquareMeters, powerMultiplier) : 0f;
	}

	/// <summary>Computes the longest Euclidean edge distance between consecutive vertices in <paramref name="verts"/>.</summary>
	private static float ComputeMaxEdgeLength(IReadOnlyList<Vertex2D> verts) {
		if (verts == null || verts.Count < 2) {
			return 0f;
		}
		float maxSq = 0f;
		int count = verts.Count;
		for (int i = 0; i < count; i++) {
			Vertex2D a = verts[i];
			Vertex2D b = verts[(i + 1) % count];
			float dx = b.X - a.X;
			float dz = b.Z - a.Z;
			float sq = (dx * dx) + (dz * dz);
			if (sq > maxSq) {
				maxSq = sq;
			}
		}
		return (float)Math.Sqrt(maxSq);
	}

	/// <summary>Computes area-scaled electrical power draw in watts for <paramref name="areaSqM"/> with an optional <paramref name="powerMultiplier"/>.</summary>
	public static float ComputePowerWatts(float areaSqM, float powerMultiplier = 1f) {
		if (powerMultiplier <= 0f || float.IsNaN(powerMultiplier) || float.IsInfinity(powerMultiplier)) {
			return 0f;
		}
		double baseWatts = BasePowerWatts;
		double raw = (areaSqM <= 0f || float.IsNaN(areaSqM) || float.IsInfinity(areaSqM))
			? baseWatts * powerMultiplier
			: (baseWatts + (LinearWattsPerSqM * areaSqM) + (SuperlinearWattsPerSqM15 * Math.Pow(areaSqM, 1.5))) * powerMultiplier;
		return raw >= MaxPowerWatts ? MaxPowerWatts : (float)Math.Round(raw);
	}

	/// <summary>Returns <c>true</c> when <paramref name="x"/>, <paramref name="z"/> lies inside or on the boundary of this polygon.</summary>
	public bool ContainsPoint(float x, float z) => _polygon.ContainsPoint(x, z);

	/// <summary>Returns <c>true</c> when this valid polygon overlaps or touches <paramref name="other"/> in the XZ plane.</summary>
	public bool Overlaps(AreaClaimPolygon other) =>
		IsValid && other != null && other.IsValid && _polygon.Overlaps(other._polygon);

	/// <summary>Returns <c>true</c> when a horizontal blast circle centred at (<paramref name="x"/>, <paramref name="z"/>) intersects this valid polygon.</summary>
	public bool IntersectsCircle(float x, float z, float radius) =>
		IsValid && _polygon.IntersectsCircle(x, z, radius);
}
