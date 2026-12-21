using System;
using UnityEngine;

namespace BonelabMobileVR
{
    /// <summary>
    /// Filtro One Euro: suaviza bastante quando a cabeca esta parada (tira tremida) e quase nao suaviza quando
    /// ela se mexe rapido (sem atraso). Tambem estima a velocidade (graus/s) para a previsao.
    /// </summary>
    internal class OneEuroFilter
    {
        public float MinCutoff = 4f;
        public float Beta = 0.25f;
        public float DCutoff = 1f;
        public bool Bypass;

        private bool _init;
        private float _x;
        private float _dx;
        private float _prev;

        public float Value { get { return _x; } }
        public float Velocity { get { return _dx; } }

        public void Reset()
        {
            _init = false;
            _dx = 0f;
        }

        public float Filter(float v, float dt)
        {
            if (!_init)
            {
                _init = true;
                _x = v;
                _prev = v;
                _dx = 0f;
                return v;
            }

            float dxRaw = (v - _prev) / dt;
            _prev = v;

            float dCut = Bypass ? 10f : DCutoff;
            float aD = Alpha(dCut, dt);
            _dx = aD * dxRaw + (1f - aD) * _dx;

            if (Bypass)
            {
                _x = v;
                return _x;
            }

            float cutoff = MinCutoff + Beta * Math.Abs(_dx);
            float a = Alpha(cutoff, dt);
            _x = a * v + (1f - a) * _x;
            return _x;
        }

        private static float Alpha(float cutoff, float dt)
        {
            float tau = 1f / (2f * 3.14159265f * cutoff);
            return 1f / (1f + tau / dt);
        }
    }

    /// <summary>
    /// Pega as leituras do celular (thread de rede), filtra na taxa do sensor e entrega a pose pronta
    /// para o FRAME do jogo (interpolando/prevendo entre uma leitura e outra).
    /// Roda so na thread principal do Unity.
    /// </summary>
    public class HeadTracker
    {
        private readonly UdpReceiver _rx;
        private readonly TrackingSample[] _buf = new TrackingSample[128];

        private readonly OneEuroFilter _fy = new OneEuroFilter();
        private readonly OneEuroFilter _fp = new OneEuroFilter();
        private readonly OneEuroFilter _fr = new OneEuroFilter();

        private bool _hasSample;
        private double _lastSampleT;
        private double _dtAvg = 0.01;
        private bool _hasPrevArrival;
        private double _prevArrival;
        private bool _hasPrevDevice;
        private double _prevDevice;

        private bool _hasAngles;
        private float _lastRawYaw;
        private float _lastRawRoll;
        private float _yawUnwrapped;
        private float _rollUnwrapped;

        private float _yawOffset;
        private float _pitchOffset, _rollOffset;
        private float _curPitch, _curRoll;
        private bool _needsAutoCenter = true;
        private float _curYaw;
        private SmoothingLevel _appliedLevel = (SmoothingLevel)(-1);

        public float Yaw;     // graus, relativo ao ultimo recentralizar
        public float Pitch;   // graus
        public float Roll;    // graus, ja com a atenuacao perto do "polo" (olhar muito para cima/baixo)
        public bool HasSignal;

        public HeadTracker(UdpReceiver rx)
        {
            _rx = rx;
        }

        public void Recenter()
        {
            _yawOffset = _curYaw;
            _pitchOffset = _curPitch;
            _rollOffset = _curRoll;
            Yaw = 0f;
        }

        public void Tick()
        {
            ApplyLevel();

            int n = _rx.Drain(_buf);
            for (int i = 0; i < n; i++)
                ProcessSample(_buf[i]);

            if (!_hasSample)
            {
                HasSignal = false;
                return;
            }

            double now = UdpReceiver.Now();
            double since = now - _lastSampleT;
            HasSignal = since < 1.0;
            if (!HasSignal) return;

            // Tempo a "prever" para frente: o que passou desde a ultima leitura + previsao escolhida no menu
            float lead = since > 0.25 ? 0f : (float)Math.Min(since, 0.04);
            lead += Mathf.Clamp(ModSettings.PredictionMs.Value, 0f, 100f) * 0.001f;

            float yaw = _fy.Value + Mathf.Clamp(_fy.Velocity * lead, -20f, 20f);
            float pitch = _fp.Value + Mathf.Clamp(_fp.Velocity * lead, -20f, 20f);
            float roll = _fr.Value + Mathf.Clamp(_fr.Velocity * lead, -20f, 20f);

            // F8 zera tambem a inclinacao para cima/baixo e a lateral
            _curPitch = pitch;
            _curRoll = roll;
            float rawPitch = pitch;
            pitch = Mathf.Clamp(pitch - _pitchOffset, -89f, 89f);
            roll = Mathf.DeltaAngle(_rollOffset, roll);

            if (_needsAutoCenter)
            {
                _yawOffset = yaw;
                _needsAutoCenter = false;
            }

            _curYaw = yaw;
            Yaw = Mathf.DeltaAngle(_yawOffset, yaw);
            Pitch = pitch;

            // Perto de olhar reto para cima/baixo o roll fica instavel (gimbal): some aos poucos
            float ap = Math.Abs(rawPitch);
            float fade = ap <= 70f ? 1f : (ap >= 85f ? 0f : (85f - ap) / 15f);
            Roll = Mathf.Clamp(roll, -80f, 80f) * fade;
        }

        private void ProcessSample(TrackingSample s)
        {
            float yaw = s.Yaw;
            float pitch = s.Pitch;
            float roll = s.Roll;

            if (ModSettings.InvertYaw.Value) yaw = -yaw;
            if (ModSettings.InvertPitch.Value) pitch = -pitch;
            if (ModSettings.InvertRoll.Value) roll = -roll;

            // Intervalo entre leituras: usa o relogio do celular se vier (v2); senao a media do intervalo de chegada
            double dt = _dtAvg;
            bool gapReset = false;

            if (_hasPrevArrival)
            {
                double arrivalDt = s.ArrivalTime - _prevArrival;
                if (arrivalDt > 0.25) gapReset = true;

                if (!double.IsNaN(s.DeviceTime) && _hasPrevDevice)
                {
                    double devDt = s.DeviceTime - _prevDevice;
                    if (devDt > 0.0005 && devDt < 0.1) dt = devDt;
                }
                else if (arrivalDt > 0.002 && arrivalDt < 0.05)
                {
                    _dtAvg = _dtAvg * 0.98 + arrivalDt * 0.02;
                    dt = _dtAvg;
                }
            }

            _prevArrival = s.ArrivalTime;
            _hasPrevArrival = true;
            if (!double.IsNaN(s.DeviceTime))
            {
                _prevDevice = s.DeviceTime;
                _hasPrevDevice = true;
            }

            if (gapReset)
            {
                // sinal voltou depois de uma pausa: nao suaviza atravessando o buraco
                _fy.Reset();
                _fp.Reset();
                _fr.Reset();
                _hasAngles = false;
            }

            // yaw e roll "desembrulhados" (sem pulo de 180 para -180) para o filtro
            if (!_hasAngles)
            {
                _yawUnwrapped = yaw;
                _rollUnwrapped = roll;
                _hasAngles = true;
            }
            else
            {
                _yawUnwrapped += Mathf.DeltaAngle(_lastRawYaw, yaw);
                _rollUnwrapped += Mathf.DeltaAngle(_lastRawRoll, roll);
            }
            _lastRawYaw = yaw;
            _lastRawRoll = roll;

            float fdt = (float)Math.Max(0.002, Math.Min(0.05, dt));
            _fy.Filter(_yawUnwrapped, fdt);
            _fp.Filter(pitch, fdt);
            _fr.Filter(_rollUnwrapped, fdt);

            _lastSampleT = s.ArrivalTime;
            _hasSample = true;
        }

        private void ApplyLevel()
        {
            SmoothingLevel level = ModSettings.GetSmoothing();
            if (level == _appliedLevel) return;
            _appliedLevel = level;

            float minCutoff;
            float beta;
            bool bypass = false;

            switch (level)
            {
                case SmoothingLevel.Desligada: minCutoff = 100f; beta = 0f; bypass = true; break;
                case SmoothingLevel.Media: minCutoff = 2f; beta = 0.15f; break;
                case SmoothingLevel.Forte: minCutoff = 1f; beta = 0.08f; break;
                default: minCutoff = 4f; beta = 0.25f; break; // Leve
            }

            OneEuroFilter[] all = new OneEuroFilter[] { _fy, _fp, _fr };
            for (int i = 0; i < all.Length; i++)
            {
                all[i].MinCutoff = minCutoff;
                all[i].Beta = beta;
                all[i].Bypass = bypass;
            }
        }
    }
}
