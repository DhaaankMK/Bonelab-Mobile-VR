using System;
using MelonLoader;

namespace BonelabMobileVR.HandTracking
{
    /// <summary>Log do Hand Tracking. "Detalhado" mostra cada evento; o normal mostra so o essencial.</summary>
    public static class HandLog
    {
        public static bool Verbose = true;

        public static void Info(string s)
        {
            MelonLogger.Msg("[Hand] " + s);
        }

        public static void Detail(string s)
        {
            if (Verbose) MelonLogger.Msg("[Hand] " + s);
        }

        public static void Warn(string s)
        {
            MelonLogger.Warning("[Hand] " + s);
        }

        public static void Error(string s)
        {
            MelonLogger.Error("[Hand] " + s);
        }
    }
}
