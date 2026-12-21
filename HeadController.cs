using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using FlatPlayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BonelabMobileVR
{
    /// <summary>
    /// Liga o giroscopio (Core.HeadYaw/HeadPitch/HeadRoll) a camera do FlatPlayer.
    ///
    /// Como o FlatPlayer funciona (lido do FlatPlayer.dll 2.2.1):
    ///  - FlatBooter.GamepadFlow() roda todo frame e soma o olhar do mouse/analogico em "cameraLastRotation"
    ///    (Vector2: x = yaw, y = pitch, em graus);
    ///  - depois monta rot = AngleAxis(x, up) * AngleAxis(y, left) e grava em FlatBooter.XRHmd._rotation.
    ///
    /// Prefix: poe o giroscopio em cameraLastRotation (somado ao olhar manual do mouse/analogico).
    /// Postfix: aplica o roll e, no modo "maos livres" (X/C do FlatPlayer), garante que a cabeca continue
    /// seguindo o giroscopio mesmo se o FlatPlayer deixar a camera parada.
    /// ApplyDirect: rede de seguranca para frames em que o GamepadFlow nem roda.
    /// </summary>
    public static class HeadController
    {
        public static bool GyroEnabled = true;

        public static int LastFlowFrame = -1;

        private static Vector2 _lastApplied;   // ultimo valor do giroscopio que escrevemos
        private static Vector2 _manual;        // olhar manual acumulado (mouse/analogico)
        private static bool _wasActive;
        private static bool _zeroManual;

        private static bool _hasRollWritten;
        private static Quaternion _lastRollWritten;
        private static bool _loggedHandsFree;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Install(HarmonyLib.Harmony harmony)
        {
            var original = AccessTools.Method(typeof(FlatBooter), "GamepadFlow");
            if (original == null)
                throw new Exception("FlatBooter.GamepadFlow nao encontrado (versao do FlatPlayer mudou?)");

            harmony.Patch(
                original,
                prefix: new HarmonyMethod(typeof(HeadController), nameof(Prefix)),
                postfix: new HarmonyMethod(typeof(HeadController), nameof(Postfix)));
        }

        /// <summary>Re-sincroniza com o giroscopio SEM mexer na camera (usado ao ligar/desligar).</summary>
        public static void Rebase()
        {
            _wasActive = false;
        }

        /// <summary>Recentralizar: a camera volta a olhar para a frente (yaw 0, sem olhar manual acumulado).</summary>
        public static void RecenterView()
        {
            _wasActive = false;
            _zeroManual = true;
        }

        private static Quaternion Compose(Vector2 look)
        {
            return Quaternion.AngleAxis(look.x, Vector3.up) * Quaternion.AngleAxis(look.y, Vector3.left);
        }

        private static bool SameExact(Quaternion a, Quaternion b)
        {
            return a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;
        }

        private static int _mouseFrame = -1;

        private static bool Hybrid
        {
            get { return ModSettings.HybridMode.Value && GyroEnabled && Core.HasSignal; }
        }

        /// <summary>Modo hibrido (F10): giroscopio + mouse, lido direto do mouse (nao depende do FlatPlayer).</summary>
        private static Vector2 HybridLook(Vector2 current)
        {
            Core.RefreshPose();
            Vector2 gyro = new Vector2(Core.HeadYaw, Core.HeadPitch);

            if (!_wasActive)
            {
                _manual = _zeroManual ? Vector2.zero : current - gyro;
                _zeroManual = false;
                _wasActive = true;
            }

            Mouse mouse = Mouse.current;
            // Segurando X ou C o mouse mexe as maos, entao a camera fica so com a cabeca
            if (mouse != null && _mouseFrame != Time.frameCount && !Input.GetKey(KeyCode.X) && !Input.GetKey(KeyCode.C))
            {
                _mouseFrame = Time.frameCount;
                Vector2 d = mouse.delta.ReadValue();
                _manual += d * ModSettings.MouseSensitivity.Value;
            }

            Vector2 look = gyro + _manual;
            look.y = Mathf.Clamp(look.y, -87f, 87f);
            _manual.y = look.y - gyro.y;
            _lastApplied = gyro;
            return look;
        }

        private static void WriteHybrid(Vector2 look)
        {
            var hmd = FlatBooter.XRHmd;
            if (hmd == null) return;
            Quaternion q = Compose(look);
            if (ModSettings.EnableRoll.Value) q = q * Quaternion.AngleAxis(Core.HeadRoll, Vector3.forward);
            hmd._rotation = q;
            _hasRollWritten = false;
        }

        // ___cameraLastRotation = campo privado do FlatBooter (Harmony injeta pelo nome)
        public static void Prefix(ref Vector2 ___cameraLastRotation)
        {
            LastFlowFrame = Time.frameCount;

            if (!GyroEnabled || !Core.HasSignal)
            {
                _wasActive = false;
                return;
            }

            if (Hybrid)
            {
                ___cameraLastRotation = HybridLook(___cameraLastRotation);
                return;
            }

            Core.RefreshPose();
            Vector2 gyro = new Vector2(Core.HeadYaw, Core.HeadPitch);

            if (!_wasActive)
            {
                // Ao ativar/recentralizar/reconectar: preserva a visao atual (sem pulo)
                _manual = _zeroManual ? Vector2.zero : ___cameraLastRotation - gyro;
                _zeroManual = false;
                _wasActive = true;
            }
            else if (ModSettings.AllowManualLook.Value)
            {
                // O que o FlatPlayer somou no frame anterior (mouse/analogico)
                _manual = ___cameraLastRotation - _lastApplied;
            }

            ___cameraLastRotation = gyro + _manual;
            _lastApplied = gyro;
        }

        public static void Postfix(ref Vector2 ___cameraLastRotation)
        {
            if (!GyroEnabled || !Core.HasSignal)
            {
                _hasRollWritten = false;
                return;
            }

            if (Hybrid)
            {
                WriteHybrid(___cameraLastRotation);
                return;
            }

            var hmd = FlatBooter.XRHmd;
            if (hmd == null) return;

            Quaternion current = hmd._rotation;
            bool fixedByUs = false;

            // Modo "maos livres" (X/C): o FlatPlayer pode deixar a cabeca parada porque o mouse vai para as maos.
            // Se a rotacao gravada nao bate com o que o giroscopio pede, nos escrevemos a rotacao certa.
            if (ModSettings.HandsFreeGyro.Value)
            {
                Quaternion expected = Compose(___cameraLastRotation);
                if (Quaternion.Angle(current, expected) > 1.5f)
                {
                    current = expected;
                    fixedByUs = true;
                    _hasRollWritten = false;

                    if (!_loggedHandsFree && ModSettings.DebugLog.Value)
                    {
                        _loggedHandsFree = true;
                        MelonLoader.MelonLogger.Msg("Maos livres: mantendo a cabeca no giroscopio (a camera estava parada).");
                    }
                }
            }

            float roll = ModSettings.EnableRoll.Value ? Core.HeadRoll : 0f;

            if (Mathf.Abs(roll) < 0.01f)
            {
                if (fixedByUs) hmd._rotation = current;
                _hasRollWritten = false;
                return;
            }

            // Se o FlatPlayer nao reescreveu a rotacao neste frame, nao soma o roll de novo
            if (!fixedByUs && _hasRollWritten && SameExact(current, _lastRollWritten)) return;

            Quaternion withRoll = current * Quaternion.AngleAxis(roll, Vector3.forward);
            hmd._rotation = withRoll;
            _lastRollWritten = withRoll;
            _hasRollWritten = true;
        }

        /// <summary>
        /// Chamado todo frame pelo Core (OnLateUpdate). Se o GamepadFlow NAO rodou neste frame
        /// (ex.: FlatPlayer pausa esse fluxo no modo maos livres), aplicamos o giroscopio direto na cabeca.
        /// </summary>
        public static void ApplyDirect()
        {
            if (Hybrid)
            {
                Vector2 current = _manual + _lastApplied;
                if (!_wasActive && FlatBooter.XRHmd != null)
                {
                    Vector3 a = FlatBooter.XRHmd._rotation.eulerAngles;
                    current = new Vector2(a.y, a.x > 180f ? 360f - a.x : -a.x);
                }
                WriteHybrid(HybridLook(current));
                return;
            }

            if (!GyroEnabled || !Core.HasSignal || !ModSettings.HandsFreeGyro.Value) return;
            if (LastFlowFrame == Time.frameCount) return;

            var hmd = FlatBooter.XRHmd;
            if (hmd == null) return;

            Core.RefreshPose();

            if (!_wasActive)
            {
                Quaternion cur = hmd._rotation;
                Vector3 e = cur.eulerAngles;
                float pitch = e.x > 180f ? e.x - 360f : e.x;
                _manual = _zeroManual ? Vector2.zero : new Vector2(e.y - Core.HeadYaw, -pitch - Core.HeadPitch);
                _zeroManual = false;
                _wasActive = true;
            }

            Vector2 look = new Vector2(Core.HeadYaw, Core.HeadPitch) + _manual;
            look.y = Mathf.Clamp(look.y, -87f, 87f);
            _lastApplied = new Vector2(Core.HeadYaw, Core.HeadPitch);

            Quaternion q = Compose(look);
            float roll = ModSettings.EnableRoll.Value ? Core.HeadRoll : 0f;
            if (Mathf.Abs(roll) >= 0.01f) q = q * Quaternion.AngleAxis(roll, Vector3.forward);

            hmd._rotation = q;
            _hasRollWritten = false;

            if (!_loggedHandsFree && ModSettings.DebugLog.Value)
            {
                _loggedHandsFree = true;
                MelonLoader.MelonLogger.Msg("Maos livres: o FlatPlayer nao rodou o fluxo da camera; aplicando o giroscopio direto.");
            }
        }
    }
}
