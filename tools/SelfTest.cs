using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace InputBridge
{
    internal static class SelfTest
    {
        private static int failures;

        private static void Check(bool condition, string name)
        {
            Console.WriteLine((condition ? "PASS  " : "FAIL  ") + name);
            if (!condition)
            {
                failures++;
            }
        }

        private static int Main()
        {
            Check(Proto.VERSION == 3, "protocol version");
            Check(Proto.PORT == 45321, "default port");

            using (MemoryStream ms = new MemoryStream())
            {
                byte[] payload = Encoding.UTF8.GetBytes("hello-frame");
                Proto.WriteFrame(ms, Proto.T_KEY, payload);
                ms.Position = 0;
                byte type;
                byte[] back;
                bool ok = Proto.ReadFrame(ms, out type, out back);
                Check(ok && type == Proto.T_KEY && back.Length == payload.Length && back[0] == payload[0], "frame roundtrip");
            }

            using (MemoryStream ms = new MemoryStream())
            {
                byte[] big = new byte[2 * 1024 * 1024];
                big[0] = 0x11;
                big[big.Length - 1] = 0x22;
                Proto.WriteFrame(ms, Proto.T_FILE_DATA, big);
                ms.Position = 0;
                byte type;
                byte[] back;
                bool ok = Proto.ReadFrame(ms, out type, out back);
                Check(ok && type == Proto.T_FILE_DATA && back.Length == big.Length && back[0] == 0x11 && back[back.Length - 1] == 0x22, "2MB frame roundtrip");
            }

            byte[] nonce = new byte[16];
            for (int i = 0; i < nonce.Length; i++)
            {
                nonce[i] = (byte)i;
            }
            byte[] a = Proto.ComputeAuth("key-a", nonce);
            byte[] b = Proto.ComputeAuth("key-a", nonce);
            byte[] c = Proto.ComputeAuth("key-b", nonce);
            Check(Proto.FixedEquals(a, b) && !Proto.FixedEquals(a, c) && a.Length == 32, "hmac auth");

            string tmp = Path.Combine(Path.GetTempPath(), "ib-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            try
            {
                string f1 = Path.Combine(tmp, "a.txt");
                string f2 = Path.Combine(tmp, "b.bin");
                File.WriteAllText(f1, "hello", Encoding.UTF8);
                File.WriteAllBytes(f2, new byte[] { 1, 2, 3, 4, 5 });
                List<FileClipItem> items = new List<FileClipItem>();
                FileClipItem i1 = new FileClipItem();
                i1.Name = "a.txt";
                i1.Path = f1;
                i1.Size = new FileInfo(f1).Length;
                FileClipItem i2 = new FileClipItem();
                i2.Name = "b.bin";
                i2.Path = f2;
                i2.Size = new FileInfo(f2).Length;
                items.Add(i1);
                items.Add(i2);

                byte[] meta = FileTransfer.BuildMeta(items, 7);
                List<FileClipItem> parsed;
                ulong seq;
                Check(FileTransfer.TryParseMeta(meta, out parsed, out seq) && seq == 7 && parsed.Count == 2 && parsed[1].Name == "b.bin" && parsed[1].Size == 5, "file meta roundtrip");

                string err;
                byte[] blob = FileTransfer.BuildBlob(items, 7, out err);
                int count;
                ulong contentHash = FileTransfer.HashBlob(blob, out count);
                Check(blob != null && count == 2 && contentHash == FileTransfer.HashItems(items), "file blob hash");

                List<FileBlobItem> blobs;
                ulong bseq;
                Check(FileTransfer.TryParseBlob(blob, out blobs, out bseq, out err) && bseq == 7 && blobs.Count == 2 && blobs[1].Length == 5, "file blob parse");
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }

            HostConfig hc = new HostConfig();
            AgentConfig ac = new AgentConfig();
            Check(hc.Address == "" && hc.Port == 45321 && hc.Key == "", "neutral host defaults");
            Check(ac.AllowHost == "" && ac.Port == 45321 && ac.Key == "", "neutral agent defaults");
            Check(HostConfig.NewKey().Length == 24, "random key length");

            Console.WriteLine(failures == 0 ? "ALL PASS" : (failures + " FAILURE(S)"));
            return failures == 0 ? 0 : 1;
        }
    }
}
