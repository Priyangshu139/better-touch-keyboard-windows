using System;
using System.Runtime.InteropServices;
using static GhostBoard.NativeMethods;

namespace GhostBoard
{
    public static class KeyboardSimulator
    {
        /// <summary>
        /// Sends a key down event for a virtual key code.
        /// </summary>
        public static void SendKeyDown(byte vk)
        {
            SendKeyEvent(vk, isKeyUp: false);
        }

        /// <summary>
        /// Sends a key up event for a virtual key code.
        /// </summary>
        public static void SendKeyUp(byte vk)
        {
            SendKeyEvent(vk, isKeyUp: true);
        }

        /// <summary>
        /// Simulates a complete key press (down then up).
        /// </summary>
        public static void SendKeyPress(byte vk)
        {
            INPUT[] inputs = new INPUT[2];

            ushort scanCode = (ushort)MapVirtualKey(vk, 0);
            uint flags = IsExtendedKey(vk) ? KEYEVENTF_EXTENDEDKEY : 0;

            // Key Down
            inputs[0] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = scanCode,
                        dwFlags = flags,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            // Key Up
            inputs[1] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = scanCode,
                        dwFlags = flags | KEYEVENTF_KEYUP,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        /// <summary>
        /// Sends a single key event (down or up).
        /// </summary>
        private static void SendKeyEvent(byte vk, bool isKeyUp)
        {
            INPUT[] inputs = new INPUT[1];
            ushort scanCode = (ushort)MapVirtualKey(vk, 0);
            uint flags = IsExtendedKey(vk) ? KEYEVENTF_EXTENDEDKEY : 0;
            if (isKeyUp)
            {
                flags |= KEYEVENTF_KEYUP;
            }

            inputs[0] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = scanCode,
                        dwFlags = flags,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        /// <summary>
        /// Checks if a virtual key code requires the extended key flag.
        /// </summary>
        private static bool IsExtendedKey(byte vk)
        {
            // Extended keys include navigation, arrow keys, and some system keys
            switch (vk)
            {
                case 0x21: // VK_PRIOR (Page Up)
                case 0x22: // VK_NEXT (Page Down)
                case 0x23: // VK_END
                case 0x24: // VK_HOME
                case 0x25: // VK_LEFT
                case 0x26: // VK_UP
                case 0x27: // VK_RIGHT
                case 0x28: // VK_DOWN
                case 0x2D: // VK_INSERT
                case 0x2E: // VK_DELETE
                case 0x5B: // VK_LWIN (Left Windows)
                case 0x5C: // VK_RWIN (Right Windows)
                case 0x5D: // VK_APPS (Application/Menu key)
                case 0x6F: // VK_DIVIDE (Numpad /)
                case 0x90: // VK_NUMLOCK
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Simulates typing a string of Unicode characters using Win32 SendInput.
        /// </summary>
        public static void SendUnicodeString(string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            INPUT[] inputs = new INPUT[text.Length * 2];
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                // Key Down
                inputs[i * 2] = new INPUT
                {
                    type = INPUT_KEYBOARD,
                    U = new InputUnion
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = 0,
                            wScan = (ushort)c,
                            dwFlags = KEYEVENTF_UNICODE,
                            time = 0,
                            dwExtraInfo = IntPtr.Zero
                        }
                    }
                };

                // Key Up
                inputs[i * 2 + 1] = new INPUT
                {
                    type = INPUT_KEYBOARD,
                    U = new InputUnion
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = 0,
                            wScan = (ushort)c,
                            dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP,
                            time = 0,
                            dwExtraInfo = IntPtr.Zero
                        }
                    }
                };
            }

            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        /// <summary>
        /// Simulates pressing and releasing Ctrl + V.
        /// </summary>
        public static void SendCtrlV()
        {
            INPUT[] inputs = new INPUT[4];

            // Ctrl down
            inputs[0] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0x11, // VK_CONTROL
                        wScan = (ushort)MapVirtualKey(0x11, 0),
                        dwFlags = 0,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            // V down
            inputs[1] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0x56, // 'V'
                        wScan = (ushort)MapVirtualKey(0x56, 0),
                        dwFlags = 0,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            // V up
            inputs[2] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0x56, // 'V'
                        wScan = (ushort)MapVirtualKey(0x56, 0),
                        dwFlags = KEYEVENTF_KEYUP,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            // Ctrl up
            inputs[3] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0x11, // VK_CONTROL
                        wScan = (ushort)MapVirtualKey(0x11, 0),
                        dwFlags = KEYEVENTF_KEYUP,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };

            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }
    }
}
