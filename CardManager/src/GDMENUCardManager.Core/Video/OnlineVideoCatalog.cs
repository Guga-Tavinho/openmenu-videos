using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace GDMENUCardManager.Core.Video
{
    /// <summary>One video file in the online repository.</summary>
    public sealed class RemoteVideo
    {
        public string FileName { get; init; }
        /// <summary>File name without "-video" and the extension, e.g. "Sonic Adventure (Europe) (En,Ja,Fr,De,Es)".</summary>
        public string Title { get; init; }
        public long Size { get; init; }
        public string Url { get; init; }

        internal string BaseKey { get; init; }      // normalized title without the (...) groups
        internal string[] Tokens { get; init; }
        internal string Tags { get; init; }         // the (...) groups, lowercase

        public override string ToString() => Title;
    }

    public sealed class VideoMatch
    {
        public RemoteVideo Video { get; init; }
        /// <summary>0..1, 1 = same title.</summary>
        public double Score { get; init; }
    }

    /// <summary>
    /// Game videos published in a GitHub repository (by default the videos
    /// folder of this edition's repository), matched to games by title.
    /// The list comes from one GitHub API call and is cached on disk for a day.
    /// </summary>
    public static class OnlineVideoCatalog
    {
        public const string DefaultRepo = "Guga-Tavinho/openmenu-videos";
        public const string DefaultBranch = "main";
        public const string DefaultFolder = "videos";

        /// <summary>Score from which a match is taken without asking.</summary>
        public const double AutoMatchScore = 0.9;

        private static readonly HttpClient Client = CreateClient();
        private static readonly SemaphoreSlim Lock = new SemaphoreSlim(1, 1);
        private static List<RemoteVideo> _videos;

        public static string Repo { get; set; } = DefaultRepo;
        public static string Branch { get; set; } = DefaultBranch;
        public static string Folder { get; set; } = DefaultFolder;

        /// <summary>Folder for the cached list and the downloaded files.</summary>
        public static string CacheFolder { get; set; } =
            Path.Combine(Path.GetTempPath(), "GDMENUCardManager_videos");

        public static string RepoUrl => $"https://github.com/{Repo}/tree/{Branch}/{Folder}";

        private static HttpClient CreateClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("GDMENUCardManager-Videos/1.0");
            return c;
        }

        // ------------------------------------------------------------------
        // List
        // ------------------------------------------------------------------

        public static async Task<IReadOnlyList<RemoteVideo>> GetVideosAsync(bool refresh = false, CancellationToken cancel = default)
        {
            await Lock.WaitAsync(cancel);
            try
            {
                if (_videos != null && !refresh)
                    return _videos;

                Directory.CreateDirectory(CacheFolder);
                string cacheFile = Path.Combine(CacheFolder, "catalog.json");
                string json = null;
                if (!refresh && File.Exists(cacheFile) && DateTime.UtcNow - File.GetLastWriteTimeUtc(cacheFile) < TimeSpan.FromDays(1))
                    json = File.ReadAllText(cacheFile);

                if (json == null)
                {
                    try
                    {
                        // The trees API lists the whole folder in one call (the contents API stops at 1000 files)
                        var url = $"https://api.github.com/repos/{Repo}/git/trees/{Uri.EscapeDataString(Branch)}?recursive=1";
                        using var request = new HttpRequestMessage(HttpMethod.Get, url);
                        request.Headers.Accept.ParseAdd("application/vnd.github+json");
                        using var response = await Client.SendAsync(request, cancel);
                        response.EnsureSuccessStatusCode();
                        json = await response.Content.ReadAsStringAsync();
                        File.WriteAllText(cacheFile, json);
                    }
                    catch (Exception) when (File.Exists(cacheFile) && !cancel.IsCancellationRequested)
                    {
                        // offline or rate limited: an older list is better than none
                        json = File.ReadAllText(cacheFile);
                    }
                }

                _videos = Parse(json);
                return _videos;
            }
            finally
            {
                Lock.Release();
            }
        }

        private static List<RemoteVideo> Parse(string json)
        {
            var list = new List<RemoteVideo>();
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("tree", out var tree))
                return list;

            string prefix = Folder.Trim('/') + "/";
            foreach (var e in tree.EnumerateArray())
            {
                if (e.GetProperty("type").GetString() != "blob")
                    continue;
                var path = e.GetProperty("path").GetString();
                if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || path.IndexOf('/', prefix.Length) >= 0)
                    continue;
                var name = path.Substring(prefix.Length);
                if (!OmvEncoder.VideoExtensions.Any(x => name.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var title = Path.GetFileNameWithoutExtension(name);
                title = Regex.Replace(title, @"[-_ ]video$", "", RegexOptions.IgnoreCase).Trim();
                var baseKey = Normalize(StripTags(title));
                list.Add(new RemoteVideo
                {
                    FileName = name,
                    Title = title,
                    Size = e.TryGetProperty("size", out var s) ? s.GetInt64() : 0,
                    Url = $"https://raw.githubusercontent.com/{Repo}/{Uri.EscapeDataString(Branch)}/" +
                          string.Join("/", path.Split('/').Select(Uri.EscapeDataString)),
                    BaseKey = baseKey,
                    Tokens = baseKey.Split(' ', StringSplitOptions.RemoveEmptyEntries),
                    Tags = string.Join(" ", Regex.Matches(title, @"\(([^)]*)\)").Select(m => m.Groups[1].Value.ToLowerInvariant())),
                });
            }
            return list.OrderBy(v => v.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ------------------------------------------------------------------
        // Matching
        // ------------------------------------------------------------------

        private static string StripTags(string s) => Regex.Replace(s, @"\s*[\(\[][^\)\]]*[\)\]]", " ");

        /// <summary>Lowercase, no accents or punctuation, "The" moved off the end, roman numerals as digits.</summary>
        public static string Normalize(string s)
        {
            if (string.IsNullOrWhiteSpace(s))
                return string.Empty;
            s = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                    continue;
                sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : c == '&' ? '&' : ' ');
            }
            s = " " + Regex.Replace(sb.ToString(), @"\s+", " ").Trim() + " ";
            s = s.Replace(" & ", " and ");
            s = Regex.Replace(s, @"^ the | the $", " ");
            s = Regex.Replace(s, @" ii ", " 2 ");
            s = Regex.Replace(s, @" iii ", " 3 ");
            s = Regex.Replace(s, @" iv ", " 4 ");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        /// <summary>Best videos for a game name, best first.</summary>
        public static IReadOnlyList<VideoMatch> FindMatches(IReadOnlyList<RemoteVideo> videos, string gameName,
            string region = null, string disc = null, int max = 30)
        {
            var key = Normalize(StripTags(gameName ?? string.Empty));
            if (key.Length == 0)
                return Array.Empty<VideoMatch>();
            var tokens = key.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var wanted = RegionWords(region);
            int discNum = DiscNumber(disc);

            return videos
                .Select(v => new VideoMatch { Video = v, Score = Score(key, tokens, v, wanted, discNum) })
                .Where(m => m.Score > 0.3)
                .OrderByDescending(m => m.Score)
                .ThenBy(m => m.Video.Title.Length)
                .Take(max)
                .ToList();
        }

        /// <summary>Plain text search for the manual picker: every word must appear in the title.</summary>
        public static IReadOnlyList<RemoteVideo> Search(IReadOnlyList<RemoteVideo> videos, string text)
        {
            var words = Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
                return videos;
            return videos.Where(v =>
            {
                var t = Normalize(v.Title);
                return words.All(w => t.Contains(w));
            }).ToList();
        }

        private static double Score(string key, string[] tokens, RemoteVideo v, string[] wantedRegions, int discNum)
        {
            double score;
            if (key == v.BaseKey)
                score = 1.0;
            else
            {
                // words in common (Dice) and spelling (edit distance), whichever is better
                var a = new HashSet<string>(tokens);
                var b = new HashSet<string>(v.Tokens);
                int common = a.Count(b.Contains);
                double dice = 2.0 * common / (a.Count + b.Count);
                double edit = 1.0 - (double)Levenshtein(key, v.BaseKey) / Math.Max(key.Length, v.BaseKey.Length);
                score = Math.Max(dice, edit) * 0.95; // never as sure as an exact title
                // a number or sequel word that only one side has is a different game
                var numA = a.Where(IsNumberWord).ToHashSet();
                var numB = b.Where(IsNumberWord).ToHashSet();
                if (!numA.SetEquals(numB))
                    score *= 0.7;
            }

            // tie breakers: the disc's region and disc number
            if (wantedRegions.Length > 0 && wantedRegions.Any(r => v.Tags.Contains(r)))
                score += 0.02;
            if (discNum > 0)
            {
                var m = Regex.Match(v.Tags, @"disc (\d+)");
                if (m.Success)
                    score += int.Parse(m.Groups[1].Value) == discNum ? 0.01 : -0.01;
            }
            return Math.Min(score, 1.0);
        }

        private static bool IsNumberWord(string w) => w.Any(char.IsDigit);

        private static string[] RegionWords(string region)
        {
            if (string.IsNullOrEmpty(region))
                return Array.Empty<string>();
            var list = new List<string>();
            foreach (var c in region.ToUpperInvariant())
            {
                if (c == 'U') list.Add("usa");
                else if (c == 'J') list.Add("japan");
                else if (c == 'E') list.Add("europe");
            }
            return list.ToArray();
        }

        private static int DiscNumber(string disc)
        {
            if (string.IsNullOrEmpty(disc))
                return 0;
            var m = Regex.Match(disc, @"^(\d+)/(\d+)$");
            return m.Success && m.Groups[2].Value != "1" ? int.Parse(m.Groups[1].Value) : 0;
        }

        private static int Levenshtein(string a, string b)
        {
            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++)
                prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                (prev, cur) = (cur, prev);
            }
            return prev[b.Length];
        }

        // ------------------------------------------------------------------
        // Download
        // ------------------------------------------------------------------

        /// <summary>Downloads a video into the cache folder (kept for next time) and returns its path.</summary>
        public static async Task<string> DownloadAsync(RemoteVideo video, IProgress<double> progress = null, CancellationToken cancel = default)
        {
            var folder = Path.Combine(CacheFolder, "files");
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, video.FileName);
            if (File.Exists(target) && (video.Size == 0 || new FileInfo(target).Length == video.Size))
            {
                progress?.Report(1);
                return target;
            }

            var partial = target + ".part";
            using (var response = await Client.GetAsync(video.Url, HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? video.Size;
                using var input = await response.Content.ReadAsStreamAsync();
                using var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);
                var buffer = new byte[1 << 16];
                long done = 0;
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancel)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancel);
                    done += read;
                    if (total > 0)
                        progress?.Report((double)done / total);
                }
            }
            File.Move(partial, target, true);
            return target;
        }
    }
}
