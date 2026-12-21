using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;
using UnityEngine;

namespace BonelabMobileVR
{
    /// <summary>
    /// Copia os "dados URP" (pos-processamento, sombras, antialiasing, volumes...) da camera do jogo para as
    /// cameras dos olhos. Feito por reflexao em tempo de execucao, entao nao depende de nenhuma DLL extra e,
    /// se algo nao existir, simplesmente nao faz nada (e escreve no log).
    /// </summary>
    public static class UrpCameraData
    {
        private static readonly string[] CopyProps = new string[]
        {
            "renderShadows", "requiresDepthOption", "requiresColorOption", "renderPostProcessing",
            "antialiasing", "antialiasingQuality", "stopNaN", "dithering", "allowXRRendering",
            "volumeLayerMask", "volumeTrigger"
        };

        // O que desligamos na camera principal (ela nao desenha mais nada, so pinta de preto)
        private static readonly string[] LightProps = new string[] { "renderPostProcessing", "renderShadows" };

        private static bool _resolved;
        private static bool _available;
        private static MethodInfo _getData;
        private static Type _dataType;

        public static bool Available
        {
            get { Resolve(); return _available; }
        }

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;

            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    string name = asm.GetName().Name;
                    if (name.IndexOf("RenderPipelines.Universal", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException e) { types = e.Types; }

                    foreach (Type t in types)
                    {
                        if (t == null) continue;
                        MethodInfo m = null;
                        try { m = t.GetMethod("GetUniversalAdditionalCameraData", BindingFlags.Public | BindingFlags.Static); }
                        catch (Exception) { }
                        if (m == null) continue;

                        _getData = m;
                        _dataType = m.ReturnType;
                        _available = true;
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                MelonLogger.Warning("URP: nao consegui procurar os dados de camera: " + e.Message);
            }

            MelonLogger.Warning("URP: dados de camera nao encontrados. As cameras dos olhos usarao o padrao.");
        }

        private static object GetData(Camera cam)
        {
            Resolve();
            if (!_available || cam == null) return null;
            try { return _getData.Invoke(null, new object[] { cam }); }
            catch (Exception) { return null; }
        }

        /// <summary>Le os valores atuais da camera (para copiar depois / restaurar).</summary>
        public static Dictionary<string, object> Snapshot(Camera cam)
        {
            Dictionary<string, object> snap = new Dictionary<string, object>();
            object data = GetData(cam);
            if (data == null) return snap;

            for (int i = 0; i < CopyProps.Length; i++)
            {
                try
                {
                    PropertyInfo pi = _dataType.GetProperty(CopyProps[i], BindingFlags.Public | BindingFlags.Instance);
                    if (pi == null || !pi.CanRead) continue;
                    snap[CopyProps[i]] = pi.GetValue(data, null);
                }
                catch (Exception) { }
            }
            return snap;
        }

        /// <summary>Aplica os valores guardados na camera alvo (olhos).</summary>
        public static void Apply(Dictionary<string, object> snap, Camera target)
        {
            if (snap == null || snap.Count == 0) return;
            object data = GetData(target);
            if (data == null) return;

            int ok = 0;
            foreach (KeyValuePair<string, object> kv in snap)
            {
                try
                {
                    PropertyInfo pi = _dataType.GetProperty(kv.Key, BindingFlags.Public | BindingFlags.Instance);
                    if (pi == null || !pi.CanWrite || kv.Value == null) continue;
                    pi.SetValue(data, kv.Value, null);
                    ok++;
                }
                catch (Exception) { }
            }

            if (ModSettings.DebugLog.Value)
                MelonLogger.Msg("URP: " + ok + "/" + snap.Count + " ajustes copiados para " + target.gameObject.name + ".");
        }

        /// <summary>Desliga pos-processamento e sombras na camera principal (ela so pinta de preto).</summary>
        public static void LightenMain(Camera main)
        {
            object data = GetData(main);
            if (data == null) return;

            for (int i = 0; i < LightProps.Length; i++)
            {
                try
                {
                    PropertyInfo pi = _dataType.GetProperty(LightProps[i], BindingFlags.Public | BindingFlags.Instance);
                    if (pi != null && pi.CanWrite) pi.SetValue(data, false, null);
                }
                catch (Exception) { }
            }
        }

        public static void RestoreMain(Camera main, Dictionary<string, object> snap)
        {
            if (snap == null) return;
            object data = GetData(main);
            if (data == null) return;

            for (int i = 0; i < LightProps.Length; i++)
            {
                try
                {
                    object v;
                    if (!snap.TryGetValue(LightProps[i], out v) || v == null) continue;
                    PropertyInfo pi = _dataType.GetProperty(LightProps[i], BindingFlags.Public | BindingFlags.Instance);
                    if (pi != null && pi.CanWrite) pi.SetValue(data, v, null);
                }
                catch (Exception) { }
            }
        }
    }
}
