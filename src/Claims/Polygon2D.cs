// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Immutable 2D XZ coordinate used by <see cref="Polygon2D"/> (Unity-independent for unit testing).
/// </summary>
public readonly struct Vertex2D {
	/// <summary>World X coordinate in metres.</summary>
	public readonly float X;

	/// <summary>World Z coordinate in metres.</summary>
	public readonly float Z;

	/// <summary>Creates a 2D XZ vertex.</summary>
	public Vertex2D(float x, float z) {
		X = x;
		Z = z;
	}
}

/// <summary>
/// Pure 2D XZ polygon supporting deterministic centroid perimeter ordering, AABB + ray-cast
/// point-in-polygon containment, and Shoelace area calculation.
/// </summary>
public sealed class Polygon2D {
	private readonly Vertex2D[] _vertices;
	private readonly float _minX;
	private readonly float _maxX;
	private readonly float _minZ;
	private readonly float _maxZ;

	/// <summary>Ordered perimeter vertices in the XZ plane.</summary>
	public IReadOnlyList<Vertex2D> Vertices => _vertices;

	/// <summary>Enclosed horizontal area in square metres.</summary>
	public float AreaSquareMeters { get; }

	/// <summary><c>true</c> when at least 3 non-collinear vertices form a positive-area polygon.</summary>
	public bool IsValid => _vertices.Length >= 3 && AreaSquareMeters >= 1f;

	/// <summary>Builds a polygon from an arbitrary list of XZ coordinates.</summary>
	public Polygon2D(IReadOnlyList<Vertex2D> points) {
		if (points == null || points.Count < 3) {
			_vertices = Array.Empty<Vertex2D>();
			return;
		}

		_vertices = OrderAroundCentroid(points);
		ComputeBounds(_vertices, out _minX, out _maxX, out _minZ, out _maxZ);
		AreaSquareMeters = ComputeShoelaceArea(_vertices);
	}

	/// <summary>Returns <c>true</c> when <paramref name="x"/>, <paramref name="z"/> lies inside or on the boundary of this polygon.</summary>
	public bool ContainsPoint(float x, float z) {
		if (!IsValid || x < _minX || x > _maxX || z < _minZ || z > _maxZ) {
			return false;
		}

		bool inside = false;
		int count = _vertices.Length;
		for (int i = 0, j = count - 1; i < count; j = i++) {
			float xi = _vertices[i].X;
			float zi = _vertices[i].Z;
			float xj = _vertices[j].X;
			float zj = _vertices[j].Z;

			if (IsPointOnSegment(x, z, xi, zi, xj, zj)) {
				return true;
			}

			bool intersects = ((zi > z) != (zj > z))
				&& (x < ((xj - xi) * (z - zi) / (zj - zi)) + xi);
			if (intersects) {
				inside = !inside;
			}
		}
		return inside;
	}

	/// <summary>Returns <c>true</c> when this polygon overlaps or touches <paramref name="other"/> in the XZ plane.</summary>
	public bool Overlaps(Polygon2D other) {
		if (!IsValid || other == null || !other.IsValid) {
			return false;
		}
		if (_maxX < other._minX || other._maxX < _minX || _maxZ < other._minZ || other._maxZ < _minZ) {
			return false;
		}
		return AnyVertexInside(other._vertices, this)
			|| AnyVertexInside(_vertices, other)
			|| AnyEdgesIntersect(_vertices, other._vertices);
	}

	/// <summary>Returns <c>true</c> when a horizontal circle centred at (<paramref name="cx"/>, <paramref name="cz"/>) intersects this polygon.</summary>
	public bool IntersectsCircle(float cx, float cz, float radius) {
		if (!IsValid || radius < 0f || float.IsNaN(radius) || float.IsInfinity(radius)) {
			return false;
		}
		if (cx < _minX - radius || cx > _maxX + radius || cz < _minZ - radius || cz > _maxZ + radius) {
			return false;
		}
		if (ContainsPoint(cx, cz)) {
			return true;
		}
		float radiusSq = radius * radius;
		int count = _vertices.Length;
		for (int i = 0; i < count; i++) {
			Vertex2D a = _vertices[i];
			Vertex2D b = _vertices[(i + 1) % count];
			if (DistanceToSegmentSquared(cx, cz, a.X, a.Z, b.X, b.Z) <= radiusSq) {
				return true;
			}
		}
		return false;
	}

	private static bool AnyVertexInside(Vertex2D[] vertices, Polygon2D target) {
		for (int i = 0; i < vertices.Length; i++) {
			if (target.ContainsPoint(vertices[i].X, vertices[i].Z)) {
				return true;
			}
		}
		return false;
	}

	private static bool AnyEdgesIntersect(Vertex2D[] aVerts, Vertex2D[] bVerts) {
		int aCount = aVerts.Length;
		int bCount = bVerts.Length;
		for (int i = 0; i < aCount; i++) {
			Vertex2D a1 = aVerts[i];
			Vertex2D a2 = aVerts[(i + 1) % aCount];
			for (int j = 0; j < bCount; j++) {
				Vertex2D b1 = bVerts[j];
				Vertex2D b2 = bVerts[(j + 1) % bCount];
				if (SegmentsIntersect(a1, a2, b1, b2)) {
					return true;
				}
			}
		}
		return false;
	}

	private static bool SegmentsIntersect(Vertex2D a1, Vertex2D a2, Vertex2D b1, Vertex2D b2) {
		int o1 = Orientation(a1, a2, b1);
		int o2 = Orientation(a1, a2, b2);
		int o3 = Orientation(b1, b2, a1);
		int o4 = Orientation(b1, b2, a2);
		if (o1 != o2 && o3 != o4) {
			return true;
		}
		return (o1 == 0 && IsPointOnSegment(b1.X, b1.Z, a1.X, a1.Z, a2.X, a2.Z))
			|| (o2 == 0 && IsPointOnSegment(b2.X, b2.Z, a1.X, a1.Z, a2.X, a2.Z))
			|| (o3 == 0 && IsPointOnSegment(a1.X, a1.Z, b1.X, b1.Z, b2.X, b2.Z))
			|| (o4 == 0 && IsPointOnSegment(a2.X, a2.Z, b1.X, b1.Z, b2.X, b2.Z));
	}

	private static int Orientation(Vertex2D p, Vertex2D q, Vertex2D r) {
		const double eps = 1e-5;
		double val = (((double)q.Z - p.Z) * ((double)r.X - q.X)) - (((double)q.X - p.X) * ((double)r.Z - q.Z));
		if (Math.Abs(val) <= eps) {
			return 0;
		}
		return val > 0.0 ? 1 : 2;
	}

	private static float DistanceToSegmentSquared(float px, float pz, float ax, float az, float bx, float bz) {
		float abx = bx - ax;
		float abz = bz - az;
		float lenSq = (abx * abx) + (abz * abz);
		if (lenSq <= 1e-6f) {
			float dx0 = px - ax;
			float dz0 = pz - az;
			return (dx0 * dx0) + (dz0 * dz0);
		}
		float t = (((px - ax) * abx) + ((pz - az) * abz)) / lenSq;
		if (t < 0f) t = 0f;
		else if (t > 1f) t = 1f;
		float dx = px - (ax + (t * abx));
		float dz = pz - (az + (t * abz));
		return (dx * dx) + (dz * dz);
	}

	private static Vertex2D[] OrderAroundCentroid(IReadOnlyList<Vertex2D> points) {
		double sumX = 0.0;
		double sumZ = 0.0;
		for (int i = 0; i < points.Count; i++) {
			sumX += points[i].X;
			sumZ += points[i].Z;
		}
		double cx = sumX / points.Count;
		double cz = sumZ / points.Count;

		Vertex2D[] sorted = new Vertex2D[points.Count];
		for (int i = 0; i < points.Count; i++) {
			sorted[i] = points[i];
		}

		Array.Sort(sorted, (a, b) => {
			double angA = Math.Atan2(a.Z - cz, a.X - cx);
			double angB = Math.Atan2(b.Z - cz, b.X - cx);
			int cmp = angA.CompareTo(angB);
			if (cmp != 0) {
				return cmp;
			}
			double distA = ((a.X - cx) * (a.X - cx)) + ((a.Z - cz) * (a.Z - cz));
			double distB = ((b.X - cx) * (b.X - cx)) + ((b.Z - cz) * (b.Z - cz));
			return distA.CompareTo(distB);
		});
		return sorted;
	}

	private static void ComputeBounds(
		Vertex2D[] verts,
		out float minX,
		out float maxX,
		out float minZ,
		out float maxZ
	) {
		minX = verts[0].X;
		maxX = verts[0].X;
		minZ = verts[0].Z;
		maxZ = verts[0].Z;
		for (int i = 1; i < verts.Length; i++) {
			if (verts[i].X < minX) minX = verts[i].X;
			if (verts[i].X > maxX) maxX = verts[i].X;
			if (verts[i].Z < minZ) minZ = verts[i].Z;
			if (verts[i].Z > maxZ) maxZ = verts[i].Z;
		}
	}

	private static float ComputeShoelaceArea(Vertex2D[] verts) {
		double sum = 0.0;
		int count = verts.Length;
		for (int i = 0; i < count; i++) {
			Vertex2D a = verts[i];
			Vertex2D b = verts[(i + 1) % count];
			sum += ((double)a.X * b.Z) - ((double)b.X * a.Z);
		}
		return (float)(Math.Abs(sum) * 0.5);
	}

	private static bool IsPointOnSegment(float px, float pz, float ax, float az, float bx, float bz) {
		const float eps = 0.001f;
		float cross = ((pz - az) * (bx - ax)) - ((px - ax) * (bz - az));
		if (Math.Abs(cross) > eps) {
			return false;
		}
		float minX = Math.Min(ax, bx) - eps;
		float maxX = Math.Max(ax, bx) + eps;
		float minZ = Math.Min(az, bz) - eps;
		float maxZ = Math.Max(az, bz) + eps;
		return px >= minX && px <= maxX && pz >= minZ && pz <= maxZ;
	}
}
