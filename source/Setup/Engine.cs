// Silent Hill 4 Enhancement Mod - setup engine. Same steps, hashes and backup format as installer/setup.ps1,
// so Uninstall.bat can remove what this program installed and the other way round.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

class SetupError : Exception
{
    public readonly string Ar, En; public readonly bool Admin;
    public SetupError(string ar, string en, bool admin = false) : base(en) { Ar = ar; En = en; Admin = admin; }
}

class Pack { public string File, Sha, Group; public long Size, Unpacked; }

enum Stage { Checking, Zealot, Downloading, Verifying, Installing, RollingBack, Removing, Done }
enum State { NoGame, Clean, Installed, Partial }

class Engine
{
    public const string Version = "1.0.0", Exe = "SILENT HILL 4.exe", BK = "SH4Enhancement_backup";
    public static string BaseUrl = "https://github.com/RealM7md/SH4-Enhancement-Mod/releases/download/v1.0.0/";
    public static string ZUrl = "https://github.com/zealottormunds/sh4modloader/releases/download/1.0/Silent.Hill.4.-.Zealot.s.Camera.Mod.v1.2.rar";
    public static string Cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SH4EnhancementMod", "downloads");
    public static string Beside = AppDomain.CurrentDomain.BaseDirectory;
    public static int RetryDelay = 2000;
    const string ZSha = "dfce149a5e3da26e7bff760b5e5c52f283f03cbfd863a998bbf2c30f557b2e99";
    const string HExe = "1f846769ebc68f953bbe29936f9475b6f9facdef19abdeb404cf71c358f26833", HExeNew = "7c149c619f2efb8347a77469e4ebf5c7d67a85dbf886feb57b1c6a46c712f9e6",
        HD3d = "4343428b4977a6145525ba12053c7b6188df2efbdc1c8e8136205d3a593be8fe", HKr = "284a61647122301a71501e8f4d617ad984b4cfc9ea12bcdb6bce28af0ce7ddbf",
        HLoader = "2fe5570b2089b3d47089e26a8196c2fcdea05b1d2cdad8d70243b2168a1aae62", HOts = "83e0690be054fecb13802216f9f1f057f38e1eb2d201a77f7c81693a4ba7c280";
    static readonly Regex PackEntry = new Regex(@"^files/(plugins/RemasterTex(Ar)?/[0-9a-f]{16}\.dds|movie/a_\d\d\.pac)$");

    public readonly string Game;
    public Engine(string game) { Game = Path.GetFullPath(game).TrimEnd('\\'); }

    // progress, read by the window on a timer
    public volatile Stage Stage = Stage.Checking;
    public volatile string Item = "";
    public volatile bool CanCancel = true;
    public string KeptFiles = "";
    long done, total = 1, netDone, netTotal;
    public double Fraction { get { return Math.Min(1.0, Interlocked.Read(ref done) / (double)Math.Max(1, Interlocked.Read(ref total))); } }
    public long NetDone { get { return Interlocked.Read(ref netDone); } }
    public long NetTotal { get { return Interlocked.Read(ref netTotal); } }

    // ---- the packs that are published with the release
    static Pack[] packs;
    public static Pack[] Packs
    {
        get
        {
            if (packs == null)
                packs = Encoding.UTF8.GetString(Res("packs.txt")).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('|'))
                    .Select(a => new Pack { Group = a[0], File = a[1], Size = long.Parse(a[2]), Unpacked = long.Parse(a[3]), Sha = a[4] }).ToArray();
            return packs;
        }
    }
    public static byte[] Res(string name)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) { var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
    }
    public static Dictionary<string, byte[]> Payload()
    {
        var d = new Dictionary<string, byte[]>();
        using (var z = new ZipArchive(new MemoryStream(Res("payload.zip")), ZipArchiveMode.Read))
            foreach (var e in z.Entries) { if (e.FullName.EndsWith("/")) continue; using (var s = e.Open()) { var m = new MemoryStream(); s.CopyTo(m); d[e.FullName] = m.ToArray(); } }
        return d;
    }

    // ---- small helpers
    static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
    static SHA256 Sha() { return new SHA256CryptoServiceProvider(); }
    static string HashBytes(byte[] b) { using (var s = Sha()) return Hex(s.ComputeHash(b)); }
    static string HashFile(string p) { if (!File.Exists(p)) return ""; using (var f = File.OpenRead(p)) using (var s = Sha()) return Hex(s.ComputeHash(f)); }
    string G(string rel) { return Path.Combine(Game, rel); }
    string B(string rel) { return Path.Combine(Game, BK, "files", rel); }
    string Manifest { get { return Path.Combine(Game, BK, "manifest.txt"); } }
    string Info { get { return Path.Combine(Game, BK, "setup.txt"); } }
    static void MakeDir(string p) { Directory.CreateDirectory(Path.GetDirectoryName(p)); }

    public static string FindGame()
    {
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            try
            {
                using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var k = hk.OpenSubKey(@"SOFTWARE\GOG.com\Games\1141086411"))
                {
                    var p = k == null ? null : k.GetValue("path") as string;
                    if (!string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, Exe))) return p;
                }
            }
            catch (Exception) { }
        return null;
    }
    public static State Look(string game)
    {
        if (string.IsNullOrEmpty(game) || !File.Exists(Path.Combine(game, Exe))) return State.NoGame;
        if (!File.Exists(Path.Combine(game, BK, "manifest.txt"))) return State.Clean;
        try { var i = Path.Combine(game, BK, "setup.txt"); if (File.Exists(i) && File.ReadAllText(i).Contains("state=installing")) return State.Partial; } catch (IOException) { }
        return State.Installed;
    }
    public static bool GameRunning() { return Process.GetProcessesByName("SILENT HILL 4").Length > 0; }

    void CheckCommon()
    {
        if (GameRunning()) throw new SetupError("اللعبة مفتوحة. أغلقها ثم حاول مرة ثانية.", "The game is running. Close it and try again.");
        if (!File.Exists(G(Exe))) throw new SetupError("هذا ليس مجلد Silent Hill 4.", "This is not the Silent Hill 4 folder.");
        try { var t = G("sh4setup_" + Guid.NewGuid().ToString("N") + ".tmp"); File.WriteAllText(t, ""); File.Delete(t); }
        catch (UnauthorizedAccessException) { throw new SetupError("ويندوز يمنع الكتابة في مجلد اللعبة. شغّل البرنامج كمسؤول.", "Windows does not allow writing to the game folder. Run this program as administrator.", true); }
    }

    // ---- install
    public void Install(ICollection<string> groups, CancellationToken ct)
    {
        Stage = Stage.Checking; CheckCommon();
        var eh = HashFile(G(Exe));
        if (eh != HExe && eh != HExeNew) throw new SetupError("نسخة اللعبة مختلفة. المود يعمل على نسخة GOG الحالية بملف تشغيل غير معدّل. لم يتغير أي ملف.", "Unsupported game version: the unmodified GOG executable is needed. Nothing was changed.");
        if (HashFile(G(@"data\fontdata_kr.bin")) != HKr) throw new SetupError("الملف data\\fontdata_kr.bin مختلف عن الأصل. أصلح اللعبة من GOG Galaxy ثم حاول مرة ثانية.", "data\\fontdata_kr.bin is not the original. Repair the game in GOG Galaxy and try again.");
        bool again = File.Exists(Manifest);
        if (!again)
        {
            var d = HashFile(G("d3d8.dll"));
            if (d != HD3d && !(d == HLoader && HashFile(G("ori_d3d8.dll")) == HD3d)) throw new SetupError("الملف d3d8.dll في مجلد اللعبة يخص مودًا آخر. أزل ذلك المود أو أصلح اللعبة من GOG Galaxy. لم يتغير أي ملف.", "d3d8.dll belongs to another mod. Remove that mod or repair the game in GOG Galaxy. Nothing was changed.");
        }
        var want = Packs.Where(p => groups.Contains(p.Group)).ToArray();
        var payload = Payload(); var pay = payload.Where(k => k.Key.StartsWith("files/")).ToArray();
        long unpack = want.Sum(p => p.Unpacked) + pay.Sum(k => (long)k.Value.Length);

        // what has to come from the internet
        var local = new Dictionary<Pack, string>();
        foreach (var p in want) { var f = Path.Combine(Beside, p.File); if (File.Exists(f) && new FileInfo(f).Length == p.Size) local[p] = f; }
        long net = 0;
        foreach (var p in want) if (!local.ContainsKey(p)) net += p.Size - Math.Min(p.Size, Have(p.File));
        CheckSpace(net, unpack);
        netTotal = want.Where(p => !local.ContainsKey(p)).Sum(p => p.Size);
        // weights: a downloaded byte 1, a checked byte 1/16, an unpacked byte 1/8
        Interlocked.Exchange(ref total, netTotal + want.Sum(p => p.Size) / 16 + unpack / 8 + 1);

        Stage = Stage.Zealot; var z = Zealot(ct);
        var open = new List<FileStream>();
        try
        {
            foreach (var p in want)
            {
                string path; FileStream f = null;
                if (local.TryGetValue(p, out path)) { f = Verified(path, p, ct); if (f == null) { Interlocked.Add(ref netTotal, p.Size); Interlocked.Add(ref total, p.Size); } }
                for (int t = 0; f == null; t++)
                {
                    if (t == 2) throw new SetupError("الملف " + p.File + " يصل تالفًا كل مرة. حاول لاحقًا. لم يتغير أي ملف في اللعبة.", p.File + " keeps arriving damaged. Try again later. Nothing was changed in the game.");
                    path = Path.Combine(Cache, p.File);
                    Stage = Stage.Downloading; Item = p.File; long before = done, nb = netDone;
                    Download(BaseUrl + p.File, path, p.Size, ct);
                    f = Verified(path, p, ct);
                    if (f == null) { File.Delete(path); Interlocked.Exchange(ref done, before); Interlocked.Exchange(ref netDone, nb); }
                }
                open.Add(f);
            }
            ct.ThrowIfCancellationRequested();
            CanCancel = false;                         // from here on the game files change
            if (GameRunning()) throw new SetupError("اللعبة مفتوحة. أغلقها ثم حاول مرة ثانية.", "The game is running. Close it and try again.");
            Stage = Stage.Installing; Item = "";
            if (again) RemoveFiles(null);
            try
            {
                Directory.CreateDirectory(G(BK)); File.WriteAllText(Manifest, "");
                WriteInfo("installing", groups); Apply(z, payload, pay, open); WriteInfo("installed", groups);
            }
            catch (Exception e)
            {
                Stage = Stage.RollingBack;
                try { RemoveFiles(null); }
                catch (Exception r) { throw new SetupError("حدث خطأ، ولم ينجح إرجاع بعض الملفات. افتح البرنامج مرة ثانية واضغط «إزالة المود».\n" + Inner(r), "Something went wrong and some files could not be put back. Open this program again and choose Remove.\n" + Inner(r)); }
                throw new SetupError("حدث خطأ أثناء التركيب، ورجعت ملفات اللعبة كما كانت.\n" + Inner(e), "Something went wrong; all game files were put back.\n" + Inner(e));
            }
        }
        finally { foreach (var f in open) f.Dispose(); }
        foreach (var p in want) TryDelete(Path.Combine(Cache, p.File));
        TryDelete(Path.Combine(Cache, "zealot_v1.2.rar"));
        try { if (Directory.Exists(Cache) && !Directory.EnumerateFileSystemEntries(Cache).Any()) { Directory.Delete(Cache); var up = Path.GetDirectoryName(Cache); if (!Directory.EnumerateFileSystemEntries(up).Any()) Directory.Delete(up); } } catch (IOException) { }
        Interlocked.Exchange(ref done, total); Stage = Stage.Done;
    }
    static string Inner(Exception e) { var a = e as AggregateException; if (a != null) e = a.Flatten().InnerException; return e.Message; }
    static void TryDelete(string p) { try { if (File.Exists(p)) File.Delete(p); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    void WriteInfo(string state, IEnumerable<string> groups) { File.WriteAllText(Info, "state=" + state + "\r\nversion=" + Version + "\r\npacks=" + string.Join(",", groups) + "\r\n"); }
    static long Have(string file)
    {
        foreach (var x in new[] { "", ".part" }) { var f = new FileInfo(Path.Combine(Cache, file + x)); if (f.Exists) return f.Length; }
        return 0;
    }
    void CheckSpace(long net, long unpack)
    {
        Func<string, string> root = p => Path.GetPathRoot(Path.GetFullPath(p)).ToUpperInvariant();
        var need = new Dictionary<string, long>(); string a = root(Cache), b = root(Game);
        need[a] = net + 50000000; long x; need.TryGetValue(b, out x); need[b] = x + unpack + 200000000;
        foreach (var k in need)
        {
            if (k.Key.StartsWith(@"\\")) continue;
            long free = new DriveInfo(k.Key).AvailableFreeSpace;
            if (free < k.Value) throw new SetupError(string.Format("المساحة غير كافية على القرص {0} تحتاج {1:0.0} جيجا فاضية، والموجود {2:0.0}. لم يتغير أي ملف.", k.Key, k.Value / 1e9, free / 1e9), string.Format("Not enough free space on {0} You need {1:0.0} GB, {2:0.0} GB is free. Nothing was changed.", k.Key, k.Value / 1e9, free / 1e9));
        }
    }

    // ---- downloads: resumed after a stop, checked against the published hash
    void Download(string url, string path, long size, CancellationToken ct)
    {
        Directory.CreateDirectory(Cache);
        if (File.Exists(path)) { if (new FileInfo(path).Length == size) { Interlocked.Add(ref netDone, size); Interlocked.Add(ref done, size); return; } File.Delete(path); }
        string part = path + ".part"; long counted = 0; int fails = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            long at = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (size > 0 && at > size) { File.Delete(part); at = 0; }
            Count(at - counted); counted = at;
            if (size > 0 && at == size) break;
            try
            {
                var rq = (HttpWebRequest)WebRequest.Create(url); rq.UserAgent = "SH4-Mod-Setup/" + Version; rq.Timeout = 30000; rq.ReadWriteTimeout = 30000;
                if (at > 0) rq.AddRange(at);
                using (ct.Register(rq.Abort))
                using (var rs = (HttpWebResponse)rq.GetResponse())
                using (var s = rs.GetResponseStream())
                {
                    bool resumed = at > 0 && rs.StatusCode == HttpStatusCode.PartialContent && (rs.Headers["Content-Range"] ?? "").StartsWith("bytes " + at + "-");
                    if (!resumed) { Count(-counted); counted = 0; }
                    using (var f = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20))
                    {
                        var b = new byte[1 << 18]; int n;
                        while ((n = s.Read(b, 0, b.Length)) > 0)
                        {
                            f.Write(b, 0, n); Count(n); counted += n; fails = 0; ct.ThrowIfCancellationRequested();
                            if (size > 0 && counted > size) throw new IOException("unexpected size");
                        }
                    }
                }
                if (size <= 0 || counted == size) break;
                throw new IOException("connection closed early");
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e)
            {
                ct.ThrowIfCancellationRequested();
                if (!(e is WebException) && !(e is IOException)) throw;
                if (e is IOException && !(e is WebException) && IsDiskFull(e)) throw new SetupError("امتلأ القرص أثناء التحميل. لم يتغير أي ملف في اللعبة.", "The disk is full. Nothing was changed in the game.");
                if (e.Message == "unexpected size") File.Delete(part);
                if (++fails >= 5) throw new SetupError("انقطع الاتصال أثناء التحميل. تأكد من الإنترنت ثم حاول مرة ثانية، وسيكمل من حيث توقف. لم يتغير أي ملف في اللعبة.\n" + e.Message, "The download stopped. Check your connection and try again; it continues from where it stopped. Nothing was changed in the game.\n" + e.Message);
                ct.WaitHandle.WaitOne(RetryDelay * fails);
            }
        }
        File.Move(part, path);
    }
    static bool IsDiskFull(Exception e) { int c = e.HResult & 0xFFFF; return c == 112 || c == 39; }
    void Count(long n) { if (!counting) return; Interlocked.Add(ref netDone, n); Interlocked.Add(ref done, n); }
    bool counting = true;

    // returns the file held open, so what was checked is exactly what gets installed; null if it is not the published file
    FileStream Verified(string path, Pack p, CancellationToken ct)
    {
        Stage = Stage.Verifying; Item = p.File;
        var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20); bool ok = false; long before = done;
        try
        {
            using (var s = Sha())
            {
                var b = new byte[1 << 20]; int n; long rest = 0;
                while ((n = f.Read(b, 0, b.Length)) > 0) { ct.ThrowIfCancellationRequested(); s.TransformBlock(b, 0, n, null, 0); rest += n; Interlocked.Add(ref done, rest / 16); rest %= 16; }
                s.TransformFinalBlock(b, 0, 0); ok = Hex(s.Hash) == p.Sha;
            }
            if (!ok) Interlocked.Exchange(ref done, before);
            f.Position = 0; return ok ? f : null;
        }
        finally { if (!ok) f.Dispose(); }
    }

    // ---- Zealot's Camera Mod: never bundled, fetched from its author's page after the player agrees
    class ZealotFiles { public byte[] Loader, Ots, Config; }
    ZealotFiles ReadZealot(string dir)
    {
        string a = Path.Combine(dir, "d3d8.dll"), b = Path.Combine(dir, @"plugins\OTSMod.dll"), c = Path.Combine(dir, @"plugins\OTSMod\config");
        if (!File.Exists(c) || HashFile(a) != HLoader || HashFile(b) != HOts) return null;
        return new ZealotFiles { Loader = File.ReadAllBytes(a), Ots = File.ReadAllBytes(b), Config = File.ReadAllBytes(c) };
    }
    ZealotFiles Zealot(CancellationToken ct)
    {
        var z = ReadZealot(Game); if (z != null) return z;
        string rar = null, cached = Path.Combine(Cache, "zealot_v1.2.rar");
        foreach (var d in new[] { Beside, Path.Combine(Beside, "zealot") })
            if (rar == null && Directory.Exists(d)) rar = Directory.GetFiles(d, "*.rar").FirstOrDefault(f => new FileInfo(f).Length < 20000000 && HashFile(f) == ZSha);
        if (rar == null && HashFile(cached) == ZSha) rar = cached;
        if (rar == null)
        {
            TryDelete(cached); TryDelete(cached + ".part"); counting = false;
            try { Download(ZUrl, cached, 0, ct); } finally { counting = true; }
            if (HashFile(cached) != ZSha) { TryDelete(cached); throw new SetupError("ملف مود الكاميرا Zealot في صفحة صاحبه تغيّر عن النسخة المطلوبة (v1.2). لم يتغير أي ملف في اللعبة.", "Zealot's Camera Mod on its author's page is not the expected v1.2 file. Nothing was changed in the game."); }
            rar = cached;
        }
        var tar = Path.Combine(Environment.SystemDirectory, "tar.exe"); var tmp = Path.Combine(Path.GetTempPath(), "sh4z_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            if (File.Exists(tar))
                using (var p = Process.Start(new ProcessStartInfo(tar, "-xf \"" + rar + "\" -C \"" + tmp + "\"") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit();
            foreach (var d in new[] { tmp }.Concat(Directory.GetDirectories(tmp, "*", SearchOption.AllDirectories))) { z = ReadZealot(d); if (z != null) return z; }
        }
        finally { try { Directory.Delete(tmp, true); } catch (IOException) { } }
        throw new SetupError("لم ينجح فك ضغط مود الكاميرا Zealot. حدّث ويندوز، أو ثبّت مود Zealot v1.2 بنفسك في مجلد اللعبة ثم حاول مرة ثانية.", "Could not unpack Zealot's Camera Mod. Update Windows, or install Zealot v1.2 into the game folder yourself and try again.");
    }

    // ---- writing into the game folder; one manifest line per file, written before the file is touched: A = added, C = changed
    readonly object gate = new object();
    void Note(char kind, string rel, string hash) { lock (gate) File.AppendAllText(Manifest, kind + "|" + hash + "|" + rel + "\r\n"); }
    void Prepare(string rel, string hash)
    {
        if (File.Exists(G(rel))) { MakeDir(B(rel)); File.Copy(G(rel), B(rel), true); Note('C', rel, hash); } else { Note('A', rel, hash); MakeDir(G(rel)); }
    }
    void PutBytes(string rel, byte[] b) { var h = HashBytes(b); if (HashFile(G(rel)) == h) return; Prepare(rel, h); File.WriteAllBytes(G(rel), b); }
    void SetIni(string rel, IEnumerable<string> pairs)
    {
        var l = Encoding.GetEncoding(28591); var t = l.GetString(File.ReadAllBytes(G(rel)));
        foreach (var p in pairs)
        {
            var re = new Regex("(?m)^" + Regex.Escape(p.Split('=')[0]) + "=[^\r\n]*");
            if (re.Matches(t).Count != 1) throw new IOException(rel + " has no single line for " + p.Split('=')[0]);
            t = re.Replace(t, p);
        }
        PutBytes(rel, l.GetBytes(t));
    }
    void Apply(ZealotFiles z, Dictionary<string, byte[]> payload, KeyValuePair<string, byte[]>[] pay, List<FileStream> open)
    {
        if (HashFile(G("d3d8.dll")) == HD3d) PutBytes("ori_d3d8.dll", File.ReadAllBytes(G("d3d8.dll")));
        PutBytes("d3d8.dll", z.Loader); PutBytes(@"plugins\OTSMod.dll", z.Ots);
        // camera defaults: on, better aim camera, sensitivity 170
        var c = (byte[])z.Config.Clone(); var text = Encoding.ASCII.GetString(c);
        foreach (var v in new[] { Tuple.Create("ENAB", BitConverter.GetBytes(1)), Tuple.Create("EGMP", BitConverter.GetBytes(1)), Tuple.Create("CAST", BitConverter.GetBytes(170f)) })
        {
            int i = text.IndexOf(v.Item1, StringComparison.Ordinal); if (i < 0 || i + 8 > c.Length) throw new IOException("Unexpected OTSMod config.");
            Array.Copy(v.Item2, 0, c, i + 4, 4);
        }
        PutBytes(@"plugins\OTSMod\config", c);
        // three default settings inside the executable: head motion, first person movement, resolution
        var e = File.ReadAllBytes(G(Exe));
        if (HashBytes(e) == HExe) { e[1851644] = 0; e[1851659] = 1; e[1851668] = 5; if (HashBytes(e) != HExeNew) throw new IOException("Executable patch check failed."); PutBytes(Exe, e); }
        SetIni("input.ini", Encoding.ASCII.GetString(payload["installer/pad.txt"]).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        SetIni("dxcfg.ini", new[] { "anisotropic=af_16x", "antialiasing=msaa_8x" });
        // Arabic font file: the game's own symbols from the player's copy + our Arabic letters
        byte[] part = payload["installer/arabic_font.part"], kr = File.ReadAllBytes(G(@"data\fontdata_kr.bin"));
        int mid = BitConverter.ToInt32(part, 12); var f = new byte[mid + part.Length - 32];
        Array.Copy(part, 0, f, 0, 32); Array.Copy(kr, 32, f, 32, mid - 32); Array.Copy(part, 32, f, mid, part.Length - 32); PutBytes(@"data\fontdata_ar.bin", f);
        foreach (var k in pay) { var rel = k.Key.Substring(6).Replace('/', '\\'); Prepare(rel, ""); File.WriteAllBytes(G(rel), k.Value); Interlocked.Add(ref done, k.Value.Length / 8); }
        Parallel.ForEach(open, new ParallelOptions { MaxDegreeOfParallelism = 3 }, s =>
        {
            using (var q = new ZipArchive(s, ZipArchiveMode.Read))
                foreach (var x in q.Entries)
                {
                    if (!PackEntry.IsMatch(x.FullName)) continue;
                    var rel = x.FullName.Substring(6).Replace('/', '\\'); Prepare(rel, ""); x.ExtractToFile(G(rel), true); Item = Path.GetFileName(rel); Interlocked.Add(ref done, x.Length / 8);
                }
        });
    }

    // ---- remove
    public void Uninstall()
    {
        CanCancel = false; Stage = Stage.Checking; CheckCommon();
        if (!File.Exists(Manifest)) throw new SetupError("المود غير مركّب في هذا المجلد.", "The mod is not installed in this folder.");
        Stage = Stage.Removing; RemoveFiles(n => { Interlocked.Exchange(ref total, n); }); Interlocked.Exchange(ref done, total); Stage = Stage.Done;
    }
    void RemoveFiles(Action<long> count)
    {
        var kept = new List<string>(); var L = File.ReadAllLines(Manifest); Array.Reverse(L); if (count != null) count(L.Length + 1);
        foreach (var line in L)
        {
            if (count != null) Interlocked.Increment(ref done);
            var a = line.Split(new[] { '|' }, 3); if (a.Length != 3) continue;
            string hash = a[1], rel = a[2], now = G(rel);
            if (!Path.GetFullPath(now).StartsWith(Game + "\\", StringComparison.OrdinalIgnoreCase)) continue;
            if (count != null) Item = Path.GetFileName(rel);
            if (a[0] == "A") { if (File.Exists(now)) File.Delete(now); continue; }
            if (!File.Exists(B(rel))) continue;
            // a program file that is no longer the one we wrote: a game update, leave it
            if (hash != "" && Regex.IsMatch(rel, @"\.(exe|dll)$", RegexOptions.IgnoreCase) && File.Exists(now)) { var n = HashFile(now); if (n != hash && n != HashFile(B(rel))) { kept.Add(rel); continue; } }
            MakeDir(now); File.Copy(B(rel), now, true);
        }
        foreach (var n in new[] { "RemasterAim", "RemasterArabic", "RemasterPad", "RemasterTex", "Controls2D" }) { var p = G(@"plugins\" + n + ".log"); if (File.Exists(p)) File.Delete(p); }
        foreach (var d in new[] { @"plugins\RemasterTexAr", @"plugins\RemasterTex", @"plugins\OTSMod", "plugins" }) { var p = G(d); if (Directory.Exists(p) && !Directory.EnumerateFileSystemEntries(p).Any()) Directory.Delete(p); }
        if (kept.Count == 0) Directory.Delete(G(BK), true); else { KeptFiles = string.Join(", ", kept); File.Delete(Manifest); if (File.Exists(Info)) File.Delete(Info); }
    }
}
