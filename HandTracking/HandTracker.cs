using System;

namespace BonelabMobileVR.HandTracking
{
    /// <summary>Uma mao ja suavizada, pronta para reconhecer gestos.</summary>
    public class TrackedHand
    {
        public bool Present;
        public float Score;
        public double LastSeen;
        public double LastPacketTime;
        public readonly float[] Lm = new float[63];
        internal readonly OneEuroFilter[] Filters = new OneEuroFilter[63];

        // estado dos dedos (com histerese): polegar, indicador, medio, anelar, mindinho
        public readonly bool[] Ext = new bool[5];
        public bool PinchState;
        public float PinchRatio;
        public float PalmSize;
        public Gesture Raw;
    }

    /// <summary>
    /// Pega os pacotes do HandReceiver, aplica espelhamento/troca de maos e suaviza os 21 pontos de cada mao
    /// (filtro One Euro: tira tremida parado, sem atraso em movimento rapido).
    /// </summary>
    public class HandTracker
    {
        private const double LostSeconds = 0.30;

        public readonly TrackedHand[] Hands = new TrackedHand[] { new TrackedHand(), new TrackedHand() };

        public long PacketsProcessed;
        public long HandsAppeared;
        public long HandsLost;
        public float LastFovDeg;

        public delegate void HandEventHandler(int hand, bool appeared);
        public HandEventHandler OnPresenceChanged;

        public void Process(HandPacket[] packets, int count, bool mirror, bool swap)
        {
            for (int i = 0; i < count; i++)
            {
                HandPacket p = packets[i];
                PacketsProcessed++;
                LastFovDeg = p.FovDeg;

                bool[] seen = new bool[2];

                for (int k = 0; k < p.Count; k++)
                {
                    HandObservation o = p.Hands[k];
                    if (o == null) continue;

                    int slot = o.Hand;
                    if (swap) slot = 1 - slot;

                    // se duas observacoes cairem no mesmo lado, fica a de maior confianca
                    if (seen[slot] && Hands[slot].Score >= o.Score) continue;
                    seen[slot] = true;

                    Apply(Hands[slot], o, p.Arrival, mirror, slot);
                }
            }
        }

        /// <summary>Marca como perdida a mao que ficou muito tempo sem aparecer.</summary>
        public void CheckLost(double now)
        {
            for (int h = 0; h < 2; h++)
            {
                TrackedHand t = Hands[h];
                if (t.Present && now - t.LastSeen > LostSeconds)
                {
                    t.Present = false;
                    t.Raw = Gesture.None;
                    t.PinchState = false;
                    for (int j = 0; j < 63; j++) t.Filters[j] = null;
                    HandsLost++;
                    if (OnPresenceChanged != null) OnPresenceChanged(h, false);
                }
            }
        }

        private void Apply(TrackedHand t, HandObservation o, double arrival, bool mirror, int slot)
        {
            bool wasPresent = t.Present;
            double dt = wasPresent ? arrival - t.LastPacketTime : 0.033;
            if (dt < 0.004) dt = 0.004;
            if (dt > 0.1) dt = 0.1;

            for (int j = 0; j < 63; j++)
            {
                float v = o.Lm[j];
                if (mirror && (j % 3) == 0) v = 1f - v;

                OneEuroFilter f = t.Filters[j];
                if (f == null)
                {
                    f = new OneEuroFilter();
                    f.MinCutoff = 1.5f;
                    f.Beta = 6f;
                    f.DCutoff = 1f;
                    t.Filters[j] = f;
                }
                t.Lm[j] = f.Filter(v, (float)dt);
            }

            t.Score = o.Score;
            t.LastSeen = arrival;
            t.LastPacketTime = arrival;

            if (!wasPresent)
            {
                t.Present = true;
                HandsAppeared++;
                if (OnPresenceChanged != null) OnPresenceChanged(slot, true);
            }
        }

        public void Reset()
        {
            for (int h = 0; h < 2; h++)
            {
                TrackedHand t = Hands[h];
                t.Present = false;
                t.Raw = Gesture.None;
                t.PinchState = false;
                for (int j = 0; j < 63; j++) t.Filters[j] = null;
            }
        }
    }
}
