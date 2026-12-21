using System;

namespace BonelabMobileVR
{
    /// <summary>Formatos de lente que a pessoa pode escolher no BoneMenu.</summary>
    public enum LensShape
    {
        Quadrada,
        QuadradaArredondada,
        Circular,
        Oval,
        ShineconG10
    }

    /// <summary>
    /// Dados de um formato de lente: layout dos olhos na tela + mascara/vinheta.
    /// Valor 0 em IpdMm/FovDegrees = "nao mexer" (fica o que esta no menu / no jogo).
    /// </summary>
    public class LensProfile
    {
        public LensShape Id;
        public string Name;
        public string Description;

        // Informacoes do aparelho (metadados)
        public float LensDiameterMm;
        public float ScreenLensDistanceMm;

        // Aplicados no menu ao escolher o formato
        public float IpdMm;
        public float FovDegrees;     // FOV vertical de cada olho; 0 = usar o do jogo
        public float Distortion;     // forca da distorcao de barril (0 = nenhuma)

        // Layout (fracoes da tela)
        public float OuterMargin;    // margem nas bordas externas
        public float CenterGap;      // fresta entre os dois olhos
        public float VerticalMargin; // margem em cima e embaixo
        public float EyeScale;       // 1 = usa toda a largura disponivel de cada olho
        public float VerticalCenter; // 0.5 = centralizado

        // Mascara (vinheta suave em cada olho)
        public float MaskExponent;       // 2 = circulo/elipse, 4 = quadrado arredondado
        public bool MaskRoundOnScreen;   // true = circulo de verdade (corrige pelo aspecto do olho)
        public float VignetteStrength;   // 0 = sem mascara, 1 = cantos totalmente pretos
        public float VignetteStart;      // onde o escurecimento comeca (0..1, relativo a borda)
        public float VignetteEnd;        // onde chega ao maximo
    }

    public static class LensProfiles
    {
        public static readonly LensProfile[] All = new LensProfile[]
        {
            new LensProfile
            {
                Id = LensShape.Quadrada,
                Name = "Quadrada",
                Description = "Imagem toda quadrada, sem mascara. Para oculos que mostram a imagem mais quadrada.",
                CenterGap = 0f, EyeScale = 1f, VerticalCenter = 0.5f, Distortion = 0f,
                MaskExponent = 4f, VignetteStrength = 0f, VignetteStart = 0.8f, VignetteEnd = 1.05f
            },
            new LensProfile
            {
                Id = LensShape.QuadradaArredondada,
                Name = "Cardboard Padrao",
                Description = "Formato YouTube VR, janelas menores e centralizadas.",
                CenterGap = 0.02f, EyeScale = 0.96f, VerticalMargin = 0.14f, VerticalCenter = 0.5f, Distortion = 0f,
                MaskExponent = 3.5f, VignetteStrength = 1f, VignetteStart = 0.82f, VignetteEnd = 1.08f,
                OuterMargin = 0.06f
            },
            new LensProfile
            {
                Id = LensShape.Circular,
                Name = "Circular",
                Description = "Vinheta em circulo de verdade. Para lentes redondas comuns (tipo VR Box).",
                CenterGap = 0f, EyeScale = 0.80f, VerticalCenter = 0.5f, Distortion = 0.25f,
                MaskExponent = 2f, MaskRoundOnScreen = true,
                VignetteStrength = 1f, VignetteStart = 0.72f, VignetteEnd = 1.02f
            },
            new LensProfile
            {
                Id = LensShape.Oval,
                Name = "Oval",
                Description = "Elipse que acompanha o formato de cada olho (mais larga que alta).",
                CenterGap = 0f, EyeScale = 1f, VerticalCenter = 0.5f, Distortion = 0.25f,
                MaskExponent = 2f, MaskRoundOnScreen = false,
                VignetteStrength = 0.85f, VignetteStart = 0.74f, VignetteEnd = 1.04f
            },
            new LensProfile
            {
                Id = LensShape.ShineconG10,
                Name = "Shinecon G10 (YouTube Wide)",
                Description = "IPD 62, FOV 95, contorno igual ao do YouTube VR.",
                LensDiameterMm = 40f, ScreenLensDistanceMm = 45f,
                IpdMm = 62f, FovDegrees = 95f, Distortion = 0.24f,
                OuterMargin = 0.02f, CenterGap = 0.015f, VerticalMargin = 0.12f, EyeScale = 0.98f, VerticalCenter = 0.5f,
                MaskExponent = 3.5f, MaskRoundOnScreen = false,
                VignetteStrength = 1f, VignetteStart = 0.78f, VignetteEnd = 1.05f
            }
        };

        public static LensShape Current = LensShape.Quadrada;

        public static LensProfile Get(LensShape shape)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Id == shape) return All[i];
            }
            return All[0];
        }

        public static LensProfile CurrentProfile
        {
            get { return Get(Current); }
        }

        public static LensShape Parse(string text, LensShape fallback)
        {
            LensShape result;
            if (!string.IsNullOrEmpty(text) && Enum.TryParse(text, true, out result)) return result;
            return fallback;
        }
    }
}
