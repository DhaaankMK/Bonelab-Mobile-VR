using System;

namespace BonelabMobileVR.HandTracking
{
    public enum HandPointerMode
    {
        Desligado,
        Direita,
        Esquerda
    }

    public enum Gesture
    {
        None = 0,
        Fist,
        OpenPalm,
        Point,
        Peace,
        ThumbsUp,
        ThumbsDown,
        Pinch,
        OkSign,
        Rock,
        Gun
    }

    public enum GestureEventKind
    {
        Down,    // o gesto ficou ativo (estavel)
        Up,      // o gesto terminou
        Hold,    // o gesto foi mantido por HoldMs (dispara uma vez)
        Double   // o gesto foi feito duas vezes seguidas dentro de DoubleMs
    }

    /// <summary>Uma mao dentro de um pacote: 21 pontos (x,y,z) no padrao MediaPipe.</summary>
    public class HandObservation
    {
        public int Hand;      // 0 = esquerda, 1 = direita (como o app informou)
        public float Score;   // 0..1
        public readonly float[] Lm = new float[63];
    }

    public class HandPacket
    {
        public uint Seq;
        public double Arrival;
        public double Device;   // segundos do relogio do celular
        public int Count;
        public int Flags;
        public float FovDeg;
        public readonly HandObservation[] Hands = new HandObservation[2];
    }
}
