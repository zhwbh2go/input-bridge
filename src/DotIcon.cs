using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace InputBridge
{
    internal static class DotIcon
    {
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateIcon(Color color, int size)
        {
            IntPtr h = CreateHIcon(color, size);
            try
            {
                return (Icon)Icon.FromHandle(h).Clone();
            }
            finally
            {
                DestroyIcon(h);
            }
        }

        public static IntPtr CreateHIcon(Color color, int size)
        {
            using (Bitmap bmp = new Bitmap(size, size))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.FillEllipse(brush, 1, 1, size - 2, size - 2);
                }
                return bmp.GetHicon();
            }
        }
    }
}
