using System;

namespace BonelabMobileVR.HandTracking
{
    /// <summary>Quanto cada dedo esta dobrado (0 = esticado, 1 = fechado), a partir dos 21 pontos.</summary>
    public static class FingerCurls
    {
        public static void Compute(float[] lm, float[] curl)
        {
            float palm = Dist(lm, 0, 9);
            if (palm < 1e-4f) return;

            // polegar: dobra da ponta OU polegar recolhido sobre a palma
            float bend = Ramp(Angle(lm, 2, 3, 4), 160f, 110f);
            float tucked = Ramp(Dist(lm, 4, 5) / palm, 0.75f, 0.35f);
            curl[0] = Math.Max(bend, tucked);

            // indicador a mindinho: angulo na junta do meio
            for (int f = 1; f < 5; f++)
            {
                int mcp = 1 + f * 4;
                curl[f] = Ramp(Angle(lm, mcp, mcp + 1, mcp + 3), 165f, 80f);
                if (Dist(lm, mcp + 3, 0) < Dist(lm, mcp + 1, 0)) curl[f] = Math.Max(curl[f], 0.85f);
            }
        }

        // 0 quando v = open, 1 quando v = closed
        private static float Ramp(float v, float open, float closed)
        {
            return Math.Max(0f, Math.Min(1f, (open - v) / (open - closed)));
        }

        private static float Dist(float[] lm, int a, int b)
        {
            float dx = lm[a * 3] - lm[b * 3], dy = lm[a * 3 + 1] - lm[b * 3 + 1], dz = lm[a * 3 + 2] - lm[b * 3 + 2];
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private static float Angle(float[] lm, int a, int b, int c)
        {
            float la = Dist(lm, a, b), lc = Dist(lm, c, b);
            if (la < 1e-6f || lc < 1e-6f) return 180f;
            float dot = 0f;
            for (int i = 0; i < 3; i++) dot += (lm[a * 3 + i] - lm[b * 3 + i]) * (lm[c * 3 + i] - lm[b * 3 + i]);
            return (float)(Math.Acos(Math.Max(-1f, Math.Min(1f, dot / (la * lc)))) * 180.0 / Math.PI);
        }
    }
}
