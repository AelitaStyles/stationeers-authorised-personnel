// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;

namespace AuthorisedPersonnel.Access;

/// <summary>
/// Headless-safe procedural 20-bar Pharmacode <see cref="Texture2D"/> generator sized to
/// <c>card.png</c> (<c>464 x 64</c>). Renders full-bleed bars in the card's primary painted
/// <see cref="ColorSwatch"/> colour (row 0, col 3) over the matching dark corner-triangle
/// shade (row 1, col 3) so the barcode integrates seamlessly into the card casing.
/// </summary>
internal static class AccessBarcodeGenerator {
	private const int TextureWidth = 464;
	private const int TextureHeight = 64;
	private const int HorizontalMarginPx = 8;
	private const float NarrowBarWeight = 1.0f;
	private const float WideBarWeight = 2.2f;
	private const float GapWeight = 0.85f;
	private const int MaxCacheEntries = 256;

	// 4x4 paintable palette texture: far right column (3), row 0 = primary card body, row 1 = dark corner triangle.
	private const int PaletteCol = 3;
	private const int PrimaryBarRow = 0;
	private const int DarkBgRow = 1;

	private static readonly Color32 DefaultPrimaryBar = new(232, 234, 238, 255);
	private static readonly Color32 DefaultDarkBg = new(24, 26, 30, 255);
	private static readonly Dictionary<long, Texture2D> TextureCache = new();

	/// <summary>
	/// Returns a cached <c>464 x 64</c> Pharmacode <see cref="Texture2D"/> for <paramref name="code"/>
	/// and <paramref name="swatch"/>, or <c>null</c> in headless batch mode.
	/// </summary>
	public static Texture2D GetOrCreate(AccessCode code, ColorSwatch swatch) {
		if (PrefabRegistryHelper.IsHeadless) {
			return null;
		}

		int codeKey = code.IsValid ? code.Value : 0;
		int colorIdx = swatch != null ? swatch.Index : -1;
		long cacheKey = ((long)(colorIdx + 2) << 24) | (uint)codeKey;

		if (TextureCache.TryGetValue(cacheKey, out Texture2D existing) && existing != null) {
			return existing;
		}

		if (TextureCache.Count >= MaxCacheEntries) {
			PrefabCacheCleanup.DestroyAndClear(TextureCache);
		}

		Color32 barColor = SwatchPaletteSampler.Sample(swatch, PaletteCol, PrimaryBarRow, DefaultPrimaryBar);
		Color32 bgColor = SwatchPaletteSampler.Sample(swatch, PaletteCol, DarkBgRow, DefaultDarkBg);
		bool[] bars = BarcodePattern.Encode(code);

		Texture2D tex = RenderPharmacode(bars, barColor, bgColor, $"AuthorisedPersonnelPharmacode_{colorIdx}_{codeKey}");
		TextureCache[cacheKey] = tex;
		return tex;
	}

	/// <summary>Disposes all cached barcode textures (call on <c>Prefab.Clear</c>).</summary>
	public static void Reset() {
		PrefabCacheCleanup.DestroyAndClear(TextureCache);
	}

	/// <summary>Rasterises a 20-bar Pharmacode bit array into a <c>464 x 64</c> <see cref="Texture2D"/>.</summary>
	private static Texture2D RenderPharmacode(bool[] bars, Color32 barColor, Color32 bgColor, string name) {
		Texture2D tex = new(TextureWidth, TextureHeight, TextureFormat.RGBA32, mipChain: true) {
			name = name,
			filterMode = FilterMode.Bilinear,
			anisoLevel = 4,
			wrapMode = TextureWrapMode.Clamp
		};

		Color32[] pixels = new Color32[TextureWidth * TextureHeight];
		for (int i = 0; i < pixels.Length; i++) {
			pixels[i] = bgColor;
		}

		float totalWeight = (bars.Length - 1) * GapWeight;
		for (int i = 0; i < bars.Length; i++) {
			totalWeight += bars[i] ? WideBarWeight : NarrowBarWeight;
		}

		float usableWidth = TextureWidth - (HorizontalMarginPx * 2);
		float cursor = 0f;
		for (int i = 0; i < bars.Length; i++) {
			float weight = bars[i] ? WideBarWeight : NarrowBarWeight;
			int xStart = HorizontalMarginPx + Mathf.RoundToInt((cursor / totalWeight) * usableWidth);
			int xEnd = HorizontalMarginPx + Mathf.RoundToInt(((cursor + weight) / totalWeight) * usableWidth);
			xStart = Mathf.Clamp(xStart, 0, TextureWidth);
			xEnd = Mathf.Clamp(xEnd, xStart + 1, TextureWidth);

			for (int y = 0; y < TextureHeight; y++) {
				int rowOffset = y * TextureWidth;
				for (int x = xStart; x < xEnd; x++) {
					pixels[rowOffset + x] = barColor;
				}
			}

			cursor += weight + GapWeight;
		}

		tex.SetPixels32(pixels);
		tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
		return tex;
	}
}
