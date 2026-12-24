using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace InputBridge
{
    internal sealed class FileClipItem
    {
        public string Name;
        public string Path;
        public long Size;
    }

    internal sealed class FileBlobItem
    {
        public string Name;
        public int Offset;
        public int Length;
    }

    internal static class FileTransfer
    {
        public const long MaxTotalBytes = 48L * 1024 * 1024;
        public const int MaxFiles = 100;

        public static string TempRoot
        {
            get { return Path.Combine(Path.GetTempPath(), "InputBridge", "Files"); }
        }

        public static bool TryBuildItems(string[] paths, out List<FileClipItem> items, out string error)
        {
            items = new List<FileClipItem>();
            error = null;
            if (paths == null || paths.Length == 0)
            {
                error = "剪贴板中没有文件";
                return false;
            }
            long total = 0;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < paths.Length; i++)
            {
                try
                {
                    string path = paths[i];
                    if (!File.Exists(path))
                    {
                        continue;
                    }
                    string full = Path.GetFullPath(path);
                    if (!seen.Add(full))
                    {
                        continue;
                    }
                    if (items.Count >= MaxFiles)
                    {
                        error = "文件数量超过 " + MaxFiles + " 个";
                        return false;
                    }
                    FileInfo fi = new FileInfo(full);
                    total += fi.Length;
                    if (total > MaxTotalBytes)
                    {
                        error = "文件总大小超过 48 MB";
                        return false;
                    }
                    FileClipItem item = new FileClipItem();
                    item.Name = fi.Name;
                    item.Path = full;
                    item.Size = fi.Length;
                    items.Add(item);
                }
                catch { }
            }
            if (items.Count == 0)
            {
                error = "没有可同步的文件（暂不支持文件夹）";
                return false;
            }
            return true;
        }

        public static ulong HashItems(List<FileClipItem> items)
        {
            ulong h = 14695981039346656037UL;
            h = Mix(h, 3);
            h = Mix(h, (ulong)items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                byte[] name = Encoding.UTF8.GetBytes(items[i].Name);
                h = Mix(h, (ulong)name.Length);
                for (int j = 0; j < name.Length; j++)
                {
                    h ^= name[j];
                    h *= 1099511628211UL;
                }
                h = Mix(h, (ulong)items[i].Size);
            }
            return h;
        }

        public static ulong HashBlob(byte[] blob, out int count)
        {
            count = 0;
            if (blob == null || blob.Length < 10)
            {
                return 0;
            }
            try
            {
                int pos = 8;
                count = BlobU16(blob, ref pos);
                ulong h = 14695981039346656037UL;
                h = Mix(h, 3);
                h = Mix(h, (ulong)count);
                for (int i = 0; i < count; i++)
                {
                    int nameLen = BlobU16(blob, ref pos);
                    if (nameLen < 0 || pos + nameLen + 4 > blob.Length)
                    {
                        return 0;
                    }
                    h = Mix(h, (ulong)nameLen);
                    for (int j = 0; j < nameLen; j++)
                    {
                        h ^= blob[pos + j];
                        h *= 1099511628211UL;
                    }
                    pos += nameLen;
                    uint size = BlobU32(blob, ref pos);
                    h = Mix(h, size);
                    if (pos + (long)size > blob.Length)
                    {
                        return 0;
                    }
                    pos += (int)size;
                }
                return h;
            }
            catch
            {
                return 0;
            }
        }

        public static byte[] BuildMeta(List<FileClipItem> items, ulong seq)
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                WriteU64(w, seq);
                w.Write((ushort)items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    byte[] name = Encoding.UTF8.GetBytes(items[i].Name);
                    w.Write((ushort)name.Length);
                    w.Write(name);
                    w.Write((uint)items[i].Size);
                }
                return ms.ToArray();
            }
        }

        public static byte[] BuildBlob(List<FileClipItem> items, ulong seq, out string error)
        {
            error = null;
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                WriteU64(w, seq);
                w.Write((ushort)items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    byte[] content;
                    try
                    {
                        content = File.ReadAllBytes(items[i].Path);
                    }
                    catch
                    {
                        error = "读取文件失败：" + items[i].Name;
                        return null;
                    }
                    if (content.Length > MaxTotalBytes)
                    {
                        error = "文件过大：" + items[i].Name;
                        return null;
                    }
                    byte[] name = Encoding.UTF8.GetBytes(items[i].Name);
                    w.Write((ushort)name.Length);
                    w.Write(name);
                    w.Write((uint)content.Length);
                    w.Write(content);
                    if (ms.Length > MaxTotalBytes + 1024 * 1024)
                    {
                        error = "文件总大小超过限制";
                        return null;
                    }
                }
                return ms.ToArray();
            }
        }

        public static byte[] BuildBlobFromClipboard(ulong seq, out string error)
        {
            error = null;
            string[] paths = ClipboardNative.GetFiles();
            List<FileClipItem> items;
            if (!TryBuildItems(paths, out items, out error))
            {
                return null;
            }
            return BuildBlob(items, seq, out error);
        }

        public static bool TryParseMeta(byte[] meta, out List<FileClipItem> items, out ulong seq)
        {
            items = null;
            seq = 0;
            if (meta == null || meta.Length < 10)
            {
                return false;
            }
            try
            {
                int pos = 0;
                seq = BlobU64(meta, ref pos);
                int count = BlobU16(meta, ref pos);
                if (count <= 0 || count > MaxFiles)
                {
                    return false;
                }
                List<FileClipItem> list = new List<FileClipItem>();
                long total = 0;
                for (int i = 0; i < count; i++)
                {
                    int nameLen = BlobU16(meta, ref pos);
                    if (nameLen <= 0 || pos + nameLen + 4 > meta.Length)
                    {
                        return false;
                    }
                    string name = Encoding.UTF8.GetString(meta, pos, nameLen);
                    pos += nameLen;
                    uint size = BlobU32(meta, ref pos);
                    total += size;
                    if (total > MaxTotalBytes)
                    {
                        return false;
                    }
                    FileClipItem item = new FileClipItem();
                    item.Name = name;
                    item.Size = size;
                    list.Add(item);
                }
                items = list;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryParseBlob(byte[] blob, out List<FileBlobItem> items, out ulong seq, out string error)
        {
            items = null;
            seq = 0;
            error = null;
            if (blob == null || blob.Length < 10)
            {
                error = "数据不完整";
                return false;
            }
            try
            {
                int pos = 0;
                seq = BlobU64(blob, ref pos);
                int count = BlobU16(blob, ref pos);
                if (count <= 0 || count > MaxFiles)
                {
                    error = "文件数量不合法";
                    return false;
                }
                long total = 0;
                List<FileBlobItem> list = new List<FileBlobItem>();
                for (int i = 0; i < count; i++)
                {
                    int nameLen = BlobU16(blob, ref pos);
                    if (nameLen <= 0 || pos + nameLen + 4 > blob.Length)
                    {
                        error = "文件头不完整";
                        return false;
                    }
                    string name = Encoding.UTF8.GetString(blob, pos, nameLen);
                    pos += nameLen;
                    uint size = BlobU32(blob, ref pos);
                    total += size;
                    if (total > MaxTotalBytes)
                    {
                        error = "文件总大小超过 48 MB";
                        return false;
                    }
                    if (pos + (long)size > blob.Length)
                    {
                        error = "文件数据不完整";
                        return false;
                    }
                    FileBlobItem item = new FileBlobItem();
                    item.Name = name;
                    item.Offset = pos;
                    item.Length = (int)size;
                    list.Add(item);
                    pos += (int)size;
                }
                items = list;
                return true;
            }
            catch
            {
                error = "解析文件数据失败";
                return false;
            }
        }

        public static bool ApplyBlob(byte[] blob, out int count, out string error)
        {
            count = 0;
            error = null;
            List<FileBlobItem> items;
            ulong seq;
            if (!TryParseBlob(blob, out items, out seq, out error))
            {
                return false;
            }
            try
            {
                string root = TempRoot;
                if (Directory.Exists(root))
                {
                    foreach (string old in Directory.GetDirectories(root))
                    {
                        try { Directory.Delete(old, true); } catch { }
                    }
                }
                string dir = Path.Combine(
                    root,
                    "clip_" + Environment.TickCount + "_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(dir);
                string[] paths = new string[items.Count];
                for (int i = 0; i < items.Count; i++)
                {
                    string sub = Path.Combine(dir, (i + 1).ToString());
                    Directory.CreateDirectory(sub);
                    string name = SanitizeFileName(items[i].Name);
                    string path = Path.Combine(sub, name);
                    using (FileStream fs = File.Create(path))
                    {
                        fs.Write(blob, items[i].Offset, items[i].Length);
                    }
                    paths[i] = path;
                }
                ClipboardNative.SetFiles(paths);
                count = items.Count;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "file";
            }
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j])
                    {
                        bad = true;
                        break;
                    }
                }
                sb.Append(bad ? '_' : c);
            }
            string result = sb.ToString().Trim();
            if (result.Length == 0 || result == "." || result == "..")
            {
                return "file";
            }
            if (result.Length > 200)
            {
                string ext = Path.GetExtension(result);
                if (ext.Length > 20)
                {
                    ext = "";
                }
                return result.Substring(0, 200 - ext.Length) + ext;
            }
            return result;
        }

        private static ulong Mix(ulong h, ulong value)
        {
            for (int i = 0; i < 8; i++)
            {
                h ^= (byte)((value >> (8 * i)) & 0xFF);
                h *= 1099511628211UL;
            }
            return h;
        }

        private static void WriteU64(BinaryWriter w, ulong value)
        {
            for (int i = 0; i < 8; i++)
            {
                w.Write((byte)((value >> (8 * i)) & 0xFF));
            }
        }

        private static ulong BlobU64(byte[] b, ref int pos)
        {
            ulong v = 0;
            for (int i = 0; i < 8; i++)
            {
                v |= ((ulong)b[pos + i]) << (8 * i);
            }
            pos += 8;
            return v;
        }

        private static int BlobU16(byte[] b, ref int pos)
        {
            int v = b[pos] | (b[pos + 1] << 8);
            pos += 2;
            return v;
        }

        private static uint BlobU32(byte[] b, ref int pos)
        {
            uint v = (uint)(b[pos] | (b[pos + 1] << 8) | (b[pos + 2] << 16) | (b[pos + 3] << 24));
            pos += 4;
            return v;
        }
    }
}
