using System;
using MelonLoader;
using UnityEngine;
using BonelabMobileVR.HandTracking;

[assembly: MelonInfo(typeof(BonelabMobileVR.Core), "BonelabMobileVR", "1.0.0", "DhaaankMK")]
[assembly: MelonGame("Stress Level Zero", "BONELAB")]

namespace BonelabMobileVR
{
    public class Core : MelonMod
    {
        public static Core Instance;

        // Pose pronta (ja filtrada/prevista) para o FlatPlayer
        public static float HeadYaw;    // graus, relativo ao ultimo Recenter
        public static float HeadPitch;  // graus
        public static float HeadRoll;   // graus
        public static bool HasSignal;   // true se chegou pacote no ultimo segundo

        private UdpReceiver _udp;
        private HeadTracker _tracker;
        private SbsRenderer _sbs;
        private bool _sbsFailed;
        private bool _guiFailed;

        private KeyCode _recenterCode = KeyCode.F8;
        private KeyCode _toggleCode = KeyCode.F9;
        private KeyCode _handCode = KeyCode.F7;
        private HandControl _hands;
        private KeyCode _reconnectCode = KeyCode.F10;
        private bool _legacyInputOk = true;

        private bool _wasSignal;
        private float _nextLogTime;
        private long _lastLoggedPackets;
        private double _lastLogClock;
        private float _nextRejectCheck;
        private long _lastRejectedReported;
        private float _nextStatusTime;
        private long _lastStatusPackets;
        private double _lastStatusClock;

        public override void OnInitializeMelon()
        {
            Instance = this;
            ModSettings.Init();

            HeadController.GyroEnabled = ModSettings.GyroEnabled.Value;
            LensProfiles.Current = LensProfiles.Parse(ModSettings.LensPref.Value, LensShape.Quadrada);

            if (!Enum.TryParse(ModSettings.RecenterKey.Value, true, out _recenterCode))
            {
                _recenterCode = KeyCode.F8;
                LoggerInstance.Warning("RecenterKey invalida, usando F8.");
            }

            if (!Enum.TryParse(ModSettings.ToggleGyroKey.Value, true, out _toggleCode))
            {
                _toggleCode = KeyCode.F9;
                LoggerInstance.Warning("ToggleGyroKey invalida, usando F9.");
            }

            if (!Enum.TryParse(ModSettings.HandToggleKey.Value, true, out _handCode))
            {
                _handCode = KeyCode.F7;
                LoggerInstance.Warning("HandToggleKey invalida, usando F7.");
            }

            if (!Enum.TryParse(ModSettings.ReconnectKey.Value, true, out _reconnectCode))
            {
                _reconnectCode = KeyCode.F10;
                LoggerInstance.Warning("ReconnectKey invalida, usando F10.");
            }

            InstallHeadController();

            try { FingerMirror.Install(HarmonyInstance); }
            catch (Exception e) { LoggerInstance.Error("Imitacao dos dedos indisponivel: " + e.Message); }

            _sbs = new SbsRenderer();

            StartReceiver();
        }

        private void StartReceiver()
        {
            _udp = new UdpReceiver(ModSettings.UdpPort.Value);
            _udp.HandPort = ModSettings.HandPort.Value;
            string error;
            if (_udp.Start(out error))
            {
                _tracker = new HeadTracker(_udp);
                LoggerInstance.Msg("Ouvindo giroscopio na porta UDP " + ModSettings.UdpPort.Value + ". Recenter: " + _recenterCode);
            }
            else
            {
                LoggerInstance.Error("Nao consegui abrir a porta UDP " + ModSettings.UdpPort.Value + ": " + error);
                _udp = null;
                _tracker = null;
            }
        }

        /// <summary>Ao ligar o modo hibrido (F10): fecha e reabre as portas, esquecendo a sessao anterior do celular.</summary>
        private void Reconnect()
        {
            LoggerInstance.Msg("Reconectando com o celular...");
            if (_udp != null) _udp.Stop();
            HasSignal = false;
            _wasSignal = false;
            _lastLoggedPackets = 0;
            _lastStatusPackets = 0;
            _lastRejectedReported = 0;
            HeadController.GyroEnabled = true;
            HeadController.Rebase();
            StartReceiver();

            if (_hands != null && _hands.Active)
            {
                SetHandsInternal(false);
                SetHandsInternal(true);
            }
        }

        public override void OnLateInitializeMelon()
        {
            try
            {
                ModMenu.Build();
                LoggerInstance.Msg("Menu 'Bonelab Mobile VR' criado no BoneMenu. Formato de lente: " + LensProfiles.CurrentProfile.Name);
            }
            catch (Exception e)
            {
                LoggerInstance.Error("Nao consegui criar o menu no BoneMenu: " + e.Message);
            }
        }

        public override void OnDeinitializeMelon()
        {
            if (_hands != null) _hands.Shutdown();
            if (_udp != null) _udp.Stop();
        }

        public override void OnLateUpdate()
        {
            if (_sbs != null && !_sbsFailed)
            {
                try
                {
                    _sbs.Update();
                }
                catch (Exception e)
                {
                    _sbsFailed = true;
                    LoggerInstance.Error("Side-by-Side falhou e foi desligado: " + e);
                    try { _sbs.Restore(); } catch (Exception) { }
                }
            }

            try
            {
                HeadController.ApplyDirect();
            }
            catch (Exception e)
            {
                LoggerInstance.Warning("Giroscopio direto (maos livres) falhou: " + e.Message);
                ModSettings.HandsFreeGyro.Value = false;
            }
        }

        public override void OnGUI()
        {
            if (_sbs == null || _sbsFailed || _guiFailed) return;

            try
            {
                _sbs.DrawGui();
            }
            catch (Exception e)
            {
                // Nao desliga o SBS pra sempre: a camera principal ja esta com culling 0,
                // entao parar o OnGUI deixa a tela preta. Volta para desenho direto na tela.
                LoggerInstance.Warning("Desenho da lente falhou, distorcao desligada:\n" + e);
                try { _sbs.DisableDistortion(); } catch (Exception) { }
            }
        }

        public override void OnUpdate()
        {
            // Hand Tracking: so existe depois de apertar F7 (a porta UDP so abre nessa hora)
            if (KeyPressed(_handCode)) SetHandsInternal(!(_hands != null && _hands.Active));
            if (_hands != null && _hands.Active) _hands.Tick();
            FingerMirror.Tick(_hands);

            if (KeyPressed(_reconnectCode))
            {
                ModSettings.HybridMode.Value = !ModSettings.HybridMode.Value;
                ModSettings.Save();
                LoggerInstance.Msg("Modo hibrido (cabeca + mouse) " + (ModSettings.HybridMode.Value ? "LIGADO" : "DESLIGADO"));
                if (ModSettings.HybridMode.Value) Reconnect();
                else HeadController.Rebase();
            }

            if (_udp == null || _tracker == null) return;

            _udp.HandsOn = _hands != null && _hands.Active;
            if (KeyPressed(_recenterCode) || _udp.TakeRecenterRequest()) Recenter();

            if (KeyPressed(_toggleCode))
            {
                HeadController.GyroEnabled = !HeadController.GyroEnabled;
                HeadController.Rebase();
                LoggerInstance.Msg("Giroscopio " + (HeadController.GyroEnabled ? "LIGADO" : "DESLIGADO (mouse/controle)"));
            }

            PullPose();

            if (_wasSignal && !HasSignal)
                LoggerInstance.Warning("Sinal do celular perdido (sem pacotes). Mantendo a ultima posicao.");
            else if (!_wasSignal && HasSignal)
                LoggerInstance.Msg("Sinal do celular ativo.");
            _wasSignal = HasSignal;

            float now = Time.realtimeSinceStartup;

            if (now >= _nextRejectCheck)
            {
                _nextRejectCheck = now + 3f;
                ReceiverStats st = _udp.GetStats(false);
                if (st.Rejected > _lastRejectedReported && st.Packets == 0)
                {
                    _lastRejectedReported = st.Rejected;
                    LoggerInstance.Warning("Estao chegando pacotes UDP na porta " + ModSettings.UdpPort.Value
                        + " mas em formato desconhecido (ultimo com " + st.LastRejectedLength
                        + " bytes). Formatos aceitos: OpenTrack (48 bytes) ou BMV2 (36 bytes).");
                }
            }

            if (now >= _nextStatusTime)
            {
                _nextStatusTime = now + 1f;
                UpdateStatus();
            }

            if (ModSettings.DebugLog.Value && HasSignal && now >= _nextLogTime)
            {
                _nextLogTime = now + 2f;
                ReceiverStats st = _udp.GetStats(true);
                double clock = UdpReceiver.Now();
                double span = clock - _lastLogClock;
                long delta = st.Packets - _lastLoggedPackets;
                _lastLoggedPackets = st.Packets;
                _lastLogClock = clock;

                if (st.Packets > 0 && span > 0.1)
                {
                    LoggerInstance.Msg("UDP " + st.Format + ": " + (delta / span).ToString("F0") + " pacotes/s | intervalo medio "
                        + st.AvgGapMs.ToString("F1") + " ms, maior " + st.MaxGapMs.ToString("F0") + " ms | perdidos " + st.Lost
                        + " | yaw " + HeadYaw.ToString("F1") + " pitch " + HeadPitch.ToString("F1") + " roll " + HeadRoll.ToString("F1"));
                }
            }
        }

        /// <summary>Atualiza a pose (drena os pacotes, filtra e preve). Pode ser chamado varias vezes por frame.</summary>
        private void PullPose()
        {
            _tracker.Tick();
            HasSignal = _tracker.HasSignal;
            HeadYaw = _tracker.Yaw;
            HeadPitch = _tracker.Pitch;
            HeadRoll = _tracker.Roll;
        }

        public static void RefreshPose()
        {
            if (Instance != null && Instance._tracker != null) Instance.PullPose();
        }

        public static void ToggleGyroNow()
        {
            HeadController.GyroEnabled = !HeadController.GyroEnabled;
            HeadController.Rebase();
            if (Instance != null) Instance.LoggerInstance.Msg("Giroscopio " + (HeadController.GyroEnabled ? "LIGADO" : "DESLIGADO (mouse/controle)"));
        }

        public static bool HandsActive
        {
            get { return Instance != null && Instance._hands != null && Instance._hands.Active; }
        }

        public static string HandsStatus
        {
            get { return Instance != null && Instance._hands != null ? Instance._hands.StatusText : "desligado"; }
        }

        public static void SetHands(bool on)
        {
            if (Instance != null) Instance.SetHandsInternal(on);
        }

        public static void ReloadHandGestures()
        {
            if (Instance != null && Instance._hands != null) Instance._hands.ReloadGestures();
        }

        public static void RecreateHandGestures()
        {
            if (Instance == null) return;
            if (Instance._hands == null) Instance._hands = new HandControl();
            Instance._hands.RecreateDefaultGestures();
        }

        private void SetHandsInternal(bool on)
        {
            if (on && _hands == null) _hands = new HandControl(); // criado so agora, na primeira vez
            if (_hands == null) return;

            if (_hands.Active != on)
            {
                bool ok = _hands.SetActive(on);
                LoggerInstance.Msg("Hand Tracking " + (_hands.Active ? "LIGADO (F7 para desligar)" : (ok ? "DESLIGADO" : "nao ligou, veja o log [Hand]")));
            }
            ModMenu.SetHandState(_hands.Active);
        }

        public static void RecenterNow()
        {
            if (Instance != null) Instance.Recenter();
        }

        private void Recenter()
        {
            if (_tracker != null) _tracker.Recenter();
            HeadYaw = 0f;
            HeadController.RecenterView();
            LoggerInstance.Msg("Recentralizado.");
        }

        private void UpdateStatus()
        {
            try
            {
                ReceiverStats st = _udp.GetStats(false);
                double clock = UdpReceiver.Now();
                double span = clock - _lastStatusClock;
                double pps = span > 0.1 ? (st.Packets - _lastStatusPackets) / span : 0.0;
                _lastStatusPackets = st.Packets;
                _lastStatusClock = clock;

                ModMenu.UpdateStatus(HasSignal, pps, st, HeadYaw, HeadPitch, HeadRoll);
            }
            catch (Exception)
            {
            }
        }

        private void InstallHeadController()
        {
            try
            {
                HeadController.Install(HarmonyInstance);
                LoggerInstance.Msg("Ligado ao FlatPlayer (GamepadFlow).");
            }
            catch (Exception e)
            {
                LoggerInstance.Error("Falha ao ligar no FlatPlayer: " + e.Message);
            }
        }

        private bool KeyPressed(KeyCode key)
        {
            if (!_legacyInputOk) return false;

            try
            {
                return Input.GetKeyDown(key);
            }
            catch (Exception e)
            {
                _legacyInputOk = false;
                LoggerInstance.Warning("Input legado indisponivel (recenter por tecla desativado): " + e.Message);
                return false;
            }
        }
    }
}
