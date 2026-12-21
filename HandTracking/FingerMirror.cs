using System;
using BoneLib;
using HarmonyLib;
using Il2CppSLZ.Marrow;
using Il2CppSLZ.Marrow.Input;
using UnityEngine;

namespace BonelabMobileVR.HandTracking
{
    /// <summary>
    /// Faz os dedos do personagem imitarem os dedos da mao real: calcula quanto cada dedo esta dobrado
    /// (0 = esticado, 1 = fechado) e escreve nos valores de dedo do controle do jogo.
    /// So age com o Hand Tracking ligado (F7) e a mao visivel. Mao segurando objeto nao e alterada.
    /// </summary>
    public static class FingerMirror
    {
        // ordem: polegar, indicador, medio, anelar, mindinho
        private static readonly float[][] Curls = { new float[5], new float[5] };
        private static readonly bool[] Use = new bool[2];
        private static readonly float[] Target = new float[5];
        private static bool _failed;
        private static float _nextLog;

        public static void Install(HarmonyLib.Harmony harmony)
        {
            var original = AccessTools.Method(typeof(OpenControllerRig), "OnEarlyUpdate");
            if (original == null) throw new Exception("OpenControllerRig.OnEarlyUpdate nao encontrado");
            harmony.Patch(original, postfix: new HarmonyMethod(typeof(FingerMirror), nameof(Postfix)));
        }

        /// <summary>Uma vez por frame: recalcula os alvos e escreve.</summary>
        public static void Tick(HandControl hands)
        {
            float blend = Mathf.Clamp01(Time.unscaledDeltaTime * 20f);
            for (int h = 0; h < 2; h++)
            {
                TrackedHand t = hands != null ? hands.GetHand(h) : null;
                bool use = ModSettings.FingerMirror.Value && t != null && t.Present && t.Score >= 0.3f;
                if (use)
                {
                    FingerCurls.Compute(t.Lm, Target);
                    for (int f = 0; f < 5; f++)
                        Curls[h][f] = Use[h] ? Mathf.Lerp(Curls[h][f], Target[f], blend) : Target[f];
                }
                Use[h] = use;
            }
            Write();

            if (HandLog.Verbose && (Use[0] || Use[1]) && Time.realtimeSinceStartup >= _nextLog)
            {
                _nextLog = Time.realtimeSinceStartup + 1f;
                for (int h = 0; h < 2; h++)
                    if (Use[h])
                        HandLog.Detail("dedos " + HandActions.HandName(h) + " (0 aberto, 1 fechado): "
                            + Curls[h][0].ToString("F1") + " " + Curls[h][1].ToString("F1") + " " + Curls[h][2].ToString("F1")
                            + " " + Curls[h][3].ToString("F1") + " " + Curls[h][4].ToString("F1"));
            }
        }

        public static void Postfix()
        {
            Write();
        }

        private static void Write()
        {
            if (_failed || (!Use[0] && !Use[1])) return;

            try
            {
                var rig = Player.RigManager;
                if (rig == null) return;
                if (Use[0]) Apply(rig.ControllerRig.leftController, rig.physicsRig.m_handLf.GetComponent<Hand>(), Curls[0]);
                if (Use[1]) Apply(rig.ControllerRig.rightController, rig.physicsRig.m_handRt.GetComponent<Hand>(), Curls[1]);
            }
            catch (Exception e)
            {
                _failed = true;
                HandLog.Warn("Imitacao dos dedos desligada (erro): " + e.Message);
            }
        }

        private static void Apply(BaseController c, Hand hand, float[] curl)
        {
            if (c == null || (hand != null && hand.m_CurrentAttachedGO != null)) return;
            c._processedThumb = curl[0];
            c._processedIndex = curl[1];
            c._processedMiddle = curl[2];
            c._processedRing = curl[3];
            c._processedPinky = curl[4];
        }
    }
}
