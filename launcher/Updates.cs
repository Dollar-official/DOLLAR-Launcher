// BIG DOLLAR - GitHub Releases automatic update system with semantic version comparison,
// remote version manifest support, SHA-256 verification, progress reporting, and portable helper install.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

class SemVer : IComparable<SemVer>
{
    public readonly int Major, Minor, Patch;
    public readonly string Pre; // null/empty = stable release
    public SemVer(int maj, int min, int pat, string pre = null) { Major = maj; Minor = min; Patch = pat; Pre = string.IsNullOrEmpty(pre) ? null : pre; }
    public static bool TryParse(string raw, out SemVer v)
    {
        v = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var m = Regex.Match(raw.Trim(), @"^v?(\d+)\.(\d+)(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?$");
        if (!m.Success) return false;
        int maj = int.Parse(m.Groups[1].Value), min = int.Parse(m.Groups[2].Value), pat = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
        v = new SemVer(maj, min, pat, m.Groups[4].Success ? m.Groups[4].Value : null);
        return true;
    }
    public int CompareTo(SemVer o)
    {
        if (o == null) return 1;
        int c = Major.CompareTo(o.Major); if (c != 0) return c;
        c = Minor.CompareTo(o.Minor); if (c != 0) return c;
        c = Patch.CompareTo(o.Patch); if (c != 0) return c;
        if (Pre == null && o.Pre == null) return 0;
        if (Pre == null) return 1;  // stable > prerelease
        if (o.Pre == null) return -1;
        return string.Compare(Pre, o.Pre, StringComparison.OrdinalIgnoreCase);
    }
    public override string ToString() { return Major + "." + Minor + "." + Patch + (Pre == null ? "" : "-" + Pre); }
}

class Release
{
    public const string OfficialRepo = "Dollar-official/DOLLAR-Launcher";
    public const string PortableAsset = "BIG-DOLLAR-Portable.zip";
    public const string SetupAsset = "BigDollar-Setup.exe";
    public const string ManifestAsset = "update-manifest.json";
    public const string LatestApi = "https://api.github.com/repos/" + OfficialRepo + "/releases/latest";
    public const string ManifestRaw = "https://github.com/" + OfficialRepo + "/releases/latest/download/" + ManifestAsset;

    public static string From; // optional override via --updates= (used for local testing & custom mirrors)
    public string Version, DownloadUrl, Sha, Page, Notes, Channel = "stable", AssetName;
    public long Size;
    public DateTime? Day;
    public bool IsPortableZip { get { return (AssetName ?? "").EndsWith(".zip", StringComparison.OrdinalIgnoreCase); } }
    public bool IsNewer
    {
        get
        {
            SemVer remote, current;
            return SemVer.TryParse(Version, out remote) && SemVer.TryParse(App.Version, out current) && remote.CompareTo(current) > 0;
        }
    }
    public static string Endpoint { get { return From ?? App.CustomUpdateUrl ?? LatestApi; } }
    public static bool HasServer { get { return !string.IsNullOrEmpty(Endpoint); } }
    public static bool Wanted { get { return App.Get("potato", "check_updates", "1") == "1"; } }

    /// Fetches the latest release (supports GitHub Releases API JSON and update-manifest.json).
    /// Returns the Release object (even if equal/older so UI can show exact latest version & status).
    public static Release FetchLatest()
    {
        string raw = Ask(Endpoint);
        var json = Parse<Dictionary<string, object>>(raw);
        return Read(json);
    }
    /// The newest release ONLY if it is strictly newer than App.Version, else null.
    public static Release Look()
    {
        var r = FetchLatest();
        return r != null && r.IsNewer ? r : null;
    }
    /// Earlier stable releases from the official GitHub Releases API (or custom endpoint), newest first.
    public static List<Release> Earlier()
    {
        string at = Endpoint.EndsWith("/latest", StringComparison.OrdinalIgnoreCase) ? Endpoint.Substring(0, Endpoint.Length - 7) : Endpoint;
        if (at == LatestApi.Substring(0, LatestApi.Length - 7)) at += "?per_page=30";
        var all = new List<Release>();
        SemVer current; SemVer.TryParse(App.Version, out current);
        foreach (var j in Parse<List<Dictionary<string, object>>>(Ask(at)))
        {
            object o;
            if (j.TryGetValue("draft", out o) && true.Equals(o)) continue;
            if (j.TryGetValue("prerelease", out o) && true.Equals(o)) continue;
            try
            {
                var r = Read(j); SemVer rv;
                if (!string.IsNullOrEmpty(r.DownloadUrl) && SemVer.TryParse(r.Version, out rv) && current != null && rv.CompareTo(current) < 0)
                    all.Add(r);
            }
            catch (InvalidDataException) { }
        }
        return all.OrderByDescending(r => { SemVer rv; SemVer.TryParse(r.Version, out rv); return rv; }).ToList();
    }

    internal static T Parse<T>(string text) { return new JavaScriptSerializer { MaxJsonLength = 8 << 20 }.Deserialize<T>(text); }
    internal static string Ask(string url)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        var q = WebRequest.Create(url); q.Timeout = 15000;
        var w = q as HttpWebRequest;
        if (w != null) { w.UserAgent = "BIG-DOLLAR-Launcher/" + App.Version; w.Accept = "application/vnd.github+json"; w.ReadWriteTimeout = 15000; }
        using (var a = q.GetResponse()) using (var s = new StreamReader(a.GetResponseStream())) return s.ReadToEnd();
    }

    static string Str(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) ? o as string : null; }
    static Release Read(Dictionary<string, object> j)
    {
        // Support BOTH update-manifest.json ("version", "download_url", "sha256", "notes") AND GitHub Releases API ("tag_name", "assets", "body").
        string tag = Str(j, "tag_name") ?? Str(j, "version");
        SemVer sv;
        if (!SemVer.TryParse(tag, out sv)) throw new InvalidDataException("The release has no valid version number BIG DOLLAR can read.");
        object o;
        var r = new Release
        {
            Version = sv.ToString(),
            Channel = Str(j, "channel") ?? ((j.TryGetValue("prerelease", out o) && true.Equals(o)) ? "prerelease" : "stable"),
            Page = Str(j, "html_url") ?? ("https://github.com/" + OfficialRepo + "/releases/tag/v" + sv),
            Notes = Str(j, "body") ?? Str(j, "notes") ?? ""
        };
        DateTime day;
        string pub = Str(j, "published_at");
        if (pub != null && DateTime.TryParse(pub, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out day)) r.Day = day;

        // Direct manifest format
        string directUrl = Str(j, "download_url");
        if (!string.IsNullOrEmpty(directUrl) && IsAllowedUrl(directUrl))
        {
            r.DownloadUrl = directUrl;
            r.AssetName = Str(j, "asset_name") ?? PortableAsset;
            r.Sha = NormalizeSha(Str(j, "sha256"));
            if (j.TryGetValue("size", out o) && o != null) r.Size = Convert.ToInt64(o);
            return r;
        }

        // GitHub Releases assets array (prefer portable ZIP, fall back to Setup EXE)
        if (j.TryGetValue("assets", out o) && o is IEnumerable)
        {
            var assets = ((IEnumerable)o).OfType<Dictionary<string, object>>().ToList();
            var pick = assets.FirstOrDefault(x => string.Equals(Str(x, "name"), PortableAsset, StringComparison.OrdinalIgnoreCase))
                    ?? assets.FirstOrDefault(x => string.Equals(Str(x, "name"), SetupAsset, StringComparison.OrdinalIgnoreCase));
            if (pick != null)
            {
                string at = Str(pick, "browser_download_url");
                if (!string.IsNullOrEmpty(at) && IsAllowedUrl(at))
                {
                    r.DownloadUrl = at;
                    r.AssetName = Str(pick, "name");
                    r.Sha = NormalizeSha(Str(pick, "digest"));
                    object sz; if (pick.TryGetValue("size", out sz) && sz != null) r.Size = Convert.ToInt64(sz);
                }
            }
        }
        return r;
    }

    static bool IsAllowedUrl(string url)
    {
        return url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || (From != null && url.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase))
            || (From != null && url.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase));
    }
    static string NormalizeSha(string sum)
    {
        if (string.IsNullOrEmpty(sum)) return null;
        var m = Regex.Match(sum.Trim(), @"^(?:sha256:)?([0-9a-fA-F]{64})$");
        return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
    }

    /// Downloads the release package to logs\update\, reports progress (0..1), and checks SHA-256 when provided.
    public string Get(Action<double, long, long> progress)
    {
        if (string.IsNullOrEmpty(DownloadUrl)) throw new InvalidOperationException("No downloadable package was attached to release " + Version + ".");
        string dir = Path.Combine(App.LogsDir, "update");
        string file = AssetName ?? PortableAsset;
        string to = Path.Combine(dir, file);
        string part = to + ".part";
        Directory.CreateDirectory(dir);
        if (File.Exists(part)) File.Delete(part);
        if (File.Exists(to)) File.Delete(to);
        try
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            var q = WebRequest.Create(DownloadUrl); q.Timeout = 30000;
            var w = q as HttpWebRequest; if (w != null) { w.UserAgent = "BIG-DOLLAR-Launcher/" + App.Version; w.ReadWriteTimeout = 30000; }
            using (var resp = q.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var f = File.Create(part))
            {
                var buf = new byte[1 << 16]; long done = 0, total = resp.ContentLength > 0 ? resp.ContentLength : Size; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    f.Write(buf, 0, n); done += n;
                    if (progress != null) progress(total > 0 ? Math.Min(1.0, (double)done / total) : 0, done, total);
                }
            }
            if (!string.IsNullOrEmpty(Sha))
            {
                string actual;
                using (var fs = File.OpenRead(part)) using (var sha = SHA256.Create())
                    actual = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
                if (!string.Equals(actual, Sha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 verification failed for " + file + ". Download discarded.");
            }
            File.Move(part, to);
            return to;
        }
        catch
        {
            try { if (File.Exists(part)) File.Delete(part); } catch { }
            try { if (File.Exists(to)) File.Delete(to); } catch { }
            throw;
        }
    }

    /// Launches the portable helper (for .zip) or silent installer (for .exe), then exits BIG DOLLAR so files can be replaced safely.
    public static void Install(string packagePath)
    {
        int myPid = Process.GetCurrentProcess().Id;
        if (packagePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            string helper = Path.Combine(App.Root, "BigDollarUpdater.exe");
            if (!File.Exists(helper)) throw new FileNotFoundException("BigDollarUpdater.exe is missing next to BIG DOLLAR.exe.");
            // Run a temp copy so the updater can safely stage a newer copy of itself inside App.Root.
            string tmpHelper = Path.Combine(Path.GetTempPath(), "BigDollarUpdater-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
            File.Copy(helper, tmpHelper, true);
            string exeName = Path.GetFileName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            string args = "--wait=" + myPid + " \"--zip=" + packagePath + "\" \"--to=" + App.Root + "\" \"--exe=" + exeName + "\" --relaunch --silent";
            Process.Start(new ProcessStartInfo(tmpHelper, args) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
            return;
        }
        Process.Start(new ProcessStartInfo(packagePath, "--silent --no-links --open --wait=" + myPid + " \"--to=" + App.Root + "\"") { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }

    public static void Tidy()
    {
        try
        {
            string d = Path.Combine(App.LogsDir, "update");
            if (Directory.Exists(d)) Directory.Delete(d, true);
            // Apply staged updater self-update if present from a previous update.
            string next = Path.Combine(App.Root, "BigDollarUpdater.exe.next"), cur = Path.Combine(App.Root, "BigDollarUpdater.exe");
            if (File.Exists(next)) { if (File.Exists(cur)) File.Delete(cur); File.Move(next, cur); }
        }
        catch (Exception) { }
    }
}
