using System;

namespace BonelabMobileVR
{
    /// <summary>Protocolo UVR1: cabecalho de 60 bytes, little-endian.</summary>
    internal static class Uvr1
    {
        public const int Header = 60;

        public static bool Is(byte[] d, int length)
        {
            return length >= Header && d[0] == (byte)'U' && d[1] == (byte)'V' && d[2] == (byte)'R' && d[3] == (byte)'1' && d[4] == 1;
        }

        /// <summary>Converte um pacote de maos UVR1 para o BMH1 que o mod ja entende.</summary>
        public static byte[] HandsToBmh1(byte[] d, int length)
        {
            if (d[5] != 2 || length < Header + 4) return null;
            int count = d[Header];
            if (count > 2 || length < Header + 4 + 256 * count) return null;
            byte[] r = new byte[20 + 256 * count];
            r[0] = (byte)'B'; r[1] = (byte)'M'; r[2] = (byte)'H'; r[3] = (byte)'1';
            Array.Copy(d, 8, r, 4, 4);                // sequencia
            Array.Copy(d, 16, r, 8, 8);               // tempo
            r[16] = (byte)count;
            Array.Copy(d, Header + 2, r, 18, 2);      // FOV
            Array.Copy(d, Header + 4, r, 20, 256 * count);
            return r;
        }
    }
}
