using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace InputBridge
{
    internal static class Bytes
    {
        public static ushort U16(byte[] b, int o)
        {
            return (ushort)(b[o] | (b[o + 1] << 8));
        }

        public static void PutU16(byte[] b, int o, ushort v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
        }

        public static uint U32(byte[] b, int o)
        {
            return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        }

        public static void PutU32(byte[] b, int o, uint v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
            b[o + 2] = (byte)((v >> 16) & 0xFF);
            b[o + 3] = (byte)((v >> 24) & 0xFF);
        }

        public static int I32(byte[] b, int o)
        {
            return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
        }

        public static void PutI32(byte[] b, int o, int v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
            b[o + 2] = (byte)((v >> 16) & 0xFF);
            b[o + 3] = (byte)((v >> 24) & 0xFF);
        }
    }

    internal static class Proto
    {
        public const int VERSION = 3;
        public const int PORT = 45321;

        public const byte T_HELLO = 0x01;
        public const byte T_AUTH = 0x02;
        public const byte T_AUTH_OK = 0x03;
        public const byte T_KEY = 0x10;
        public const byte T_MOUSE_ABS = 0x11;
        public const byte T_MOUSE_BTN = 0x12;
        public const byte T_WHEEL = 0x13;
        public const byte T_RELEASE_ALL = 0x14;
        public const byte T_CLIP_TEXT = 0x20;
        public const byte T_CLIP_IMAGE = 0x21;
        public const byte T_OSD = 0x22;
        public const byte T_CLIP_FILES_NOTIFY = 0x26;
        public const byte T_TOUCH_HOST = 0x27;
        public const byte T_MODE = 0x28;
        public const byte T_PING = 0x30;
        public const byte T_PONG = 0x31;
        public const byte T_STATS = 0x32;
        public const byte T_AGENT_LOG = 0x33;
        public const byte T_BYE = 0x40;
        public const byte T_FILE_PUSH = 0x50;
        public const byte T_FILE_PULL = 0x51;
        public const byte T_FILE_DATA = 0x52;
        public const byte T_FILE_RESULT = 0x53;

        public const int MAX_PAYLOAD = 64 * 1024 * 1024;

        public static void WriteFrame(Stream ns, byte type, byte[] payload)
        {
            if (payload == null)
            {
                payload = new byte[0];
            }
            byte[] head = new byte[5];
            head[0] = type;
            head[1] = (byte)(payload.Length & 0xFF);
            head[2] = (byte)((payload.Length >> 8) & 0xFF);
            head[3] = (byte)((payload.Length >> 16) & 0xFF);
            head[4] = (byte)((payload.Length >> 24) & 0xFF);
            ns.Write(head, 0, 5);
            if (payload.Length > 0)
            {
                ns.Write(payload, 0, payload.Length);
            }
            ns.Flush();
        }

        public static bool ReadFrame(Stream ns, out byte type, out byte[] payload)
        {
            type = 0;
            payload = null;
            byte[] head = new byte[5];
            if (!ReadExact(ns, head, 5))
            {
                return false;
            }
            type = head[0];
            int len = head[1] | (head[2] << 8) | (head[3] << 16) | (head[4] << 24);
            if (len < 0 || len > MAX_PAYLOAD)
            {
                return false;
            }
            payload = new byte[len];
            if (len > 0 && !ReadExact(ns, payload, len))
            {
                return false;
            }
            return true;
        }

        private static bool ReadExact(Stream ns, byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = ns.Read(buffer, read, count - read);
                if (n <= 0)
                {
                    return false;
                }
                read += n;
            }
            return true;
        }

        public static byte[] ComputeAuth(string key, byte[] nonce)
        {
            using (HMACSHA256 hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key)))
            {
                return hmac.ComputeHash(nonce);
            }
        }

        public static bool FixedEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }
    }
}
