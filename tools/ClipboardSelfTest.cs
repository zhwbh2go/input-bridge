using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

internal static class ClipboardSelfTest
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--image")
        {
            InputBridge.ClipboardNative.SetPng(MakeTestPng());
            Console.WriteLine("set image: OK");
            return 0;
        }
        if (args.Length > 0 && args[0] == "--bigimage")
        {
            byte[] big = MakeBigPng();
            InputBridge.ClipboardNative.SetPng(big);
            Console.WriteLine("set big image: " + big.Length + " bytes");
            return 0;
        }
        if (args.Length > 0 && args[0] == "--getimage")
        {
            byte[] current = InputBridge.ClipboardNative.GetPng();
            if (current == null)
            {
                Console.WriteLine("image: none");
                return 1;
            }
            using (MemoryStream ms = new MemoryStream(current))
            using (Image img = Image.FromStream(ms))
            {
                Console.WriteLine("image: " + img.Width + "x" + img.Height + ", " + current.Length + " bytes");
            }
            return 0;
        }
        if (args.Length > 1 && args[0] == "--setfiles")
        {
            string[] files = Directory.GetFiles(args[1]);
            bool ok = InputBridge.ClipboardNative.SetFiles(files);
            Console.WriteLine("set files: " + (ok ? "OK" : "FAIL") + " (" + files.Length + ")");
            return ok ? 0 : 1;
        }
        if (args.Length > 0 && args[0] == "--getfiles")
        {
            string[] files = InputBridge.ClipboardNative.GetFiles();
            if (files == null || files.Length == 0)
            {
                Console.WriteLine("files: none");
                return 1;
            }
            for (int i = 0; i < files.Length; i++)
            {
                long length = File.Exists(files[i]) ? new FileInfo(files[i]).Length : -1;
                Console.WriteLine("file: " + files[i] + " (" + length + ")");
            }
            return 0;
        }

        int fail = 0;
        string oldText = InputBridge.ClipboardNative.GetText();

        string testText = "InputBridge 剪贴板测试 " + DateTime.Now.Ticks;
        if (!InputBridge.ClipboardNative.SetText(testText))
        {
            Console.WriteLine("FAIL set text");
            fail++;
        }
        string got = InputBridge.ClipboardNative.GetText();
        Console.WriteLine("text roundtrip: " + (got == testText ? "OK" : "FAIL"));
        if (got != testText)
        {
            fail++;
        }

        byte[] png = MakeTestPng();
        if (!InputBridge.ClipboardNative.SetPng(png))
        {
            Console.WriteLine("FAIL set png");
            fail++;
        }
        byte[] back = InputBridge.ClipboardNative.GetPng();
        if (back == null)
        {
            Console.WriteLine("FAIL get png: null");
            fail++;
        }
        else
        {
            using (MemoryStream ms = new MemoryStream(back))
            using (Image img = Image.FromStream(ms))
            {
                bool ok = img.Width == 40 && img.Height == 30;
                Console.WriteLine("image roundtrip: " + (ok ? "OK" : "FAIL") + " (" + img.Width + "x" + img.Height + ", " + back.Length + " bytes)");
                if (!ok)
                {
                    fail++;
                }
            }
        }

        byte[] dib = InputBridge.ClipboardNative.GetDib();
        if (dib == null)
        {
            Console.WriteLine("CF_DIB: missing");
            fail++;
        }
        else
        {
            try
            {
                byte[] bmpFile = InputBridge.ClipboardNative.CreateBmpFile(dib);
                using (MemoryStream ms = new MemoryStream(bmpFile))
                using (Bitmap decoded = new Bitmap(ms))
                {
                    Color c = decoded.GetPixel(20, 15);
                    bool ok = decoded.Width == 40 && decoded.Height == 30 && c.R == 30 && c.G == 120 && c.B == 200;
                    Console.WriteLine("CF_DIB decode: " + (ok ? "OK" : "FAIL") + " (" + decoded.Width + "x" + decoded.Height + ", " + c.R + "," + c.G + "," + c.B + ")");
                    if (!ok)
                    {
                        fail++;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("CF_DIB decode: FAIL " + ex.Message);
                fail++;
            }
        }

        if (oldText != null)
        {
            InputBridge.ClipboardNative.SetText(oldText);
        }
        return fail == 0 ? 0 : 1;
    }

    private static byte[] MakeTestPng()
    {
        using (Bitmap bmp = new Bitmap(40, 30))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(255, 30, 120, 200));
            }
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }
    }

    private static byte[] MakeBigPng()
    {
        using (Bitmap bmp = new Bitmap(1000, 700))
        {
            uint state = 123456789;
            for (int y = 0; y < 700; y++)
            {
                for (int x = 0; x < 1000; x++)
                {
                    state = state * 1664525u + 1013904223u;
                    int r = (int)((state >> 16) & 0xFF);
                    int g = (int)((state >> 8) & 0xFF);
                    int b = (int)(state & 0xFF);
                    bmp.SetPixel(x, y, Color.FromArgb(r, g, b));
                }
            }
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }
    }
}
