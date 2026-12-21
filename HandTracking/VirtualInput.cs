using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace BonelabMobileVR.HandTracking
{
    /// <summary>
    /// Aperta teclas e botoes do mouse "de mentira" (SendInput do Windows), como se fossem do teclado/mouse.
    /// So envia quando a janela do Bonelab esta em foco (para nao digitar em outros programas) e sempre solta
    /// tudo ao desligar. Isso funciona com o FlatPlayer porque ele le o teclado/mouse normalmente.
    /// </summary>
    public class VirtualInput
    {
        private const uint InputMouse = 0;
        private const uint InputKeyboard = 1;
        private const uint KeyUp = 0x0002;
        private const uint KeyExtended = 0x0001;
        private const uint KeyScan = 0x0008;

        private const uint MouseMove = 0x0001;
        private const uint MouseLeftDown = 0x0002;
        private const uint MouseLeftUp = 0x0004;
        private const uint MouseRightDown = 0x0008;
        private const uint MouseRightUp = 0x0010;
        private const uint MouseMiddleDown = 0x0020;
        private const uint MouseMiddleUp = 0x0040;

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        private static readonly Dictionary<string, ushort> Keys = BuildKeys();
        private readonly HashSet<string> _down = new HashSet<string>();

        public long Sent;
        public long Failed;

        private static Dictionary<string, ushort> BuildKeys()
        {
            Dictionary<string, ushort> d = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);
            for (char c = 'A'; c <= 'Z'; c++) d[c.ToString()] = (ushort)c;
            for (char c = '0'; c <= '9'; c++) d[c.ToString()] = (ushort)c;
            for (int i = 1; i <= 12; i++) d["F" + i] = (ushort)(0x6F + i);
            d["Space"] = 0x20; d["Enter"] = 0x0D; d["Tab"] = 0x09; d["Esc"] = 0x1B; d["Escape"] = 0x1B; d["Backspace"] = 0x08;
            d["Shift"] = 0xA0; d["Ctrl"] = 0xA2; d["Control"] = 0xA2; d["Alt"] = 0xA4;
            d["Up"] = 0x26; d["Down"] = 0x28; d["Left"] = 0x25; d["Right"] = 0x27;
            return d;
        }

        public static bool IsMouse(string name)
        {
            return name.StartsWith("Mouse.", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsKnown(string name)
        {
            if (IsMouse(name))
            {
                string b = name.Substring(6);
                return b.Equals("Left", StringComparison.OrdinalIgnoreCase)
                    || b.Equals("Right", StringComparison.OrdinalIgnoreCase)
                    || b.Equals("Middle", StringComparison.OrdinalIgnoreCase);
            }
            return Keys.ContainsKey(name);
        }

        public bool CanSend
        {
            get
            {
                try { return Application.isFocused; }
                catch (Exception) { return false; }
            }
        }

        public int PressedCount { get { return _down.Count; } }

        /// <summary>Aperta (e segura) uma tecla ou botao. Retorna false se nao enviou.</summary>
        public bool Press(string name)
        {
            if (_down.Contains(name)) return true;
            if (!CanSend) return false;
            if (!Send(name, true)) return false;
            _down.Add(name);
            return true;
        }

        public void Release(string name)
        {
            if (!_down.Contains(name)) return;
            Send(name, false);
            _down.Remove(name);
        }

        public void ReleaseAll()
        {
            List<string> copy = new List<string>(_down);
            for (int i = 0; i < copy.Count; i++) Release(copy[i]);
            _down.Clear();
        }

        /// <summary>Move o mouse (relativo, em pixels).</summary>
        public void MoveMouse(int dx, int dy)
        {
            if ((dx == 0 && dy == 0) || !CanSend) return;

            INPUT[] inp = new INPUT[1];
            inp[0].type = InputMouse;
            inp[0].u.mi.dx = dx;
            inp[0].u.mi.dy = dy;
            inp[0].u.mi.dwFlags = MouseMove;
            Dispatch(inp);
        }

        private bool Send(string name, bool down)
        {
            INPUT[] inp = new INPUT[1];

            if (IsMouse(name))
            {
                string b = name.Substring(6);
                uint flag;
                if (b.Equals("Left", StringComparison.OrdinalIgnoreCase)) flag = down ? MouseLeftDown : MouseLeftUp;
                else if (b.Equals("Right", StringComparison.OrdinalIgnoreCase)) flag = down ? MouseRightDown : MouseRightUp;
                else if (b.Equals("Middle", StringComparison.OrdinalIgnoreCase)) flag = down ? MouseMiddleDown : MouseMiddleUp;
                else return false;

                inp[0].type = InputMouse;
                inp[0].u.mi.dwFlags = flag;
                return Dispatch(inp);
            }

            ushort vk;
            if (!Keys.TryGetValue(name, out vk)) return false;

            uint flags = KeyScan;
            if (vk >= 0x25 && vk <= 0x28) flags |= KeyExtended; // setas
            if (!down) flags |= KeyUp;

            inp[0].type = InputKeyboard;
            inp[0].u.ki.wVk = vk;
            inp[0].u.ki.wScan = (ushort)MapVirtualKey(vk, 0);
            inp[0].u.ki.dwFlags = flags;
            return Dispatch(inp);
        }

        private bool Dispatch(INPUT[] inp)
        {
            try
            {
                uint n = SendInput((uint)inp.Length, inp, Marshal.SizeOf(typeof(INPUT)));
                if (n == inp.Length) { Sent++; return true; }
                Failed++;
                return false;
            }
            catch (Exception)
            {
                Failed++;
                return false;
            }
        }
    }
}
