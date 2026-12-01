using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GDMENUCardManager.Core.Audio;

namespace GDMENUCardManager.Core.Video
{
    public class OmvOptions
    {
        /// <summary>Texture side in pixels (64, 128 or 256)</summary>
        public int Size { get; set; } = 256;
        public int Fps { get; set; } = 20;
        public double MaxSeconds { get; set; } = 15;
        public double StartSeconds { get; set; } = 0;
        public int AudioRate { get; set; } = 22050;
        public bool Stereo { get; set; } = true;
        public bool Audio { get; set; } = true;
        public bool Loop { get; set; } = true;
        /// <summary>k-means passes per frame, more is slower and slightly sharper</summary>
        public int Iterations { get; set; } = 6;
    }

    public class OmvResult
    {
        public int Frames { get; set; }
        public int Fps { get; set; }
        public bool HasAudio { get; set; }
        public long FileSize { get; set; }
        public TimeSpan Duration => TimeSpan.FromSeconds(Fps > 0 ? (double)Frames / Fps : 0);
    }

    /// <summary>
    /// Converts a video file into an OMV clip for the openMenu video preview:
    /// every frame becomes a 256x256 PowerVR VQ texture (decoded by the
    /// Dreamcast's PVR in hardware) and the sound becomes AICA ADPCM, the same
    /// codec BGM.ADP uses. Layout: docs/OMV_FORMAT.md in the openMenu video
    /// project. Decoding the source needs ffmpeg and ffprobe.
    /// </summary>
    public static class OmvEncoder
    {
        public const int Sector = 2048;
        private const int CodebookBytes = 256 * 4 * 2;
        private const int HeaderSize = 36;
        private const uint FlagLoop = 1;

        public static readonly string[] VideoExtensions =
            { ".mp4", ".mkv", ".avi", ".mov", ".webm", ".m4v", ".mpg", ".mpeg", ".wmv", ".flv" };

        // ------------------------------------------------------------------
        // ffmpeg discovery
        // ------------------------------------------------------------------

        /// <summary>
        /// Looks for ffmpeg next to the app (tools/ffmpeg) first, then on PATH.
        /// Returns null if it is not found.
        /// </summary>
        public static string FindTool(string name)
        {
            string exe = OperatingSystem.IsWindows() ? name + ".exe" : name;
            string local = Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg", exe);
            if (File.Exists(local))
                return local;

            var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in path.Split(Path.PathSeparator))
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim(), exe);
                    if (File.Exists(candidate))
                        return candidate;
                }
                catch
                {
                    // malformed PATH entry
                }
            }
            return null;
        }

        public static bool IsFfmpegAvailable() => FindTool("ffmpeg") != null && FindTool("ffprobe") != null;

        // ------------------------------------------------------------------
        // Public entry point
        // ------------------------------------------------------------------

        public static Task<OmvResult> EncodeAsync(string source, string destination, OmvOptions options,
            IProgress<double> progress = null, CancellationToken cancel = default)
        {
            return Task.Run(() => Encode(source, destination, options ?? new OmvOptions(), progress, cancel), cancel);
        }

        public static OmvResult Encode(string source, string destination, OmvOptions opt,
            IProgress<double> progress, CancellationToken cancel)
        {
            if (opt.Size != 64 && opt.Size != 128 && opt.Size != 256)
                throw new ArgumentException("Video size must be 64, 128 or 256.");

            string ffmpeg = FindTool("ffmpeg");
            string ffprobe = FindTool("ffprobe");
            if (ffmpeg == null || ffprobe == null)
                throw new FileNotFoundException(
                    "ffmpeg was not found. Put ffmpeg.exe and ffprobe.exe in the tools\\ffmpeg folder " +
                    "next to GD MENU Card Manager, or install ffmpeg so it is on the PATH.");

            var info = Probe(ffprobe, source);
            double duration = opt.MaxSeconds;
            if (info.Duration > 0)
                duration = Math.Max(0.1, Math.Min(opt.MaxSeconds, info.Duration - opt.StartSeconds));

            int channels = opt.Stereo ? 2 : 1;
            short[] pcm = null;
            if (opt.Audio && info.HasAudio)
                pcm = ReadAudio(ffmpeg, source, opt.AudioRate, channels, opt.StartSeconds, duration, cancel);
            bool hasAudio = pcm != null && pcm.Length > 0;
            if (hasAudio)
                ApplyFades(pcm, channels, opt.AudioRate);

            int videoBytes = CodebookBytes + (opt.Size / 2) * (opt.Size / 2);
            int videoSectors = (videoBytes + Sector - 1) / Sector;
            int chunkSectors = videoSectors + (hasAudio ? 1 : 0);
            int chunkBytes = chunkSectors * Sector;

            if (hasAudio)
            {
                double perChunk = (double)opt.AudioRate / opt.Fps * (channels == 2 ? 1 : 0.5);
                if (perChunk + 4 > Sector)
                    throw new ArgumentException("The audio does not fit one sector per frame. Raise the fps or lower the audio rate.");
            }

            int expectedFrames = Math.Max(1, (int)Math.Ceiling(duration * opt.Fps));
            var vq = new VqEncoder(opt.Size);
            var adpcm = Enumerable.Range(0, channels).Select(_ => new AicaAdpcmEncoder()).ToArray();
            int totalSamples = hasAudio ? pcm.Length / channels : 0;

            string temp = destination + ".tmp";
            int frames = 0;
            try
            {
                using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write))
                {
                    // header is written last, once the frame count is known
                    output.Write(new byte[Sector], 0, Sector);
                    var chunk = new byte[chunkBytes];

                    foreach (var frame in ReadFrames(ffmpeg, source, opt.Size, opt.Fps, opt.StartSeconds, duration, cancel))
                    {
                        cancel.ThrowIfCancellationRequested();
                        Array.Clear(chunk, 0, chunk.Length);
                        vq.Encode(frame, opt.Iterations, chunk);

                        if (hasAudio)
                        {
                            int a0 = AudioBound(frames, opt.AudioRate, opt.Fps, channels);
                            int a1 = AudioBound(frames + 1, opt.AudioRate, opt.Fps, channels);
                            int audioOffset = videoSectors * Sector;
                            int n = EncodeAudioChunk(pcm, totalSamples, channels, a0, a1, adpcm, chunk, audioOffset + 4);
                            BitConverter.GetBytes(n).CopyTo(chunk, audioOffset);
                        }

                        output.Write(chunk, 0, chunk.Length);
                        frames++;
                        progress?.Report(Math.Min(1.0, (double)frames / expectedFrames));
                    }

                    if (frames == 0)
                        throw new InvalidDataException("No video frames could be decoded from this file.");

                    var (dispW, dispH) = AspectRatio(info.DisplayWidth, info.DisplayHeight);
                    var header = new byte[Sector];
                    using (var bw = new BinaryWriter(new MemoryStream(header)))
                    {
                        bw.Write(new[] { (byte)'O', (byte)'M', (byte)'V', (byte)'1' });
                        bw.Write((ushort)opt.Size);
                        bw.Write((ushort)opt.Size);
                        bw.Write((ushort)opt.Fps);
                        bw.Write((ushort)1);
                        bw.Write((uint)frames);
                        bw.Write((uint)(hasAudio ? opt.AudioRate : 0));
                        bw.Write((ushort)(hasAudio ? channels : 0));
                        bw.Write((ushort)chunkSectors);
                        bw.Write((uint)videoBytes);
                        bw.Write((ushort)dispW);
                        bw.Write((ushort)dispH);
                        bw.Write(opt.Loop ? FlagLoop : 0u);
                    }
                    output.Seek(0, SeekOrigin.Begin);
                    output.Write(header, 0, header.Length);
                }

                if (File.Exists(destination))
                    File.Delete(destination);
                File.Move(temp, destination);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }

            return new OmvResult
            {
                Frames = frames,
                Fps = opt.Fps,
                HasAudio = hasAudio,
                FileSize = new FileInfo(destination).Length
            };
        }

        // ------------------------------------------------------------------
        // Audio
        // ------------------------------------------------------------------

        /// <summary>First sample of chunk i; even for mono so bytes stay whole</summary>
        private static int AudioBound(int i, int rate, int fps, int channels)
        {
            long s = (long)i * rate / fps;
            return (int)(channels == 1 ? s & ~1L : s);
        }

        /// <summary>
        /// Stereo: one sample pair per byte, left in the high nibble (what KOS
        /// snd_adpcm_split expects). Mono: two samples per byte, low nibble first.
        /// The encoders keep their state across chunks, the stream is continuous.
        /// </summary>
        private static int EncodeAudioChunk(short[] pcm, int totalSamples, int channels, int a0, int a1,
            AicaAdpcmEncoder[] enc, byte[] dst, int offset)
        {
            int n = 0;
            int Sample(int frame, int ch) => frame < totalSamples ? pcm[frame * channels + ch] : 0;

            if (channels == 2)
            {
                for (int i = a0; i < a1; i++)
                    dst[offset + n++] = (byte)((enc[0].EncodeSample(Sample(i, 0)) << 4) | enc[1].EncodeSample(Sample(i, 1)));
            }
            else
            {
                for (int i = a0; i < a1; i += 2)
                    dst[offset + n++] = (byte)(enc[0].EncodeSample(Sample(i, 0)) | (enc[0].EncodeSample(Sample(i + 1, 0)) << 4));
            }
            return n;
        }

        /// <summary>Short fades so a looping clip does not click</summary>
        private static void ApplyFades(short[] pcm, int channels, int rate)
        {
            int frames = pcm.Length / channels;
            int fadeIn = Math.Min(frames, rate / 100);
            int fadeOut = Math.Min(frames, rate / 20);
            for (int i = 0; i < fadeIn; i++)
                for (int c = 0; c < channels; c++)
                    pcm[i * channels + c] = (short)(pcm[i * channels + c] * (double)i / Math.Max(1, fadeIn - 1));
            for (int i = 0; i < fadeOut; i++)
            {
                int f = frames - fadeOut + i;
                double g = 1.0 - (double)i / Math.Max(1, fadeOut - 1);
                for (int c = 0; c < channels; c++)
                    pcm[f * channels + c] = (short)(pcm[f * channels + c] * g);
            }
        }

        // ------------------------------------------------------------------
        // ffmpeg / ffprobe
        // ------------------------------------------------------------------

        private class SourceInfo
        {
            public int DisplayWidth = 4;
            public int DisplayHeight = 3;
            public double Duration;
            public bool HasAudio;
        }

        private static SourceInfo Probe(string ffprobe, string source)
        {
            var psi = new ProcessStartInfo(ffprobe)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var a in new[] { "-v", "error", "-show_streams", "-show_format", "-of", "json", source })
                psi.ArgumentList.Add(a);

            string json;
            string err;
            using (var p = Process.Start(psi))
            {
                var errTask = p.StandardError.ReadToEndAsync();
                json = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                err = errTask.Result;
                if (p.ExitCode != 0)
                    throw new InvalidDataException("ffprobe could not read this file: " + err.Trim());
            }

            var info = new SourceInfo();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            bool hasVideo = false;
            if (root.TryGetProperty("streams", out var streams))
            {
                foreach (var s in streams.EnumerateArray())
                {
                    string type = s.TryGetProperty("codec_type", out var t) ? t.GetString() : null;
                    if (type == "audio")
                        info.HasAudio = true;
                    if (type == "video" && !hasVideo)
                    {
                        hasVideo = true;
                        int w = s.TryGetProperty("width", out var wv) ? wv.GetInt32() : 4;
                        int h = s.TryGetProperty("height", out var hv) ? hv.GetInt32() : 3;
                        if (s.TryGetProperty("sample_aspect_ratio", out var sar))
                        {
                            var parts = (sar.GetString() ?? "1:1").Split(':');
                            if (parts.Length == 2 && int.TryParse(parts[0], out var sn) && int.TryParse(parts[1], out var sd) && sn > 0 && sd > 0)
                                w = (int)((long)w * sn / sd);
                        }
                        info.DisplayWidth = Math.Max(1, w);
                        info.DisplayHeight = Math.Max(1, h);
                    }
                }
            }
            if (!hasVideo)
                throw new InvalidDataException("This file has no video stream.");

            if (root.TryGetProperty("format", out var format) && format.TryGetProperty("duration", out var d)
                && double.TryParse(d.GetString(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var dur))
                info.Duration = dur;
            return info;
        }

        private static (int, int) AspectRatio(int w, int h)
        {
            int a = w, b = h;
            while (b != 0) { int t = a % b; a = b; b = t; }
            w /= a;
            h /= a;
            while (w > ushort.MaxValue || h > ushort.MaxValue) { w /= 2; h /= 2; }
            return (Math.Max(1, w), Math.Max(1, h));
        }

        private static string Num(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        private static Process StartFfmpeg(string ffmpeg, params string[] args)
        {
            var psi = new ProcessStartInfo(ffmpeg)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var a in args)
                psi.ArgumentList.Add(a);
            var p = Process.Start(psi);
            // drain stderr so ffmpeg never blocks on a full pipe
            p.ErrorDataReceived += (s, e) => { };
            p.BeginErrorReadLine();
            return p;
        }

        private static short[] ReadAudio(string ffmpeg, string source, int rate, int channels, double start,
            double duration, CancellationToken cancel)
        {
            using var p = StartFfmpeg(ffmpeg, "-v", "error", "-ss", Num(start), "-t", Num(duration), "-i", source,
                "-vn", "-ac", channels.ToString(), "-ar", rate.ToString(), "-f", "s16le", "-");
            using var ms = new MemoryStream();
            using (cancel.Register(() => { try { p.Kill(); } catch { } }))
                p.StandardOutput.BaseStream.CopyTo(ms);
            p.WaitForExit();
            cancel.ThrowIfCancellationRequested();
            if (p.ExitCode != 0 || ms.Length < 2)
                return null;
            var bytes = ms.ToArray();
            var pcm = new short[bytes.Length / 2];
            Buffer.BlockCopy(bytes, 0, pcm, 0, pcm.Length * 2);
            return pcm;
        }

        private static System.Collections.Generic.IEnumerable<byte[]> ReadFrames(string ffmpeg, string source, int size,
            int fps, double start, double duration, CancellationToken cancel)
        {
            // The whole frame is squeezed into the square texture; the player draws
            // it back at the source's aspect ratio (display_w:display_h in the header).
            using var p = StartFfmpeg(ffmpeg, "-v", "error", "-ss", Num(start), "-t", Num(duration), "-i", source,
                "-vf", $"fps={fps},scale={size}:{size}:flags=lanczos", "-pix_fmt", "rgb24", "-f", "rawvideo", "-");
            using var reg = cancel.Register(() => { try { p.Kill(); } catch { } });
            var stream = p.StandardOutput.BaseStream;
            int frameBytes = size * size * 3;
            while (true)
            {
                var buf = new byte[frameBytes];
                int got = 0;
                while (got < frameBytes)
                {
                    int n = stream.Read(buf, got, frameBytes - got);
                    if (n <= 0)
                        break;
                    got += n;
                }
                if (got < frameBytes)
                    break;
                yield return buf;
            }
            p.WaitForExit();
        }
    }
}
