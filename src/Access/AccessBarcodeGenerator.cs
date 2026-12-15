// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using UnityEngine;

namespace Bureaucracy.Access;

/// <summary>
/// Headless-safe procedural 1D barcode <see cref="Texture2D"/> generator for <see cref="AccessCode"/>.
/// Caches generated textures by packed code value and disposes them on world teardown and shutdown.
/// </summary>
internal static class AccessBarcodeGenerator {
	private const int QuietZoneModules = 4;
	private const int PixelsPerModule = 2;
	private const int TextureHeight = 32;

	private static readonly Color32 LabelWhite = new(235, 236, 238, 255);
	private static readonly Color32 BarInk = new(18, 20, 24, 255);
	private static readonly Dictionary<int, Texture2D> Cache = new();

	/// <summary>
	/// Returns a cached procedural barcode <see cref="Texture2D"/> for <paramref name="code"/>,
	/// or <c>null</c> in headless batch mode.
	/// </summary>
	public static Texture2D GetOrCreate(AccessCode code) {
		if (GameManager.IsBatchMode) {
			return null;
		}

		int key = code.IsValid ? code.Value : -1;
		if (Cache.TryGetValue(key, out Texture2D existing) && existing != null) {
			return existing;
		}

		bool[] modules = BarcodePattern.Encode(code);
		int totalModules = modules.Length + QuietZoneModules * 2;
		int width = totalModules * PixelsPerModule;

		Texture2D tex = new(width, TextureHeight, TextureFormat.RGBA32, mipChain: false) {
			name = $"BureaucracyBarcode_{key}",
			filterMode = FilterMode.Point,
			wrapMode = TextureWrapMode.Clamp
		};

		Color32[] pixels = new Color32[width * TextureHeight];
		for (int i = 0; i < pixels.Length; i++) {
			pixels[i] = LabelWhite;
		}

		int topMargin = 4;
		int bottomMargin = 4;
		for (int m = 0; m < modules.Length; m++) {
			if (!modules[m]) {
				continue;
			}
			int xStart = (QuietZoneModules + m) * PixelsPerModule;
			for (int y = bottomMargin; y < TextureHeight - topMargin; y++) {
				int rowOffset = y * width;
				for (int dx = 0; dx < PixelsPerModule; dx++) {
					pixels[rowOffset + xStart + dx] = BarInk;
				}
			}
		}

		tex.SetPixels32(pixels);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		Cache[key] = tex;
		return tex;
	}

	/// <summary>Destroys all cached procedural barcode textures on world teardown or shutdown.</summary>
	public static void Reset() {
		foreach (Texture2D tex in Cache.Values) {
			if (tex != null) {
				Object.Destroy(tex);
			}
		}
		Cache.Clear();
	}
}
