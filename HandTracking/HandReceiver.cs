using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace BonelabMobileVR.HandTracking
{
    /// <summary>
    /// Recebe os pacotes de Hand Tracking (formato BMH1) do celular numa thread de fundo.
    /// So e criado e aberto quando o Hand Tracking e ligado (F7). NAO chama nada do Unity/Il2Cpp.
    ///
    /// Pacote BMH1 (little-endian):
    ///   0  4  "BMH1"
    ///   4  4  uint32  sequencia
    ///   8  8  int64   tempo do celular em microssegundos
    ///   16 1  byte    quantidade de maos (0 a 2)
    ///   17 1  byte    flags (bit0 = imagem ja espelhada pelo app)
    ///   18 2  uint16  FOV horizontal da camera em decimos de grau (ex.: 1200 = 120.0)
    ///   20 ...  por mao, 256 bytes:
    ///          byte lado (0 = esquerda, 1 = direita), byte confianca (0-100), 2 bytes reservados,
    ///          21 pontos x 3 floats (x, y, z): x direita 0..1, y baixo 0..1, z relativo (punho = 0)
    /// </summary>
    public class HandReceiver
    {
        private const int Capacity = 32;
        private const int HeaderSize = 20;
        private const int HandSize = 256;

        private readonly int _port;
        private readonly object _lock = new object();

        private Socket _socket;
        private Thread _thread;
        private volatile bool _running;

        private readonly HandPacket[] _ring = new HandPacket[Capacity];
        private int _head;
        private int _count;

        private long _packets;
        private long _rejected;
        private long _invalid;
        private long _lost;
        private long _outOfOrder;
        private int _lastRejectedLength;
        private string _lastProblem = "";
        private bool _hasSeq;
        private uint _lastSeq;
        private double _lastArrival;
        private double _avgGap;
        private double _maxGap;

        public HandReceiver(int port)
        {
            _port = port;
        }

        public int Port { get { return _port; } }

        public string LastProblem
        {
            get { lock (_lock) { return _lastProblem; } }
        }

        public ReceiverStats GetStats(bool resetWindow)
        {
            lock (_lock)
            {
                ReceiverStats s = new ReceiverStats();
                s.Packets = _packets;
                s.Rejected = _rejected;
                s.Invalid = _invalid;
                s.Lost = _lost;
                s.OutOfOrder = _outOfOrder;
                s.LastRejectedLength = _lastRejectedLength;
                s.Format = "BMH1";
                s.AvgGapMs = _avgGap * 1000.0;
                s.MaxGapMs = _maxGap * 1000.0;
                if (resetWindow) _maxGap = 0.0;
                return s;
            }
        }

        public bool Start(out string error)
        {
            error = null;
            if (_running) return true;

            lock (_lock)
            {
                _head = 0;
                _count = 0;
                _hasSeq = false;
                _lastArrival = 0.0;
                _avgGap = 0.0;
                _maxGap = 0.0;
            }

            try
            {
                Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.ReceiveBufferSize = 65536;
                socket.ReceiveTimeout = 250;
                socket.Bind(new IPEndPoint(IPAddress.Any, _port));
                _socket = socket;
            }
            catch (Exception e)
            {
                error = e.Message;
                try { if (_socket != null) _socket.Close(); } catch (Exception) { }
                _socket = null;
                return false;
            }

            _running = true;
            _thread = new Thread(ReceiveLoop);
            _thread.IsBackground = true;
            _thread.Name = "BonelabMobileVR-HandUDP";
            _thread.Start();
            return true;
        }

        public void Stop()
        {
            _running = false;
            try { if (_socket != null) _socket.Close(); } catch (Exception) { }
            try { if (_thread != null) _thread.Join(500); } catch (Exception) { }
            _socket = null;
            _thread = null;
        }

        /// <summary>Copia (e remove) os pacotes novos, do mais antigo para o mais novo.</summary>
        public int Drain(HandPacket[] dest)
        {
            lock (_lock)
            {
                int n = _count;
                if (n > dest.Length) n = dest.Length;
                int start = (_head - _count + Capacity * 2) % Capacity;
                start = (start + (_count - n)) % Capacity;
                for (int i = 0; i < n; i++) dest[i] = _ring[(start + i) % Capacity];
                _count = 0;
                return n;
            }
        }

        private void ReceiveLoop()
        {
            byte[] buf = new byte[2048];
            EndPoint remote = new IPEndPoint(IPAddress.Any, 0);

            while (_running)
            {
                try
                {
                    int n = _socket.ReceiveFrom(buf, ref remote);
                    Handle(buf, n, UdpReceiver.Now());
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException e)
                {
                    if (!_running) break;
                    if (e.SocketErrorCode == SocketError.TimedOut || e.SocketErrorCode == SocketError.ConnectionReset) continue;
                    Thread.Sleep(5);
                }
                catch (Exception)
                {
                    if (!_running) break;
                    Thread.Sleep(5);
                }
            }
        }

        private void Reject(int length, string why)
        {
            lock (_lock)
            {
                _rejected++;
                _lastRejectedLength = length;
                _lastProblem = why + " (" + length + " bytes)";
            }
        }

        private void Invalid(string why)
        {
            lock (_lock)
            {
                _invalid++;
                _lastProblem = why;
            }
        }

        private void Handle(byte[] d, int length, double arrival)
        {
            if (Uvr1.Is(d, length))
            {
                byte[] old = Uvr1.HandsToBmh1(d, length);
                if (old == null) { Reject(length, "pacote UVR1 de maos invalido"); return; }
                d = old;
                length = old.Length;
            }
            if (length < HeaderSize) { Reject(length, "pacote menor que o cabecalho"); return; }
            if (d[0] != (byte)'B' || d[1] != (byte)'M' || d[2] != (byte)'H' || d[3] != (byte)'1') { Reject(length, "assinatura BMH1 ausente"); return; }

            uint seq = BitConverter.ToUInt32(d, 4);
            long micros = BitConverter.ToInt64(d, 8);
            int count = d[16];
            int flags = d[17];
            float fov = BitConverter.ToUInt16(d, 18) / 10f;

            if (count > 2) { Invalid("quantidade de maos invalida: " + count); return; }
            if (length < HeaderSize + HandSize * count) { Invalid("pacote curto para " + count + " mao(s)"); return; }

            HandPacket p = new HandPacket();
            p.Seq = seq;
            p.Arrival = arrival;
            p.Device = micros / 1000000.0;
            p.Count = count;
            p.Flags = flags;
            p.FovDeg = fov;

            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + HandSize * i;
                HandObservation o = new HandObservation();
                o.Hand = d[off] == 0 ? 0 : 1;
                o.Score = Math.Min(100, (int)d[off + 1]) / 100f;

                for (int k = 0; k < 63; k++)
                {
                    float v = BitConverter.ToSingle(d, off + 4 + k * 4);
                    if (float.IsNaN(v) || float.IsInfinity(v) || Math.Abs(v) > 8f)
                    {
                        Invalid("ponto invalido na mao " + i + " (indice " + k + ")");
                        return;
                    }
                    o.Lm[k] = v;
                }
                p.Hands[i] = o;
            }

            lock (_lock)
            {
                if (_hasSeq)
                {
                    int diff = (int)(seq - _lastSeq);
                    // App reiniciado ou pausa longa: sessao nova, aceita.
                    if (arrival - _lastArrival <= 0.5 && diff >= -500)
                    {
                        if (diff <= 0) { _outOfOrder++; return; }
                        if (diff > 1) _lost += diff - 1;
                    }
                }
                _hasSeq = true;
                _lastSeq = seq;

                _ring[_head] = p;
                _head = (_head + 1) % Capacity;
                if (_count < Capacity) _count++;

                if (_lastArrival > 0.0)
                {
                    double gap = arrival - _lastArrival;
                    if (gap < 1.0)
                    {
                        _avgGap = _avgGap <= 0.0 ? gap : _avgGap * 0.98 + gap * 0.02;
                        if (gap > _maxGap) _maxGap = gap;
                    }
                }
                _lastArrival = arrival;
                _packets++;
            }
        }
    }
}
