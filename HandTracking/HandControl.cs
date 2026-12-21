using System;
using System.Collections.Generic;
using System.Reflection;
using FlatPlayer;
using UnityEngine;

namespace BonelabMobileVR.HandTracking
{
    /// <summary>
    /// Hand Tracking: recebe os pontos das maos do celular, reconhece gestos e transforma em acoes
    /// (teclas/mouse virtuais). So existe quando ligado com F7: a porta UDP so e aberta nessa hora,
    /// e ao desligar tudo e solto e fechado.
    /// </summary>
    public class HandControl
    {
        public bool Active { get; private set; }

        private HandReceiver _rx;
        private readonly HandTracker _tracker = new HandTracker();
        private readonly GestureMachine[] _machines = new GestureMachine[] { new GestureMachine(0), new GestureMachine(1) };
        private VirtualInput _input;
        private HandActions _actions;

        private readonly HandPacket[] _buf = new HandPacket[32];
        private readonly List<GestureEvent> _events = new List<GestureEvent>();

        private bool _firstPacketLogged;
        private bool _discoveryLogged;
        private double _activatedAt;
        private double _nextSummary;
        private double _nextNoPacketWarn;
        private long _lastSummaryPackets;
        private double _lastSummaryClock;
        private long _lastInvalidReported;

        private bool _ptrValid;
        private float _ptrX, _ptrY, _accX, _accY;

        public string StatusText = "desligado";

        /// <summary>Mao suavizada (0 = esquerda, 1 = direita), ou null se desligado.</summary>
        public TrackedHand GetHand(int i)
        {
            return Active ? _tracker.Hands[i] : null;
        }

        public HandControl()
        {
            _tracker.OnPresenceChanged = OnPresence;
        }

        private void OnPresence(int hand, bool appeared)
        {
            HandLog.Info("Mao " + HandActions.HandName(hand) + (appeared ? " APARECEU" : " PERDIDA (sumiu da camera)"));
        }

        public bool SetActive(bool on)
        {
            if (on == Active) return true;
            return on ? Start() : Stop();
        }

        private bool Start()
        {
            HandLog.Verbose = ModSettings.HandLogVerbose.Value;
            HandLog.Info("==== Hand Tracking: LIGANDO (F7) ====");

            try
            {
                _input = new VirtualInput();
                _actions = new HandActions(_input);
                _actions.RecenterAction = Core.RecenterNow;
                _actions.ToggleGyroAction = Core.ToggleGyroNow;
                _actions.Load(false);
            }
            catch (Exception e)
            {
                HandLog.Error("Falha ao preparar as acoes: " + e);
                return false;
            }

            int port = ModSettings.HandPort.Value;
            _rx = new HandReceiver(port);
            string error;
            if (!_rx.Start(out error))
            {
                HandLog.Error("Nao consegui abrir a porta UDP " + port + " do Hand Tracking: " + error);
                _rx = null;
                return false;
            }

            _tracker.Reset();
            _machines[0] = new GestureMachine(0);
            _machines[1] = new GestureMachine(1);
            _events.Clear();
            _firstPacketLogged = false;
            _ptrValid = false;
            _activatedAt = UdpReceiver.Now();
            _nextSummary = _activatedAt + 1.0;
            _nextNoPacketWarn = _activatedAt + 4.0;
            _lastSummaryPackets = 0;
            _lastSummaryClock = _activatedAt;
            _lastInvalidReported = 0;

            Active = true;
            StatusText = "ligado, aguardando pacotes na porta " + port;

            HandLog.Info("Ouvindo a porta UDP " + port + " (formato BMH1: 21 pontos por mao). Gestos: " + _actions.Count + " regra(s).");
            HandLog.Info("Espelhar=" + ModSettings.HandMirror.Value + " TrocarMaos=" + ModSettings.HandSwap.Value
                + " Ponteiro=" + ModSettings.GetPointerMode() + " | ativar gesto " + ModSettings.HandStableMs.Value.ToString("F0")
                + " ms, manter " + ModSettings.HandHoldMs.Value.ToString("F0") + " ms, duplo " + ModSettings.HandDoubleMs.Value.ToString("F0") + " ms");
            HandLog.Info("O teclado fisico continua funcionando; desligue o Hand Tracking com F7 para voltar so ao teclado.");

            if (!_discoveryLogged)
            {
                _discoveryLogged = true;
                LogFlatPlayerMembers();
            }

            return true;
        }

        private bool Stop()
        {
            HandLog.Info("==== Hand Tracking: DESLIGANDO ====");

            try
            {
                // solta tudo que estiver apertado
                for (int h = 0; h < 2; h++) _machines[h].ForceRelease(_events);
                Dispatch(UdpReceiver.Now());
                if (_actions != null) _actions.ReleaseAll();
                if (_input != null) _input.ReleaseAll();
            }
            catch (Exception e)
            {
                HandLog.Warn("Erro ao soltar as teclas: " + e.Message);
            }

            if (_rx != null)
            {
                ReceiverStats st = _rx.GetStats(false);
                HandLog.Info("Resumo: " + st.Packets + " pacotes, " + st.Lost + " perdidos, " + st.OutOfOrder + " atrasados, "
                    + st.Invalid + " invalidos, " + st.Rejected + " rejeitados | maos apareceram " + _tracker.HandsAppeared
                    + "x e sumiram " + _tracker.HandsLost + "x");
                _rx.Stop();
                _rx = null;
            }

            Active = false;
            StatusText = "desligado";
            return true;
        }

        public void Shutdown()
        {
            if (Active) Stop();
        }

        public void ReloadGestures()
        {
            if (_actions == null) return;
            _actions.ReleaseAll();
            _actions.Load(false);
        }

        public void RecreateDefaultGestures()
        {
            if (_actions == null) _actions = new HandActions(_input ?? new VirtualInput());
            _actions.ReleaseAll();
            _actions.Load(true);
        }

        public void Tick()
        {
            if (!Active || _rx == null) return;

            double now = UdpReceiver.Now();

            try
            {
                // 1) pacotes novos -> maos suavizadas
                int n = _rx.Drain(_buf);
                if (n > 0)
                {
                    if (!_firstPacketLogged)
                    {
                        _firstPacketLogged = true;
                        HandPacket p0 = _buf[n - 1];
                        HandLog.Info("PRIMEIRO pacote recebido: seq " + p0.Seq + ", " + p0.Count + " mao(s), FOV da camera "
                            + p0.FovDeg.ToString("F0") + " graus, flags " + p0.Flags + ", atraso de chegada "
                            + ((now - p0.Arrival) * 1000.0).ToString("F1") + " ms");
                    }
                    _tracker.Process(_buf, n, ModSettings.HandMirror.Value, ModSettings.HandSwap.Value);
                }
                _tracker.CheckLost(now);

                // 2) gesto de cada mao -> eventos estaveis
                bool focused = _input != null && _input.CanSend;
                _events.Clear();
                for (int h = 0; h < 2; h++)
                {
                    TrackedHand t = _tracker.Hands[h];
                    Gesture raw = Gesture.None;
                    if (t.Present && t.Score >= 0.3f) raw = GestureRecognizer.Classify(t);

                    _machines[h].Update(now, raw,
                        ModSettings.HandStableMs.Value, ModSettings.HandReleaseMs.Value,
                        ModSettings.HandHoldMs.Value, ModSettings.HandDoubleMs.Value, _events);
                }

                // 3) eventos -> acoes
                Dispatch(now);
                _actions.Tick(now);

                // 4) ponteiro (opcional): move o mouse com o indicador
                UpdatePointer(focused);

                // 5) log periodico
                PeriodicLog(now);
            }
            catch (Exception e)
            {
                HandLog.Error("Erro no Hand Tracking (desligando para proteger o jogo): " + e);
                try { Stop(); } catch (Exception) { }
            }
        }

        private void Dispatch(double now)
        {
            for (int i = 0; i < _events.Count; i++)
            {
                GestureEvent e = _events[i];
                HandLog.Detail("GESTO " + HandActions.HandName(e.Hand) + ": " + e.Gesture + " " + e.Kind
                    + "  [" + GestureRecognizer.Describe(_tracker.Hands[e.Hand]) + "]");
                if (_actions != null) _actions.Execute(e, now);
            }
            _events.Clear();
        }

        private void UpdatePointer(bool focused)
        {
            HandPointerMode mode = ModSettings.GetPointerMode();
            if (mode == HandPointerMode.Desligado || _input == null) { _ptrValid = false; return; }

            int h = mode == HandPointerMode.Direita ? 1 : 0;
            TrackedHand t = _tracker.Hands[h];

            if (!focused || !t.Present || _machines[h].Active != Gesture.Point)
            {
                _ptrValid = false;
                return;
            }

            float x = t.Lm[8 * 3];       // ponta do indicador
            float y = t.Lm[8 * 3 + 1];

            if (_ptrValid)
            {
                float sens = Mathf.Clamp(ModSettings.HandPointerSens.Value, 0.1f, 5f);
                _accX += (x - _ptrX) * Screen.width * sens;
                _accY += (y - _ptrY) * Screen.width * sens;

                int ix = (int)_accX;
                int iy = (int)_accY;
                _accX -= ix;
                _accY -= iy;
                _input.MoveMouse(ix, iy);
            }

            _ptrX = x;
            _ptrY = y;
            _ptrValid = true;
        }

        private void PeriodicLog(double now)
        {
            if (now < _nextSummary) return;
            _nextSummary = now + 1.0;

            ReceiverStats st = _rx.GetStats(true);
            double span = now - _lastSummaryClock;
            double pps = span > 0.1 ? (st.Packets - _lastSummaryPackets) / span : 0.0;
            _lastSummaryPackets = st.Packets;
            _lastSummaryClock = now;

            TrackedHand l = _tracker.Hands[0];
            TrackedHand r = _tracker.Hands[1];
            StatusText = pps.ToString("F0") + " pacotes/s | E: " + (l.Present ? _machines[0].Active.ToString() : "-")
                + " | D: " + (r.Present ? _machines[1].Active.ToString() : "-");

            if (st.Packets == 0)
            {
                if (now >= _nextNoPacketWarn)
                {
                    _nextNoPacketWarn = now + 5.0;
                    HandLog.Warn("Nenhum pacote BMH1 recebido na porta " + _rx.Port + " ainda ("
                        + (now - _activatedAt).ToString("F0") + " s). O app do celular ja envia o Hand Tracking? "
                        + (st.Rejected > 0 ? "Chegaram " + st.Rejected + " pacote(s) em outro formato: " + _rx.LastProblem : ""));
                }
                return;
            }

            if (st.Invalid > _lastInvalidReported)
            {
                _lastInvalidReported = st.Invalid;
                HandLog.Warn("Pacotes invalidos: " + st.Invalid + " (ultimo problema: " + _rx.LastProblem + ")");
            }

            if (!HandLog.Verbose) return;

            HandLog.Detail("rede: " + pps.ToString("F0") + " pacotes/s | intervalo medio " + st.AvgGapMs.ToString("F1")
                + " ms, maior " + st.MaxGapMs.ToString("F0") + " ms | perdidos " + st.Lost + " | atrasados " + st.OutOfOrder
                + " | invalidos " + st.Invalid + " | teclas seguras " + (_input != null ? _input.PressedCount : 0)
                + " | jogo em foco: " + (_input != null && _input.CanSend));

            for (int h = 0; h < 2; h++)
            {
                TrackedHand t = _tracker.Hands[h];
                if (!t.Present) continue;
                HandLog.Detail("mao " + HandActions.HandName(h) + ": confianca " + t.Score.ToString("F2") + " | bruto " + t.Raw
                    + " | ativo " + _machines[h].Active + " (" + _machines[h].ActiveSeconds.ToString("F1") + " s) | "
                    + GestureRecognizer.Describe(t));
            }
        }

        /// <summary>Escreve no log o que o FlatPlayer expoe (para podermos ligar nos controles de verdade no futuro).</summary>
        private static void LogFlatPlayerMembers()
        {
            try
            {
                Type t = typeof(FlatBooter);
                BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
                HandLog.Detail("FlatPlayer: membros de " + t.FullName + " (para a integracao com controles):");

                HashSet<Type> mapTypes = new HashSet<Type>();
                int count = 0;

                foreach (FieldInfo fi in t.GetFields(f))
                {
                    if (count++ > 80) break;
                    HandLog.Detail("  campo " + (fi.IsStatic ? "static " : "") + fi.FieldType.Name + " " + fi.Name);
                    if (fi.FieldType.Name.IndexOf("Map", StringComparison.OrdinalIgnoreCase) >= 0
                        || fi.FieldType.Name.IndexOf("Controller", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapTypes.Add(fi.FieldType);
                }

                foreach (PropertyInfo pi in t.GetProperties(f))
                {
                    if (count++ > 120) break;
                    HandLog.Detail("  propriedade " + pi.PropertyType.Name + " " + pi.Name);
                    if (pi.PropertyType.Name.IndexOf("Map", StringComparison.OrdinalIgnoreCase) >= 0
                        || pi.PropertyType.Name.IndexOf("Controller", StringComparison.OrdinalIgnoreCase) >= 0)
                        mapTypes.Add(pi.PropertyType);
                }

                foreach (Type mt in mapTypes)
                {
                    HandLog.Detail("FlatPlayer: membros de " + mt.FullName + ":");
                    int c2 = 0;
                    foreach (FieldInfo fi in mt.GetFields(f))
                    {
                        if (c2++ > 40) break;
                        HandLog.Detail("  campo " + fi.FieldType.Name + " " + fi.Name);
                    }
                    foreach (PropertyInfo pi in mt.GetProperties(f))
                    {
                        if (c2++ > 60) break;
                        HandLog.Detail("  propriedade " + pi.PropertyType.Name + " " + pi.Name);
                    }
                }
            }
            catch (Exception e)
            {
                HandLog.Warn("Nao consegui listar os membros do FlatPlayer: " + e.Message);
            }
        }
    }
}
