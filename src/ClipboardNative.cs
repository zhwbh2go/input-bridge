using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace InputBridge
{
    internal static class ClipboardNative
    {
        private const uint CF_BITMAP = 2;
        private const uint CF_DIB = 8;
        private const uint CF_UNICODETEXT = 13;
        private const uint CF_DIBV5 = 17;
        private const uint CF_HDROP = 15;
        private const uint GMEM_MOVEABLE = 0x0002;

        [StructLayout(LayoutKind.Sequential)]
        private struct DROPFILES
        {
            public uint pFiles;
            public int ptX;
            public int ptY;
            public int fNC;
            public int fWide;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool EmptyClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetClipboardData(uint uFormat);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

        [DllImport("user32.dll")]
        private static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint RegisterClipboardFormat(string lpszFormat);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint DragQueryFileW(IntPtr hDrop, uint iFile, StringBuilder lpszFile, uint cch);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern UIntPtr GlobalSize(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GlobalFree(IntPtr hMem);

        private static readonly uint CF_PNG = RegisterClipboardFormat("PNG");

        private static bool OpenWithRetry()
        {
            for (int i = 0; i < 8; i++)
            {
                if (OpenClipboard(IntPtr.Zero))
                {
                    return true;
                }
                Thread.Sleep(15);
            }
            return false;
        }

        public static string GetText()
        {
            if (!OpenWithRetry())
            {
                return null;
            }
            try
            {
                if (!IsClipboardFormatAvailable(CF_UNICODETEXT))
                {
                    return null;
                }
                IntPtr h = GetClipboardData(CF_UNICODETEXT);
                if (h == IntPtr.Zero)
                {
                    return null;
                }
                IntPtr p = GlobalLock(h);
                if (p == IntPtr.Zero)
                {
                    return null;
                }
                try
                {
                    return Marshal.PtrToStringUni(p);
                }
                finally
                {
                    GlobalUnlock(h);
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                CloseClipboard();
            }
        }

        public static byte[] GetPng()
        {
            if (!OpenWithRetry())
            {
                return null;
            }
            try
            {
                if (CF_PNG != 0 && IsClipboardFormatAvailable(CF_PNG))
                {
                    try
                    {
                        byte[] data = ReadHGlobal(CF_PNG);
                        if (IsPng(data))
                        {
                            return data;
                        }
                    }
                    catch { }
                }
                if (IsClipboardFormatAvailable(CF_BITMAP))
                {
                    try
                    {
                        IntPtr hbmp = GetClipboardData(CF_BITMAP);
                        if (hbmp != IntPtr.Zero)
                        {
                            using (Image img = Image.FromHbitmap(hbmp))
                            using (MemoryStream ms = new MemoryStream())
                            {
                                img.Save(ms, ImageFormat.Png);
                                return ms.ToArray();
                            }
                        }
                    }
                    catch { }
                }
                byte[] dib = null;
                try
                {
                    if (IsClipboardFormatAvailable(CF_DIB))
                    {
                        dib = ReadHGlobal(CF_DIB);
                    }
                    if (dib == null && IsClipboardFormatAvailable(CF_DIBV5))
                    {
                        dib = ReadHGlobal(CF_DIBV5);
                    }
                }
                catch { }
                if (dib != null)
                {
                    try
                    {
                        byte[] png = DibToPng(dib);
                        if (png != null)
                        {
                            return png;
                        }
                    }
                    catch { }
                }
                return null;
            }
            finally
            {
                CloseClipboard();
            }
        }

        public static byte[] GetDib()
        {
            if (!OpenWithRetry())
            {
                return null;
            }
            try
            {
                if (IsClipboardFormatAvailable(CF_DIB))
                {
                    byte[] dib = ReadHGlobal(CF_DIB);
                    if (dib != null)
                    {
                        return dib;
                    }
                }
                if (IsClipboardFormatAvailable(CF_DIBV5))
                {
                    return ReadHGlobal(CF_DIBV5);
                }
                return null;
            }
            catch
            {
                return null;
            }
            finally
            {
                CloseClipboard();
            }
        }

        public static string[] GetFiles()
        {
            if (!OpenWithRetry())
            {
                return null;
            }
            try
            {
                if (!IsClipboardFormatAvailable(CF_HDROP))
                {
                    return null;
                }
                IntPtr hDrop = GetClipboardData(CF_HDROP);
                if (hDrop == IntPtr.Zero)
                {
                    return null;
                }
                uint count = DragQueryFileW(hDrop, 0xFFFFFFFF, null, 0);
                if (count == 0)
                {
                    return new string[0];
                }
                List<string> files = new List<string>();
                for (uint i = 0; i < count && files.Count < 200; i++)
                {
                    uint len = DragQueryFileW(hDrop, i, null, 0);
                    if (len == 0)
                    {
                        continue;
                    }
                    StringBuilder sb = new StringBuilder((int)len + 1);
                    DragQueryFileW(hDrop, i, sb, (uint)sb.Capacity);
                    files.Add(sb.ToString());
                }
                return files.ToArray();
            }
            catch
            {
                return null;
            }
            finally
            {
                CloseClipboard();
            }
        }

        public static bool SetFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
            {
                return false;
            }
            List<byte> bytes = new List<byte>();
            DROPFILES header = new DROPFILES();
            header.pFiles = (uint)Marshal.SizeOf(typeof(DROPFILES));
            header.fWide = 1;
            byte[] headerBytes = new byte[Marshal.SizeOf(typeof(DROPFILES))];
            IntPtr hp = Marshal.AllocHGlobal(headerBytes.Length);
            try
            {
                Marshal.StructureToPtr(header, hp, false);
                Marshal.Copy(hp, headerBytes, 0, headerBytes.Length);
            }
            finally
            {
                Marshal.FreeHGlobal(hp);
            }
            bytes.AddRange(headerBytes);
            for (int i = 0; i < paths.Length; i++)
            {
                byte[] nameBytes = Encoding.Unicode.GetBytes(paths[i]);
                bytes.AddRange(nameBytes);
                bytes.Add(0);
                bytes.Add(0);
            }
            bytes.Add(0);
            bytes.Add(0);
            if (!OpenWithRetry())
            {
                return false;
            }
            try
            {
                EmptyClipboard();
                return SetHGlobal(CF_HDROP, bytes.ToArray());
            }
            finally
            {
                CloseClipboard();
            }
        }

        public static byte[] CreateBmpFile(byte[] dib)
        {
            if (dib == null || dib.Length < 40)
            {
                return null;
            }
            int headerSize = BitConverter.ToInt32(dib, 0);
            if (headerSize < 12 || headerSize > dib.Length)
            {
                return null;
            }
            int bitCount = BitConverter.ToInt16(dib, 14);
            int compression = BitConverter.ToInt32(dib, 16);
            int clrUsed = headerSize >= 40 ? BitConverter.ToInt32(dib, 32) : 0;
            int paletteEntries = 0;
            if (clrUsed != 0)
            {
                paletteEntries = clrUsed;
            }
            else if (bitCount <= 8)
            {
                paletteEntries = 1 << bitCount;
            }
            int paletteBytes = paletteEntries * (headerSize == 12 ? 3 : 4);
            int extraMasks = (compression == 3 && headerSize == 40) ? 12 : 0;
            int offBits = 14 + headerSize + paletteBytes + extraMasks;
            byte[] bmp = new byte[14 + dib.Length];
            bmp[0] = 0x42;
            bmp[1] = 0x4D;
            int fileSize = bmp.Length;
            bmp[2] = (byte)(fileSize & 0xFF);
            bmp[3] = (byte)((fileSize >> 8) & 0xFF);
            bmp[4] = (byte)((fileSize >> 16) & 0xFF);
            bmp[5] = (byte)((fileSize >> 24) & 0xFF);
            bmp[10] = (byte)(offBits & 0xFF);
            bmp[11] = (byte)((offBits >> 8) & 0xFF);
            bmp[12] = (byte)((offBits >> 16) & 0xFF);
            bmp[13] = (byte)((offBits >> 24) & 0xFF);
            Array.Copy(dib, 0, bmp, 14, dib.Length);
            return bmp;
        }

        private static byte[] DibToPng(byte[] dib)
        {
            byte[] bmp = CreateBmpFile(dib);
            if (bmp == null)
            {
                return null;
            }
            using (MemoryStream ms = new MemoryStream(bmp))
            using (Image img = Image.FromStream(ms))
            using (MemoryStream png = new MemoryStream())
            {
                img.Save(png, ImageFormat.Png);
                return png.ToArray();
            }
        }

        public static bool SetText(string text)
        {
            if (text == null)
            {
                return false;
            }
            byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
            if (!OpenWithRetry())
            {
                return false;
            }
            try
            {
                EmptyClipboard();
                return SetHGlobal(CF_UNICODETEXT, bytes);
            }
            finally
            {
                CloseClipboard();
            }
        }

        public static bool SetPng(byte[] png)
        {
            if (!IsPng(png))
            {
                return false;
            }
            byte[] dib;
            try
            {
                using (MemoryStream ms = new MemoryStream(png))
                using (Image img = Image.FromStream(ms))
                using (MemoryStream bmpStream = new MemoryStream())
                {
                    img.Save(bmpStream, ImageFormat.Bmp);
                    byte[] bmp = bmpStream.ToArray();
                    if (bmp.Length <= 14)
                    {
                        return false;
                    }
                    dib = new byte[bmp.Length - 14];
                    Array.Copy(bmp, 14, dib, 0, dib.Length);
                }
            }
            catch
            {
                return false;
            }

            if (!OpenWithRetry())
            {
                return false;
            }
            try
            {
                EmptyClipboard();
                bool ok = SetHGlobal(CF_DIB, dib);
                if (CF_PNG != 0)
                {
                    ok |= SetHGlobal(CF_PNG, png);
                }
                return ok;
            }
            finally
            {
                CloseClipboard();
            }
        }

        private static byte[] ReadHGlobal(uint format)
        {
            IntPtr h = GetClipboardData(format);
            if (h == IntPtr.Zero)
            {
                return null;
            }
            UIntPtr sizePtr = GlobalSize(h);
            ulong size = sizePtr.ToUInt64();
            if (size == 0 || size > 64UL * 1024UL * 1024UL)
            {
                return null;
            }
            IntPtr p = GlobalLock(h);
            if (p == IntPtr.Zero)
            {
                return null;
            }
            try
            {
                byte[] data = new byte[(int)size];
                Marshal.Copy(p, data, 0, data.Length);
                return data;
            }
            finally
            {
                GlobalUnlock(h);
            }
        }

        private static bool SetHGlobal(uint format, byte[] data)
        {
            IntPtr h = GlobalAlloc(GMEM_MOVEABLE, new UIntPtr((uint)data.Length));
            if (h == IntPtr.Zero)
            {
                return false;
            }
            IntPtr p = GlobalLock(h);
            if (p == IntPtr.Zero)
            {
                GlobalFree(h);
                return false;
            }
            Marshal.Copy(data, 0, p, data.Length);
            GlobalUnlock(h);
            if (SetClipboardData(format, h) == IntPtr.Zero)
            {
                GlobalFree(h);
                return false;
            }
            return true;
        }

        private static bool IsPng(byte[] data)
        {
            return data != null
                && data.Length > 8
                && data[0] == 0x89
                && data[1] == 0x50
                && data[2] == 0x4E
                && data[3] == 0x47;
        }
    }
}
