using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace BonelabMobileVR
{
    /// <summary>Gera (e guarda) a textura da vinheta do olho ESQUERDO (o direito usa a mesma, espelhada).</summary>
    public static class LensMask
    {
        private static Texture2D _tex;
        private static string _key;
        private static readonly System.Collections.Generic.List<UnityEngine.Object> _keep =
            new System.Collections.Generic.List<UnityEngine.Object>();

        /// <summary>Retorna a textura da mascara ou null se nao ha mascara para desenhar.</summary>
        private static readonly float[] Outline =
        {
            153,83, 300,66, 500,44, 720,36, 900,44, 1136,66, 1150,170, 1170,310, 1185,450, 1196,640,
            1190,800, 1180,920, 1165,1040, 1000,1064, 850,1077, 700,1080, 500,1070, 300,1047, 130,1018,
            118,900, 108,760, 106,640, 110,540, 122,360
        };

        // Onde a linha horizontal t cruza o contorno (0..1 dentro da janela)
        private static bool Span(float t, out float lo, out float hi)
        {
            float py = 36f + t * 1044f;
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < Outline.Length; i += 2)
            {
                int j = (i + 2) % Outline.Length;
                float x1 = Outline[i], y1 = Outline[i + 1], x2 = Outline[j], y2 = Outline[j + 1];
                if ((y1 <= py) == (y2 <= py)) continue;
                float x = x1 + (py - y1) * (x2 - x1) / (y2 - y1);
                min = Mathf.Min(min, x);
                max = Mathf.Max(max, x);
            }
            lo = (min - 106f) / 1090f;
            hi = (max - 106f) / 1090f;
            return max > min;
        }

        public static Texture2D Get(LensProfile p, float aspect, float userScale, float sizePct, float shiftX, float shiftY)
        {
            float strength = Mathf.Clamp01(p.VignetteStrength * Mathf.Clamp(userScale, 0f, 2f));
            if (strength < 0.01f) return null;

            if (aspect < 0.3f) aspect = 0.3f;
            if (aspect > 4f) aspect = 4f;

            float size = Mathf.Clamp(sizePct, 40f, 160f) / 100f;

            string key = p.Id + "|" + aspect.ToString("F2") + "|" + strength.ToString("F2") + "|" + size.ToString("F2")
                + "|" + shiftX.ToString("F3") + "|" + shiftY.ToString("F3");
            if (_tex != null && key == _key) return _tex;

            const int w = 384, h = 384;
            if (_tex != null) UnityEngine.Object.Destroy(_tex);

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            GCHandle.Alloc(tex);

            bool youtube = p.Id == LensShape.ShineconG10 || p.Id == LensShape.QuadradaArredondada;
            float exp = Mathf.Max(1.2f, p.MaskExponent);
            float sx = 1f, sy = 1f;
            if (p.MaskRoundOnScreen)
            {
                sx = Mathf.Max(aspect, 1f);
                sy = Mathf.Max(1f / aspect, 1f);
            }

            // cover = 1 dentro da lente, 0 fora. Borda externa bem nitida (alpha chega a 1.0)
            // para funcionar como moldura preta solida estilo YouTube VR.
            float[] cover = new float[w];
            for (int y = 0; y < h; y++)
            {
                Array.Clear(cover, 0, w);
                for (int k = 0; k < 4; k++)   // 4 sub-linhas anti-alias
                {
                    // t: 0 = topo da janela, 1 = base
                    float t = 1f - (y + (k + 0.5f) / 4f) / h;
                    float lo, hi;
                    if (youtube)
                    {
                        if (!Span(t, out lo, out hi)) continue;
                        // "Tamanho da area visivel" encolhe ou aumenta o contorno
                        lo = 0.5f + (lo - 0.5f) * size;
                        hi = 0.5f + (hi - 0.5f) * size;
                    }
                    else
                    {
                        float v = Mathf.Abs((1f - 2f * t - shiftY) * sy) / size;
                        if (v >= 1f) continue;
                        float half = Mathf.Pow(1f - Mathf.Pow(v, exp), 1f / exp) * size / sx;
                        lo = 0.5f + 0.5f * (shiftX - half);
                        hi = 0.5f + 0.5f * (shiftX + half);
                    }
                    for (int x = 0; x < w; x++)
                        cover[x] += 0.25f * Mathf.Clamp01(Mathf.Min(x + 1f - lo * w, hi * w - x));
                }
                for (int x = 0; x < w; x++)
                {
                    // Fora da lente: alpha = strength (preto solido). Dentro: 0.
                    // Suaviza so a borda interna (~2-3 px) para nao ficar serrilhada.
                    float c = cover[x];
                    float a = (1f - c) * strength;
                    // Embondece a borda externa: se quase fora, joga alpha para 1.0
                    if (c < 0.15f && strength > 0.5f)
                        a = Mathf.Max(a, strength * (1f - c / 0.15f));
                    tex.SetPixel(x, y, new Color(0f, 0f, 0f, Mathf.Clamp01(a)));
                }
            }

            tex.Apply(false, true);
            _keep.Add(tex);
            _tex = tex;
            _key = key;
            return _tex;
        }

        public static void Clear()
        {
            if (_tex != null) UnityEngine.Object.Destroy(_tex);
            _tex = null;
            _key = null;
        }
    }
}
