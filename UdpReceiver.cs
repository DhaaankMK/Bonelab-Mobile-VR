using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace BonelabMobileVR
{
    /// <summary>Uma leitura de orientacao ja convertida para graus.</summary>
    public struct TrackingSample
    {
        public float Yaw;
        public float Pitch;
        public float Roll;
        public double ArrivalTime;   // segundos (relogio Stopwatch) em que o pacote chegou
        public double DeviceTime;    // segundos do relogio do celular (v2); NaN se o formato nao tem
    }

    public struct ReceiverStats
    {
        public long Packets;
        public long Rejected;      // formato desconhecido
        public long Invalid;       // valores absurdos / NaN
        public long Lost;          // faltaram (so no formato v2, pela numeracao)
        public long OutOfOrder;    // chegaram atrasados/duplicados e foram descartados (v2)
        public int LastRejectedLength;
        public string Format;      // "OpenTrack (v1)" ou "BMV2 (quaternion)"
        public double AvgGapMs;    // intervalo medio entre pacotes
        public double MaxGapMs;    // maior intervalo desde a ultima leitura com reset
    }

    /// <summary>
    /// Recebe os pacotes UDP do celular em uma thread de fundo (NAO chama nada do Unity/Il2Cpp).
    ///
    /// Formatos aceitos:
    ///  - v1 (OpenTrack, 48 bytes): 6 doubles little-endian (X,Y,Z em cm, Yaw,Pitch,Roll em graus);
    ///  - v2 (BMV2, 36 bytes): "BMV2" + uint32 sequencia + int64 tempo do celular (microssegundos)
    ///    + 4 floats (qx,qy,qz,qw do TYPE_GAME_ROTATION_VECTOR) + 1 byte de flags (bit0 = paisagem invertida) + 3 bytes de reserva.
    ///
    /// Melhorias: buffer reaproveitado (sem alocar por pacote), fila com TODAS as leituras (o filtro roda na taxa
    /// do sensor, nao na do jogo), descarta pacotes velhos/duplicados, valida valores e mede perdas e jitter.
    /// </summary>
    public class UdpReceiver
    {
        private const int Capacity = 128;
        private const int V1Size = 48;
        private const int V2Size = 36;

        private readonly int _port;
        private readonly object _lock = new object();

        private Socket _socket;
        private Thread _thread;
        private volatile bool _running;

        private readonly TrackingSample[] _ring = new TrackingSample[Capacity];
        private int _head;   // proxima posicao de escrita
        private int _count;

        private long _packets;
        private long _rejected;
        private long _invalid;
        private long _lost;
        private long _outOfOrder;
        private int _lastRejectedLength;
        private string _format = "-";

        private bool _hasSeq;
        private uint _lastSeq;

        private double _lastArrival;
        private double _avgGap;
        private double _maxGap;

        public UdpReceiver(int port)
        {
            _port = port;
        }

        public int Port
        {
            get { return _port; }
        }

        /// <summary>Segundos desde o inicio, no mesmo relogio usado em TrackingSample.ArrivalTime.</summary>
        public static double Now()
        {
            return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        }

        public long PacketCount
        {
            get { lock (_lock) { return _packets; } }
        }

        public double SecondsSinceLastPacket
        {
            get
            {
                lock (_lock)
                {
                    if (_lastArrival <= 0.0) return double.PositiveInfinity;
                    return Now() - _lastArrival;
                }
            }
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
                s.Format = _format;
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

            try
            {
                Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.ReceiveBufferSize = 16384; // pequeno de proposito: pacote velho nao fica enfileirado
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
            _thread.Name = "BonelabMobileVR-UDP";
            try { _thread.Priority = ThreadPriority.AboveNormal; } catch (Exception) { }
            _thread.Start();
            return true;
        }

        public void Stop()
        {
            _running = false;

            try { if (_socket != null) _socket.Close(); }
            catch (Exception) { }

            try { if (_thread != null) _thread.Join(500); }
            catch (Exception) { }

            _socket = null;
            _thread = null;
        }

        /// <summary>Copia (e remove) todas as leituras novas, da mais antiga para a mais nova.</summary>
        public int Drain(TrackingSample[] dest)
        {
            lock (_lock)
            {
                int n = _count;
                if (n > dest.Length) n = dest.Length;

                int start = (_head - _count + Capacity * 2) % Capacity;
                // se dest for menor que a fila, descarta as mais antigas
                start = (start + (_count - n)) % Capacity;

                for (int i = 0; i < n; i++)
                    dest[i] = _ring[(start + i) % Capacity];

                _count = 0;
                return n;
            }
        }

        private void ReceiveLoop()
        {
            byte[] buf = new byte[512];
            EndPoint remote = new IPEndPoint(IPAddress.Any, 0);

            while (_running)
            {
                try
                {
                    int n = _socket.ReceiveFrom(buf, ref remote);
                    if (!HandleControl(buf, n, remote))
                        HandlePacket(buf, n, Now());
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException e)
                {
                    if (!_running) break;
                    // timeout (10060) e "connection reset" do ICMP no Windows (10054) sao normais em UDP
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

        // Pedido de recentralizar vindo do app (lido pelo Core na thread principal)
        private volatile bool _recenterRequested;
        public volatile bool HandsOn;

        public bool TakeRecenterRequest()
        {
            if (!_recenterRequested) return false;
            _recenterRequested = false;
            return true;
        }

        /// <summary>BMVD (busca/ping, responde BMVA) e BMVC (comando). Retorna true se o pacote era um deles.</summary>
        private bool HandleControl(byte[] d, int length, EndPoint remote)
        {
            if (Uvr1.Is(d, length)) { HandleUvr1(d, length, remote); return true; }
            if (length < 5 || d[0] != (byte)'B' || d[1] != (byte)'M' || d[2] != (byte)'V') return false;

            if (d[3] == (byte)'C')
            {
                if (d[4] == 1) _recenterRequested = true;
                return true;
            }

            if (d[3] != (byte)'D' || length < 16) return false;

            byte[] name = System.Text.Encoding.UTF8.GetBytes(Environment.MachineName);
            int n = Math.Min(name.Length, 64);
            byte[] r = new byte[22 + n];
            r[0] = (byte)'B'; r[1] = (byte)'M'; r[2] = (byte)'V'; r[3] = (byte)'A';
            Array.Copy(d, 4, r, 4, 12); // id + tempo ecoado
            BitConverter.GetBytes((ushort)_port).CopyTo(r, 16);
            BitConverter.GetBytes((ushort)HandPort).CopyTo(r, 18);
            r[20] = (byte)(HandsOn ? 1 : 0);
            r[21] = (byte)n;
            Array.Copy(name, 0, r, 22, n);
            _socket.SendTo(r, remote);
            return true;
        }

        public int HandPort = 4243;

        // Protocolo UVR1 (app DhaaankMK-VR): pose, comando e busca do PC.
        private void HandleUvr1(byte[] d, int length, EndPoint remote)
        {
            int type = d[5];
            if (type == 1 && length >= Uvr1.Header + 40)
            {
                byte[] v2 = new byte[V2Size];
                Array.Copy(d, 8, v2, 4, 4);                // sequencia
                Array.Copy(d, 16, v2, 8, 8);               // tempo do celular
                Array.Copy(d, Uvr1.Header, v2, 16, 16);    // quaternion
                v2[32] = (byte)(d[25] & 1);                // paisagem invertida
                HandleV2(v2, Now());
            }
            else if (type == 3 && length > Uvr1.Header)
            {
                if (d[Uvr1.Header] == 1) _recenterRequested = true;
            }
            else if (type == 4 && length >= Uvr1.Header)
            {
                byte[] name = System.Text.Encoding.UTF8.GetBytes(Environment.MachineName);
                int n = Math.Min(name.Length, 64);
                int h = Uvr1.Header;
                byte[] r = new byte[h + 6 + n];
                Array.Copy(d, 0, r, 0, 24);                // assinatura, sessao, id e tempo ecoados
                r[5] = 5;
                BitConverter.GetBytes((ushort)(6 + n)).CopyTo(r, 6);
                BitConverter.GetBytes((ushort)_port).CopyTo(r, h);
                BitConverter.GetBytes((ushort)HandPort).CopyTo(r, h + 2);
                r[h + 4] = (byte)(HandsOn ? 3 : 1);
                r[h + 5] = (byte)n;
                Array.Copy(name, 0, r, h + 6, n);
                _socket.SendTo(r, remote);
            }
        }

        private void HandlePacket(byte[] data, int length, double arrival)
        {
            if (length >= V2Size && data[0] == (byte)'B' && data[1] == (byte)'M' && data[2] == (byte)'V' && data[3] == (byte)'2')
            {
                HandleV2(data, arrival);
                return;
            }

            if (length >= V1Size)
            {
                HandleV1(data, arrival);
                return;
            }

            lock (_lock)
            {
                _rejected++;
                _lastRejectedLength = length;
            }
        }

        private void HandleV1(byte[] data, double arrival)
        {
            double yaw = BitConverter.ToDouble(data, 24);
            double pitch = BitConverter.ToDouble(data, 32);
            double roll = BitConverter.ToDouble(data, 40);

            if (!IsFinite(yaw) || !IsFinite(pitch) || !IsFinite(roll) ||
                Math.Abs(yaw) > 720.0 || Math.Abs(pitch) > 100.0 || Math.Abs(roll) > 720.0)
            {
                lock (_lock) { _invalid++; }
                return;
            }

            Push((float)yaw, (float)pitch, (float)roll, arrival, double.NaN, "OpenTrack (v1)");
        }

        private void HandleV2(byte[] data, double arrival)
        {
            uint seq = BitConverter.ToUInt32(data, 4);
            long micros = BitConverter.ToInt64(data, 8);
            double qx = BitConverter.ToSingle(data, 16);
            double qy = BitConverter.ToSingle(data, 20);
            double qz = BitConverter.ToSingle(data, 24);
            double qw = BitConverter.ToSingle(data, 28);
            bool flipped = (data[32] & 1) != 0;

            if (!IsFinite(qx) || !IsFinite(qy) || !IsFinite(qz) || !IsFinite(qw))
            {
                lock (_lock) { _invalid++; }
                return;
            }

            double norm = Math.Sqrt(qx * qx + qy * qy + qz * qz + qw * qw);
            if (norm < 0.5 || norm > 1.5)
            {
                lock (_lock) { _invalid++; }
                return;
            }
            qx /= norm; qy /= norm; qz /= norm; qw /= norm;

            lock (_lock)
            {
                if (_hasSeq)
                {
                    int diff = (int)(seq - _lastSeq);
                    // App reiniciado (a contagem volta a zero) ou pausa longa: sessao nova, aceita.
                    bool newSession = arrival - _lastArrival > 0.5 || diff < -500;
                    if (!newSession)
                    {
                        if (diff <= 0)
                        {
                            _outOfOrder++;
                            return; // velho ou repetido: descarta
                        }
                        if (diff > 1) _lost += diff - 1;
                    }
                }
                _hasSeq = true;
                _lastSeq = seq;
            }

            float yaw, pitch, roll;
            QuaternionToHead(qx, qy, qz, qw, flipped, out yaw, out pitch, out roll);
            Push(yaw, pitch, roll, arrival, micros / 1000000.0, "BMV2 (quaternion)");
        }

        /// <summary>
        /// Converte a orientacao do celular (mundo ENU: x leste, y norte, z cima) em yaw/pitch/roll da CABECA,
        /// na mesma ordem que o mod usa na camera (yaw * pitch * roll).
        /// Frente = -Z do aparelho; "cima" da cabeca = +X do aparelho (ou -X se a paisagem for invertida).
        /// </summary>
        private static void QuaternionToHead(double x, double y, double z, double w, bool flipped,
            out float yaw, out float pitch, out float roll)
        {
            // colunas da matriz de rotacao (eixos do aparelho no mundo)
            double r00 = 1.0 - 2.0 * (y * y + z * z);
            double r10 = 2.0 * (x * y + z * w);
            double r20 = 2.0 * (x * z - y * w);
            double r02 = 2.0 * (x * z + y * w);
            double r12 = 2.0 * (y * z - x * w);
            double r22 = 1.0 - 2.0 * (x * x + y * y);

            double fE = -r02, fN = -r12, fU = -r22;

            double s = flipped ? -1.0 : 1.0;
            double uE = s * r00, uN = s * r10, uU = s * r20;

            // "direita" da cabeca = frente x cima (sistema de mao direita); so a componente vertical importa
            double rightUp = fE * uN - fN * uE;

            double yawD = Math.Atan2(fE, fN) * 180.0 / Math.PI;
            double fuClamped = Math.Max(-1.0, Math.Min(1.0, fU));
            double pitchD = Math.Asin(fuClamped) * 180.0 / Math.PI;
            double rollD = Math.Atan2(-rightUp, uU) * 180.0 / Math.PI;

            yaw = (float)yawD;
            pitch = (float)pitchD;
            roll = (float)rollD;
        }

        private void Push(float yaw, float pitch, float roll, double arrival, double deviceTime, string format)
        {
            lock (_lock)
            {
                TrackingSample s = new TrackingSample();
                s.Yaw = yaw;
                s.Pitch = pitch;
                s.Roll = roll;
                s.ArrivalTime = arrival;
                s.DeviceTime = deviceTime;

                _ring[_head] = s;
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
                _format = format;
            }
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }
    }
}
