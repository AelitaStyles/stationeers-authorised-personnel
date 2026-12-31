// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace AuthorisedPersonnel.Claims;

/// <summary>
/// Pure helper computing the adjacent perimeter neighbours and horizontal distances for a
/// candidate Claim Flag position before placement (Unity-independent for unit testing).
/// </summary>
public static class ClaimFlagPlacementMath {
	/// <summary>Result describing up to two adjacent perimeter links from a candidate flag position.</summary>
	public readonly struct PreviewLinks {
		/// <summary>Number of linked existing flags (<c>0</c>, <c>1</c>, or <c>2</c>).</summary>
		public int Count { get; }

		/// <summary>Index into the supplied existing-flags list for the first neighbour, or <c>-1</c>.</summary>
		public int FirstIndex { get; }

		/// <summary>Horizontal XZ distance in metres to <see cref="FirstIndex"/>.</summary>
		public float FirstDistanceMeters { get; }

		/// <summary>Index into the supplied existing-flags list for the second neighbour, or <c>-1</c>.</summary>
		public int SecondIndex { get; }

		/// <summary>Horizontal XZ distance in metres to <see cref="SecondIndex"/>.</summary>
		public float SecondDistanceMeters { get; }

		/// <summary>Creates a preview links result.</summary>
		public PreviewLinks(int count, int firstIndex, float firstDistance, int secondIndex, float secondDistance) {
			Count = count;
			FirstIndex = firstIndex;
			FirstDistanceMeters = firstDistance;
			SecondIndex = secondIndex;
			SecondDistanceMeters = secondDistance;
		}
	}

	/// <summary>
	/// Computes the 0, 1, or 2 existing flags that will be adjacent to <paramref name="cursor"/>
	/// along the centroid-ordered perimeter polygon and their horizontal XZ distances in metres.
	/// </summary>
	public static PreviewLinks FindAdjacentLinks(IReadOnlyList<Vertex2D> existing, Vertex2D cursor) {
		if (existing == null || existing.Count == 0) {
			return new PreviewLinks(0, -1, 0f, -1, 0f);
		}
		if (existing.Count == 1) {
			return new PreviewLinks(1, 0, DistanceXZ(cursor, existing[0]), -1, 0f);
		}
		if (existing.Count == 2) {
			return new PreviewLinks(2, 0, DistanceXZ(cursor, existing[0]), 1, DistanceXZ(cursor, existing[1]));
		}

		// Order existing flags + cursor around their shared centroid to match Polygon2D perimeter order.
		int total = existing.Count + 1;
		double sumX = cursor.X;
		double sumZ = cursor.Z;
		for (int i = 0; i < existing.Count; i++) {
			sumX += existing[i].X;
			sumZ += existing[i].Z;
		}
		double cx = sumX / total;
		double cz = sumZ / total;

		(int Index, double Angle, double DistSq)[] ordered = new (int, double, double)[total];
		for (int i = 0; i < existing.Count; i++) {
			double dx = existing[i].X - cx;
			double dz = existing[i].Z - cz;
			ordered[i] = (i, Math.Atan2(dz, dx), (dx * dx) + (dz * dz));
		}
		double cdx = cursor.X - cx;
		double cdz = cursor.Z - cz;
		ordered[existing.Count] = (-1, Math.Atan2(cdz, cdx), (cdx * cdx) + (cdz * cdz));

		Array.Sort(ordered, static (a, b) => {
			int cmp = a.Angle.CompareTo(b.Angle);
			return cmp != 0 ? cmp : a.DistSq.CompareTo(b.DistSq);
		});

		int cursorSlot = -1;
		for (int i = 0; i < total; i++) {
			if (ordered[i].Index == -1) {
				cursorSlot = i;
				break;
			}
		}
		if (cursorSlot < 0) {
			return new PreviewLinks(0, -1, 0f, -1, 0f);
		}

		int prevIndex = ordered[(cursorSlot - 1 + total) % total].Index;
		int nextIndex = ordered[(cursorSlot + 1) % total].Index;
		return new PreviewLinks(
			2,
			prevIndex,
			DistanceXZ(cursor, existing[prevIndex]),
			nextIndex,
			DistanceXZ(cursor, existing[nextIndex])
		);
	}

	/// <summary>Computes horizontal XZ Euclidean distance in metres between <paramref name="a"/> and <paramref name="b"/>.</summary>
	public static float DistanceXZ(Vertex2D a, Vertex2D b) {
		float dx = b.X - a.X;
		float dz = b.Z - a.Z;
		return (float)Math.Sqrt((dx * dx) + (dz * dz));
	}

	/// <summary>Formats a brief distance readout for the placement HUD, or empty when no nearby flags exist.</summary>
	public static string FormatHudSummary(in PreviewLinks links, float maxSpacingMeters) {
		if (links.Count == 0) {
			return string.Empty;
		}
		int maxRounded = (int)Math.Round(maxSpacingMeters);
		int d1 = (int)Math.Round(links.FirstDistanceMeters);
		if (links.Count == 1) {
			return $"{d1} m / {maxRounded} m";
		}
		int d2 = (int)Math.Round(links.SecondDistanceMeters);
		return $"{d1} m · {d2} m / {maxRounded} m";
	}
}
