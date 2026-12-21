using System;
using MelonLoader;

namespace BonelabMobileVR
{
    public enum SmoothingLevel
    {
        Desligada,
        Leve,
        Media,
        Forte
    }

    /// <summary>
    /// Todas as configuracoes do mod (MelonPreferences.cfg, secao BonelabMobileVR).
    /// O BoneMenu e o resto do mod leem e gravam por aqui, entao tudo vale na hora e fica salvo.
    /// </summary>
    public static class ModSettings
    {
        public static MelonPreferences_Category Cat;

        public static MelonPreferences_Entry<int> UdpPort;
        public static MelonPreferences_Entry<string> RecenterKey;
        public static MelonPreferences_Entry<string> ToggleGyroKey;
        public static MelonPreferences_Entry<bool> InvertYaw;
        public static MelonPreferences_Entry<bool> InvertPitch;
        public static MelonPreferences_Entry<bool> InvertRoll;
        public static MelonPreferences_Entry<bool> DebugLog;
        public static MelonPreferences_Entry<bool> GyroEnabled;
        public static MelonPreferences_Entry<bool> AllowManualLook;
        public static MelonPreferences_Entry<bool> EnableRoll;
        public static MelonPreferences_Entry<bool> SbsEnabled;
        public static MelonPreferences_Entry<float> IpdMm;
        public static MelonPreferences_Entry<float> OuterMargin;
        public static MelonPreferences_Entry<float> CenterGap;
        public static MelonPreferences_Entry<float> EyeScale;
        public static MelonPreferences_Entry<float> VerticalMargin;
        public static MelonPreferences_Entry<int> SettingsVersion;
        public static MelonPreferences_Entry<float> LensDistanceMm;     // distancia tela-lente atual
        public static MelonPreferences_Entry<float> LensDistanceRefMm;  // distancia de referencia do formato (para o ajuste do FOV)
        public static MelonPreferences_Entry<float> LensVisiblePct;     // tamanho da area visivel da lente (100 = padrao)
        public static MelonPreferences_Entry<float> LensShiftX;         // centro da lente: + aproxima do nariz
        public static MelonPreferences_Entry<float> LensShiftY;         // centro da lente: + sobe

        // Hand Tracking (so e usado depois de ligar com F7)
        public static MelonPreferences_Entry<string> HandToggleKey;
        public static MelonPreferences_Entry<int> HandPort;
        public static MelonPreferences_Entry<bool> HandMirror;
        public static MelonPreferences_Entry<bool> HandSwap;
        public static MelonPreferences_Entry<bool> HandLogVerbose;
        public static MelonPreferences_Entry<float> HandStableMs;
        public static MelonPreferences_Entry<float> HandReleaseMs;
        public static MelonPreferences_Entry<float> HandHoldMs;
        public static MelonPreferences_Entry<float> HandDoubleMs;
        public static MelonPreferences_Entry<string> HandPointerPref;
        public static MelonPreferences_Entry<float> HandPointerSens;
        public static MelonPreferences_Entry<float> PhoneAspect;
        public static MelonPreferences_Entry<string> LensPref;
        public static MelonPreferences_Entry<string> SmoothPref;
        public static MelonPreferences_Entry<float> PredictionMs;
        public static MelonPreferences_Entry<bool> CopyUrpData;
        public static MelonPreferences_Entry<bool> OptimizeMainCamera;
        public static MelonPreferences_Entry<float> FovDegrees;
        public static MelonPreferences_Entry<float> VignetteScale;
        public static MelonPreferences_Entry<bool> HandsFreeGyro;
        public static MelonPreferences_Entry<bool> FingerMirror;
        public static MelonPreferences_Entry<string> ReconnectKey;
        public static MelonPreferences_Entry<bool> HybridMode;
        public static MelonPreferences_Entry<float> MouseSensitivity;
        public static MelonPreferences_Entry<bool> DistortionEnabled;
        public static MelonPreferences_Entry<float> DistortionK;

        /// <summary>Pedido para o SbsRenderer recriar as cameras dos olhos no proximo frame.</summary>
        public static volatile bool RebuildEyes;

        public static void Init()
        {
            Cat = MelonPreferences.CreateCategory("BonelabMobileVR");

            UdpPort = Cat.CreateEntry("UdpPort", 4242);
            RecenterKey = Cat.CreateEntry("RecenterKey", "F8");
            ToggleGyroKey = Cat.CreateEntry("ToggleGyroKey", "F9");
            InvertYaw = Cat.CreateEntry("InvertYaw", false);
            InvertPitch = Cat.CreateEntry("InvertPitch", false);
            InvertRoll = Cat.CreateEntry("InvertRoll", false);
            DebugLog = Cat.CreateEntry("DebugLog", true);
            GyroEnabled = Cat.CreateEntry("GyroEnabled", true);
            AllowManualLook = Cat.CreateEntry("AllowManualLook", true);
            EnableRoll = Cat.CreateEntry("EnableRoll", false);
            SbsEnabled = Cat.CreateEntry("SbsEnabled", true);
            IpdMm = Cat.CreateEntry("IpdMm", 64f);
            OuterMargin = Cat.CreateEntry("OuterMargin", 0f);
            CenterGap = Cat.CreateEntry("CenterGap", 0f);
            SettingsVersion = Cat.CreateEntry("SettingsVersion", 0);
            LensDistanceMm = Cat.CreateEntry("LensDistanceMm", 0f);
            LensDistanceRefMm = Cat.CreateEntry("LensDistanceRefMm", 0f);
            LensVisiblePct = Cat.CreateEntry("LensVisiblePct", 100f);
            LensShiftX = Cat.CreateEntry("LensShiftX", 0f);
            LensShiftY = Cat.CreateEntry("LensShiftY", 0f);

            HandToggleKey = Cat.CreateEntry("HandToggleKey", "F7");
            HandPort = Cat.CreateEntry("HandPort", 4243);
            HandMirror = Cat.CreateEntry("HandMirror", false);
            HandSwap = Cat.CreateEntry("HandSwap", false);
            HandLogVerbose = Cat.CreateEntry("HandLogVerbose", true);
            HandStableMs = Cat.CreateEntry("HandStableMs", 100f);
            HandReleaseMs = Cat.CreateEntry("HandReleaseMs", 80f);
            HandHoldMs = Cat.CreateEntry("HandHoldMs", 600f);
            HandDoubleMs = Cat.CreateEntry("HandDoubleMs", 700f);
            HandPointerPref = Cat.CreateEntry("HandPointer", "Desligado");
            HandPointerSens = Cat.CreateEntry("HandPointerSens", 1f);

            // Migracao: versao 2 = imagens encostadas no meio e cobrindo a tela toda
            if (SettingsVersion.Value < 2)
            {
                OuterMargin.Value = 0f;
                CenterGap.Value = 0f;
                SettingsVersion.Value = 2;
            }
            PhoneAspect = Cat.CreateEntry("PhoneAspect", 2.22f);
            LensPref = Cat.CreateEntry("LensShape", "Quadrada");
            SmoothPref = Cat.CreateEntry("Smoothing", "Leve");
            PredictionMs = Cat.CreateEntry("PredictionMs", 0f);
            CopyUrpData = Cat.CreateEntry("CopyUrpData", true);
            OptimizeMainCamera = Cat.CreateEntry("OptimizeMainCamera", true);
            FovDegrees = Cat.CreateEntry("FovDegrees", 0f);
            VignetteScale = Cat.CreateEntry("VignetteScale", 1f);
            HandsFreeGyro = Cat.CreateEntry("HandsFreeGyro", true);
            FingerMirror = Cat.CreateEntry("FingerMirror", true);
            ReconnectKey = Cat.CreateEntry("ReconnectKey", "F10");
            HybridMode = Cat.CreateEntry("HybridMode", false);
            MouseSensitivity = Cat.CreateEntry("MouseSensitivity", 0.1f);
            DistortionEnabled = Cat.CreateEntry("DistortionEnabled", true);
            EyeScale = Cat.CreateEntry("EyeScale", 1f);
            VerticalMargin = Cat.CreateEntry("VerticalMargin", 0f);
            DistortionK = Cat.CreateEntry("DistortionK", 0.25f);

            Save();
        }

        /// <summary>Aplica os valores padrao de um formato de lente (e salva).</summary>
        public static void ApplyProfile(LensProfile p)
        {
            if (p.IpdMm > 0f) IpdMm.Value = p.IpdMm;
            FovDegrees.Value = p.FovDegrees;
            DistortionK.Value = p.Distortion;
            OuterMargin.Value = p.OuterMargin;
            CenterGap.Value = p.CenterGap;
            EyeScale.Value = p.EyeScale;
            VerticalMargin.Value = p.VerticalMargin;
            DistortionEnabled.Value = false;
            LensDistanceMm.Value = p.ScreenLensDistanceMm;
            LensDistanceRefMm.Value = p.ScreenLensDistanceMm;
            LensVisiblePct.Value = 100f;
            LensShiftX.Value = 0f;
            LensShiftY.Value = 0f;
            Save();
        }

        public static void Save()
        {
            try { Cat.SaveToFile(false); }
            catch (Exception) { }
        }

        public static BonelabMobileVR.HandTracking.HandPointerMode GetPointerMode()
        {
            BonelabMobileVR.HandTracking.HandPointerMode m;
            if (Enum.TryParse(HandPointerPref.Value, true, out m)) return m;
            return BonelabMobileVR.HandTracking.HandPointerMode.Desligado;
        }

        public static void SetPointerMode(BonelabMobileVR.HandTracking.HandPointerMode m)
        {
            HandPointerPref.Value = m.ToString();
            Save();
        }

        public static SmoothingLevel GetSmoothing()
        {
            SmoothingLevel level;
            if (Enum.TryParse(SmoothPref.Value, true, out level)) return level;
            return SmoothingLevel.Leve;
        }

        public static void SetSmoothing(SmoothingLevel level)
        {
            SmoothPref.Value = level.ToString();
            Save();
        }
    }
}
