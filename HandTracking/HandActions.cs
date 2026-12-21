using System;
using System.Collections.Generic;
using System.IO;

namespace BonelabMobileVR.HandTracking
{
    public enum HandActionType
    {
        None,
        Hold,
        Tap,
        Recenter,
        ToggleGyro,
        Log
    }

    public class HandAction
    {
        public HandActionType Type;
        public string[] Keys = new string[0];  // combinacao, ex.: Shift+W
        public string Text = "";               // texto da acao Log
        public string Source = "";             // linha original (para o log)
    }

    /// <summary>
    /// Le o arquivo hand_gestures.cfg (gesto -> acao) e executa as acoes.
    ///
    /// Formato de cada linha:   Mao.Gesto[.Hold|.Double] = Acao
    ///   Mao:    Left, Right ou Any
    ///   Gesto:  Fist, OpenPalm, Point, Peace, ThumbsUp, ThumbsDown, Pinch, OkSign, Rock, Gun
    ///   Sem sufixo = enquanto o gesto estiver ativo;  .Hold = mantido por um tempo;  .Double = feito duas vezes
    ///   Acao:   Hold(Tecla)  segura enquanto o gesto durar
    ///           Tap(Tecla)   aperta e solta rapido
    ///           Recenter | ToggleGyro | Log(texto) | None
    ///   Tecla:  A-Z, 0-9, Space, Shift, Ctrl, Alt, Tab, Enter, Esc, Up/Down/Left/Right, F1-F12,
    ///           Mouse.Left, Mouse.Right, Mouse.Middle  (combine com +, ex.: Shift+W)
    /// </summary>
    public class HandActions
    {
        public const string DefaultText =
@"# Hand Tracking - gestos e acoes (Bonelab Mobile VR)
#
# Formato:  Mao.Gesto[.Hold|.Double] = Acao
#   Mao:    Left, Right ou Any
#   Gesto:  Fist, OpenPalm, Point, Peace, ThumbsUp, ThumbsDown, Pinch, OkSign, Rock, Gun
#   Sem sufixo: enquanto o gesto estiver ativo | .Hold: mantido por um tempo | .Double: feito 2 vezes seguidas
#   Acao:   Hold(Tecla) segura enquanto o gesto durar | Tap(Tecla) aperta e solta rapido
#           Recenter | ToggleGyro | Log(texto) | None
#   Tecla:  A-Z, 0-9, Space, Shift, Ctrl, Alt, Tab, Enter, Esc, Up/Down/Left/Right, F1-F12,
#           Mouse.Left, Mouse.Right, Mouse.Middle   (combine com +, ex.: Shift+W)
#
# ATENCAO: estes sao exemplos. Ajuste as teclas para os controles do SEU FlatPlayer.
# Apos editar, use 'Recarregar gestos' no BoneMenu (ou ligue o Hand Tracking de novo com F7).

# Atirar / gatilho: pinca da mao direita
Right.Pinch = Hold(Mouse.Left)

# Atirar tambem com dois joinhas seguidos
Right.ThumbsUp.Double = Tap(Mouse.Left)

# Agarrar: punho fechado da mao direita
Right.Fist = Hold(Mouse.Right)

# Andar para frente: indicador da mao esquerda
Left.Point = Hold(W)

# Pular: V (paz) da mao esquerda
Left.Peace = Hold(Space)

# Recentralizar a camera: palma aberta mantida por um tempo (qualquer mao)
Any.OpenPalm.Hold = Recenter

# Liga/desliga o giroscopio: sinal de rock com a mao esquerda mantido
Left.Rock.Hold = ToggleGyro
";

        private readonly Dictionary<string, List<HandAction>> _map = new Dictionary<string, List<HandAction>>();
        private readonly VirtualInput _input;
        private readonly List<KeyValuePair<double, string>> _pending = new List<KeyValuePair<double, string>>();

        public int Count;
        public string FilePath;

        public Action RecenterAction;
        public Action ToggleGyroAction;

        public HandActions(VirtualInput input)
        {
            _input = input;
        }

        public static string GetDefaultPath()
        {
            string dir;
            try { dir = MelonLoader.Utils.MelonEnvironment.UserDataDirectory; }
            catch (Exception) { dir = Path.Combine(Directory.GetCurrentDirectory(), "UserData"); }
            return Path.Combine(dir, "BonelabMobileVR", "hand_gestures.cfg");
        }

        /// <summary>Cria o arquivo padrao (se nao existir ou se force) e carrega.</summary>
        public void Load(bool recreateDefault)
        {
            FilePath = GetDefaultPath();
            _map.Clear();
            Count = 0;

            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                if (recreateDefault || !File.Exists(FilePath))
                {
                    File.WriteAllText(FilePath, DefaultText);
                    HandLog.Info("Arquivo de gestos criado: " + FilePath);
                }

                string[] lines = File.ReadAllLines(FilePath);
                for (int i = 0; i < lines.Length; i++) ParseLine(lines[i], i + 1);
            }
            catch (Exception e)
            {
                HandLog.Error("Nao consegui ler o arquivo de gestos (" + FilePath + "): " + e.Message);
            }

            HandLog.Info("Gestos carregados: " + Count + " regra(s) de " + FilePath);
        }

        private void ParseLine(string raw, int lineNo)
        {
            string line = raw;
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line.Substring(0, hash);
            line = line.Trim();
            if (line.Length == 0) return;

            int eq = line.IndexOf('=');
            if (eq < 0) { HandLog.Warn("gestos linha " + lineNo + ": falta o '=' -> " + raw.Trim()); return; }

            string left = line.Substring(0, eq).Trim();
            string right = line.Substring(eq + 1).Trim();

            string[] parts = left.Split('.');
            if (parts.Length < 2 || parts.Length > 3) { HandLog.Warn("gestos linha " + lineNo + ": use Mao.Gesto[.Hold|.Double] -> " + left); return; }

            string handName = parts[0].Trim();
            Gesture gesture;
            if (!Enum.TryParse(parts[1].Trim(), true, out gesture) || gesture == Gesture.None)
            {
                HandLog.Warn("gestos linha " + lineNo + ": gesto desconhecido '" + parts[1] + "'");
                return;
            }

            GestureEventKind kind = GestureEventKind.Down;
            if (parts.Length == 3)
            {
                string k = parts[2].Trim();
                if (k.Equals("Hold", StringComparison.OrdinalIgnoreCase)) kind = GestureEventKind.Hold;
                else if (k.Equals("Double", StringComparison.OrdinalIgnoreCase)) kind = GestureEventKind.Double;
                else { HandLog.Warn("gestos linha " + lineNo + ": sufixo desconhecido '" + k + "' (use Hold ou Double)"); return; }
            }

            int[] hands;
            if (handName.Equals("Left", StringComparison.OrdinalIgnoreCase)) hands = new int[] { 0 };
            else if (handName.Equals("Right", StringComparison.OrdinalIgnoreCase)) hands = new int[] { 1 };
            else if (handName.Equals("Any", StringComparison.OrdinalIgnoreCase)) hands = new int[] { 0, 1 };
            else { HandLog.Warn("gestos linha " + lineNo + ": mao desconhecida '" + handName + "' (use Left, Right ou Any)"); return; }

            HandAction action = ParseAction(right, lineNo);
            if (action == null) return;
            action.Source = line;

            for (int i = 0; i < hands.Length; i++)
            {
                string key = Key(hands[i], gesture, kind);
                List<HandAction> list;
                if (!_map.TryGetValue(key, out list))
                {
                    list = new List<HandAction>();
                    _map[key] = list;
                }
                list.Add(action);
            }
            Count++;
        }

        private HandAction ParseAction(string text, int lineNo)
        {
            HandAction a = new HandAction();
            string t = text.Trim();

            if (t.Equals("None", StringComparison.OrdinalIgnoreCase)) { a.Type = HandActionType.None; return a; }
            if (t.Equals("Recenter", StringComparison.OrdinalIgnoreCase)) { a.Type = HandActionType.Recenter; return a; }
            if (t.Equals("ToggleGyro", StringComparison.OrdinalIgnoreCase)) { a.Type = HandActionType.ToggleGyro; return a; }

            int open = t.IndexOf('(');
            int close = t.LastIndexOf(')');
            if (open < 0 || close < open) { HandLog.Warn("gestos linha " + lineNo + ": acao invalida '" + t + "'"); return null; }

            string name = t.Substring(0, open).Trim();
            string arg = t.Substring(open + 1, close - open - 1).Trim();

            if (name.Equals("Log", StringComparison.OrdinalIgnoreCase)) { a.Type = HandActionType.Log; a.Text = arg; return a; }

            if (name.Equals("Hold", StringComparison.OrdinalIgnoreCase)) a.Type = HandActionType.Hold;
            else if (name.Equals("Tap", StringComparison.OrdinalIgnoreCase)) a.Type = HandActionType.Tap;
            else { HandLog.Warn("gestos linha " + lineNo + ": acao desconhecida '" + name + "'"); return null; }

            string[] keys = arg.Split('+');
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = keys[i].Trim();
                if (!VirtualInput.IsKnown(keys[i]))
                {
                    HandLog.Warn("gestos linha " + lineNo + ": tecla desconhecida '" + keys[i] + "'");
                    return null;
                }
            }
            a.Keys = keys;
            return a;
        }

        private static string Key(int hand, Gesture g, GestureEventKind k)
        {
            return hand + "|" + (int)g + "|" + (int)k;
        }

        public static string HandName(int hand)
        {
            return hand == 0 ? "Esquerda" : "Direita";
        }

        /// <summary>Executa as acoes ligadas a um evento de gesto.</summary>
        public void Execute(GestureEvent e, double now)
        {
            // Up = soltar o que o Down segurou (acoes Hold)
            GestureEventKind lookup = e.Kind == GestureEventKind.Up ? GestureEventKind.Down : e.Kind;

            List<HandAction> list;
            if (!_map.TryGetValue(Key(e.Hand, e.Gesture, lookup), out list))
            {
                HandLog.Detail("gesto " + HandName(e.Hand) + "/" + e.Gesture + " " + e.Kind + ": sem acao ligada");
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                HandAction a = list[i];

                if (e.Kind == GestureEventKind.Up)
                {
                    if (a.Type == HandActionType.Hold)
                    {
                        for (int k = a.Keys.Length - 1; k >= 0; k--) _input.Release(a.Keys[k]);
                        HandLog.Detail("ACAO " + HandName(e.Hand) + "/" + e.Gesture + " Up -> solta " + string.Join("+", a.Keys));
                    }
                    continue;
                }

                switch (a.Type)
                {
                    case HandActionType.Hold:
                        if (e.Kind == GestureEventKind.Down)
                        {
                            bool ok = PressAll(a.Keys);
                            HandLog.Detail("ACAO " + HandName(e.Hand) + "/" + e.Gesture + " Down -> segura " + string.Join("+", a.Keys) + (ok ? "" : "  (NAO enviado: jogo sem foco?)"));
                        }
                        else
                        {
                            Pulse(a.Keys, now, e);
                        }
                        break;

                    case HandActionType.Tap:
                        Pulse(a.Keys, now, e);
                        break;

                    case HandActionType.Recenter:
                        HandLog.Detail("ACAO " + HandName(e.Hand) + "/" + e.Gesture + " " + e.Kind + " -> Recentralizar");
                        if (RecenterAction != null) RecenterAction();
                        break;

                    case HandActionType.ToggleGyro:
                        HandLog.Detail("ACAO " + HandName(e.Hand) + "/" + e.Gesture + " " + e.Kind + " -> Giroscopio liga/desliga");
                        if (ToggleGyroAction != null) ToggleGyroAction();
                        break;

                    case HandActionType.Log:
                        HandLog.Info("Gesto " + HandName(e.Hand) + "/" + e.Gesture + " " + e.Kind + ": " + a.Text);
                        break;
                }
            }
        }

        private bool PressAll(string[] keys)
        {
            bool ok = true;
            for (int k = 0; k < keys.Length; k++) ok &= _input.Press(keys[k]);
            return ok;
        }

        private void Pulse(string[] keys, double now, GestureEvent e)
        {
            bool ok = PressAll(keys);
            for (int k = 0; k < keys.Length; k++) _pending.Add(new KeyValuePair<double, string>(now + 0.06, keys[k]));
            HandLog.Detail("ACAO " + HandName(e.Hand) + "/" + e.Gesture + " " + e.Kind + " -> toque " + string.Join("+", keys) + (ok ? "" : "  (NAO enviado: jogo sem foco?)"));
        }

        /// <summary>Solta os toques rapidos (Tap) quando o tempo deles acaba.</summary>
        public void Tick(double now)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (now >= _pending[i].Key)
                {
                    _input.Release(_pending[i].Value);
                    _pending.RemoveAt(i);
                }
            }
        }

        public void ReleaseAll()
        {
            _pending.Clear();
            _input.ReleaseAll();
        }
    }
}
