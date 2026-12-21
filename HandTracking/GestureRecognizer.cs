using System;
using System.Collections.Generic;

namespace BonelabMobileVR.HandTracking
{
    /// <summary>
    /// Descobre qual gesto a mao esta fazendo a partir dos 21 pontos (padrao MediaPipe):
    /// 0 punho | polegar 1-4 | indicador 5-8 | medio 9-12 | anelar 13-16 | mindinho 17-20.
    /// Usa angulos dos dedos e distancias relativas ao tamanho da palma, entao funciona em qualquer distancia
    /// da camera. Pressupoe a imagem "em pe" (y aumenta para baixo), como o app deve enviar.
    /// </summary>
    public static class GestureRecognizer
    {
        private static readonly int[] Mcp = { 2, 5, 9, 13, 17 };
        private static readonly int[] Pip = { 3, 6, 10, 14, 18 };
        private static readonly int[] Tip = { 4, 8, 12, 16, 20 };

        private static float Dist(float[] lm, int a, int b)
        {
            float dx = lm[a * 3] - lm[b * 3];
            float dy = lm[a * 3 + 1] - lm[b * 3 + 1];
            float dz = lm[a * 3 + 2] - lm[b * 3 + 2];
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>Angulo (graus) no ponto b entre os segmentos b-&gt;a e b-&gt;c.</summary>
        private static float Angle(float[] lm, int a, int b, int c)
        {
            float ax = lm[a * 3] - lm[b * 3], ay = lm[a * 3 + 1] - lm[b * 3 + 1], az = lm[a * 3 + 2] - lm[b * 3 + 2];
            float cx = lm[c * 3] - lm[b * 3], cy = lm[c * 3 + 1] - lm[b * 3 + 1], cz = lm[c * 3 + 2] - lm[b * 3 + 2];
            float la = (float)Math.Sqrt(ax * ax + ay * ay + az * az);
            float lc = (float)Math.Sqrt(cx * cx + cy * cy + cz * cz);
            if (la < 1e-6f || lc < 1e-6f) return 180f;
            float cos = (ax * cx + ay * cy + az * cz) / (la * lc);
            cos = Math.Max(-1f, Math.Min(1f, cos));
            return (float)(Math.Acos(cos) * 180.0 / Math.PI);
        }

        public static Gesture Classify(TrackedHand h)
        {
            float[] lm = h.Lm;

            float palm = Dist(lm, 0, 9);
            if (palm < 1e-4f) { h.Raw = Gesture.None; return Gesture.None; }
            h.PalmSize = palm;

            // ---- dedos esticados? (com histerese para nao ficar piscando) ----
            // polegar
            {
                float ang = Angle(lm, 2, 3, 4);
                float far = Dist(lm, 4, 5) / palm;
                if (ang > 145f && far > 0.65f) h.Ext[0] = true;
                else if (ang < 125f || far < 0.45f) h.Ext[0] = false;
            }
            // indicador, medio, anelar, mindinho
            for (int f = 1; f < 5; f++)
            {
                float ang = Angle(lm, Mcp[f], Pip[f], Tip[f]);
                bool tipCloser = Dist(lm, Tip[f], 0) < Dist(lm, Pip[f], 0);
                if (tipCloser) h.Ext[f] = false;
                else if (ang > 150f) h.Ext[f] = true;
                else if (ang < 120f) h.Ext[f] = false;
            }

            // ---- pinca (polegar encostado no indicador), com histerese ----
            // O indicador precisa estar "para fora" da palma: num punho fechado o polegar tambem encosta
            // na ponta do indicador, mas ali o indicador esta dobrado para dentro e isso NAO e pinca.
            float ratio = Dist(lm, 4, 8) / palm;
            float indexReach = Dist(lm, 8, 0) / palm;
            h.PinchRatio = ratio;
            if (ratio < 0.30f && indexReach > 1.1f) h.PinchState = true;
            else if (ratio > 0.42f || indexReach < 0.95f) h.PinchState = false;

            bool T = h.Ext[0], I = h.Ext[1], M = h.Ext[2], R = h.Ext[3], P = h.Ext[4];

            // direcao do polegar na imagem (y para baixo)
            float thumbDy = lm[4 * 3 + 1] - lm[2 * 3 + 1];
            bool thumbUp = thumbDy < -0.45f * palm;
            bool thumbDown = thumbDy > 0.45f * palm;

            Gesture g;
            if (h.PinchState)
            {
                g = (M && R && P) ? Gesture.OkSign : Gesture.Pinch;
            }
            else if (!I && !M && !R && !P)
            {
                if (T && thumbUp) g = Gesture.ThumbsUp;
                else if (T && thumbDown) g = Gesture.ThumbsDown;
                else if (!T) g = Gesture.Fist;
                else g = Gesture.None;
            }
            else if (I && M && R && P) g = Gesture.OpenPalm;
            else if (I && !M && !R && !P) g = (T && thumbDy < -0.2f * palm) ? Gesture.Gun : Gesture.Point;
            else if (I && M && !R && !P) g = Gesture.Peace;
            else if (I && !M && !R && P) g = Gesture.Rock;
            else g = Gesture.None;

            h.Raw = g;
            return g;
        }

        /// <summary>Texto curto do estado dos dedos para o log, ex.: T1 I1 M0 R0 P0.</summary>
        public static string Describe(TrackedHand h)
        {
            return "T" + (h.Ext[0] ? 1 : 0) + " I" + (h.Ext[1] ? 1 : 0) + " M" + (h.Ext[2] ? 1 : 0)
                + " R" + (h.Ext[3] ? 1 : 0) + " P" + (h.Ext[4] ? 1 : 0)
                + " | pinca " + h.PinchRatio.ToString("F2") + " | palma " + h.PalmSize.ToString("F3");
        }
    }

    public struct GestureEvent
    {
        public int Hand;
        public Gesture Gesture;
        public GestureEventKind Kind;
    }

    /// <summary>
    /// Transforma o gesto "cru" de cada frame em eventos estaveis: Down/Up (com tempo minimo para ativar e soltar),
    /// Hold (mantido por um tempo) e Double (duas vezes seguidas).
    /// </summary>
    public class GestureMachine
    {
        private readonly int _hand;
        private Gesture _candidate = Gesture.None;
        private double _candidateSince;
        private double _activeSince;
        private bool _holdFired;
        private readonly double[] _lastDown = new double[16];

        public Gesture Active = Gesture.None;
        public double ActiveSeconds;

        public GestureMachine(int hand)
        {
            _hand = hand;
            for (int i = 0; i < _lastDown.Length; i++) _lastDown[i] = -1000.0;
        }

        public void Update(double now, Gesture raw, double stableMs, double releaseMs, double holdMs, double doubleMs, List<GestureEvent> events)
        {
            if (raw != _candidate)
            {
                _candidate = raw;
                _candidateSince = now;
            }

            if (_candidate != Active)
            {
                double need = (_candidate == Gesture.None ? releaseMs : stableMs) / 1000.0;
                if (now - _candidateSince >= need)
                {
                    if (Active != Gesture.None)
                        events.Add(new GestureEvent { Hand = _hand, Gesture = Active, Kind = GestureEventKind.Up });

                    Active = _candidate;
                    _activeSince = now;
                    _holdFired = false;

                    if (Active != Gesture.None)
                    {
                        events.Add(new GestureEvent { Hand = _hand, Gesture = Active, Kind = GestureEventKind.Down });

                        int gi = (int)Active;
                        if (now - _lastDown[gi] <= doubleMs / 1000.0)
                        {
                            events.Add(new GestureEvent { Hand = _hand, Gesture = Active, Kind = GestureEventKind.Double });
                            _lastDown[gi] = -1000.0; // evita encadear triplo
                        }
                        else
                        {
                            _lastDown[gi] = now;
                        }
                    }
                }
            }

            if (Active != Gesture.None)
            {
                ActiveSeconds = now - _activeSince;
                if (!_holdFired && ActiveSeconds >= holdMs / 1000.0)
                {
                    _holdFired = true;
                    events.Add(new GestureEvent { Hand = _hand, Gesture = Active, Kind = GestureEventKind.Hold });
                }
            }
            else
            {
                ActiveSeconds = 0.0;
            }
        }

        /// <summary>Forca o fim de qualquer gesto ativo (gera o Up para soltar teclas).</summary>
        public void ForceRelease(List<GestureEvent> events)
        {
            if (Active != Gesture.None)
                events.Add(new GestureEvent { Hand = _hand, Gesture = Active, Kind = GestureEventKind.Up });

            Active = Gesture.None;
            _candidate = Gesture.None;
            _holdFired = false;
        }
    }
}
