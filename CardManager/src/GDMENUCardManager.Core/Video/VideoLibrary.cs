using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GDMENUCardManager.Core.Video
{
    public class OmvClipInfo
    {
        public int Width { get; set; }
        public int Frames { get; set; }
        public double Fps { get; set; }
        public int AudioRate { get; set; }
        public int AudioChannels { get; set; }
        public long FileSize { get; set; }
        public TimeSpan Duration => TimeSpan.FromSeconds(Fps > 0 ? Frames / Fps : 0);
    }

    /// <summary>
    /// Keeps one converted clip per game (SERIAL.OMV) in a folder outside
    /// menu_data, and packs them into VIDEO.DAT, the file openMenu reads.
    /// VIDEO.DAT layout (see docs/OMV_FORMAT.md): header sector "OMVP",
    /// index sectors with 32 byte entries sorted by serial, then the clips.
    /// </summary>
    public class VideoLibrary
    {
        private const int Sector = OmvEncoder.Sector;
        private const int EntrySize = 32;
        private const int IdLength = 16;

        public string Folder { get; }

        public VideoLibrary(string folder)
        {
            Folder = folder;
        }

        /// <summary>Same key openMenu uses: letters and digits, upper case</summary>
        public static string NormalizeId(string serial)
        {
            if (string.IsNullOrWhiteSpace(serial))
                return string.Empty;
            var id = new string(serial.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            return id.Length > IdLength - 1 ? id.Substring(0, IdLength - 1) : id;
        }

        public string ClipPath(string serial) => Path.Combine(Folder, NormalizeId(serial) + ".OMV");

        public bool HasVideo(string serial)
        {
            var id = NormalizeId(serial);
            return id.Length > 0 && File.Exists(ClipPath(id));
        }

        public OmvClipInfo GetInfo(string serial)
        {
            var path = ClipPath(serial);
            if (!File.Exists(path))
                return null;
            try
            {
                using var fs = File.OpenRead(path);
                var h = new byte[36];
                if (fs.Read(h, 0, h.Length) != h.Length || Encoding.ASCII.GetString(h, 0, 4) != "OMV1")
                    return null;
                ushort fpsNum = BitConverter.ToUInt16(h, 8), fpsDen = BitConverter.ToUInt16(h, 10);
                return new OmvClipInfo
                {
                    Width = BitConverter.ToUInt16(h, 4),
                    Fps = fpsDen > 0 ? (double)fpsNum / fpsDen : 0,
                    Frames = (int)BitConverter.ToUInt32(h, 12),
                    AudioRate = (int)BitConverter.ToUInt32(h, 16),
                    AudioChannels = BitConverter.ToUInt16(h, 20),
                    FileSize = fs.Length
                };
            }
            catch
            {
                return null;
            }
        }

        public IReadOnlyList<string> ListIds()
        {
            if (!Directory.Exists(Folder))
                return Array.Empty<string>();
            return Directory.GetFiles(Folder, "*.OMV")
                .Concat(Directory.GetFiles(Folder, "*.omv"))
                .Select(p => NormalizeId(Path.GetFileNameWithoutExtension(p)))
                .Where(id => id.Length > 0)
                .Distinct()
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToList();
        }

        public void Remove(string serial)
        {
            var path = ClipPath(serial);
            if (File.Exists(path))
                File.Delete(path);
        }

        /// <summary>Imports an already converted clip (e.g. from omv_tool.py)</summary>
        public void ImportClip(string serial, string omvPath)
        {
            using (var fs = File.OpenRead(omvPath))
            {
                var magic = new byte[4];
                if (fs.Read(magic, 0, 4) != 4 || Encoding.ASCII.GetString(magic) != "OMV1")
                    throw new InvalidDataException("Not an OMV clip.");
            }
            Directory.CreateDirectory(Folder);
            File.Copy(omvPath, ClipPath(serial), overwrite: true);
        }

        /// <summary>
        /// Writes VIDEO.DAT with every clip in the library, or deletes it when
        /// the library is empty. Returns the number of videos packed.
        /// </summary>
        public int BuildPack(string destination)
        {
            var ids = ListIds();
            if (ids.Count == 0)
            {
                if (File.Exists(destination))
                    File.Delete(destination);
                return 0;
            }

            int indexSectors = Math.Max(1, (ids.Count * EntrySize + Sector - 1) / Sector);
            var entries = new List<(string id, string path, uint start, uint sectors, uint frames)>();
            uint cur = (uint)(1 + indexSectors);
            foreach (var id in ids)
            {
                var path = ClipPath(id);
                var info = GetInfo(id);
                if (info == null)
                    continue; // damaged clip, leave it out
                uint sectors = (uint)(new FileInfo(path).Length / Sector);
                entries.Add((id, path, cur, sectors, (uint)info.Frames));
                cur += sectors;
            }

            string temp = destination + ".tmp";
            using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(output))
            {
                var header = new byte[Sector];
                Encoding.ASCII.GetBytes("OMVP").CopyTo(header, 0);
                BitConverter.GetBytes(1u).CopyTo(header, 4);
                BitConverter.GetBytes((uint)entries.Count).CopyTo(header, 8);
                BitConverter.GetBytes((uint)indexSectors).CopyTo(header, 12);
                bw.Write(header);

                var index = new byte[indexSectors * Sector];
                for (int i = 0; i < entries.Count; i++)
                {
                    int o = i * EntrySize;
                    Encoding.ASCII.GetBytes(entries[i].id).CopyTo(index, o);
                    BitConverter.GetBytes(entries[i].start).CopyTo(index, o + 16);
                    BitConverter.GetBytes(entries[i].sectors).CopyTo(index, o + 20);
                    BitConverter.GetBytes(entries[i].frames).CopyTo(index, o + 24);
                }
                bw.Write(index);

                foreach (var e in entries)
                {
                    using var clip = File.OpenRead(e.path);
                    long bytes = (long)e.sectors * Sector;
                    var buf = new byte[1 << 20];
                    while (bytes > 0)
                    {
                        int n = clip.Read(buf, 0, (int)Math.Min(buf.Length, bytes));
                        if (n <= 0)
                            break;
                        bw.Write(buf, 0, n);
                        bytes -= n;
                    }
                }
            }
            if (File.Exists(destination))
                File.Delete(destination);
            File.Move(temp, destination);
            return entries.Count;
        }
    }
}
