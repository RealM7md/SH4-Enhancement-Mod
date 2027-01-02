using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("Silent Hill 4 Enhancement Mod Setup")]
[assembly: AssemblyProduct("Silent Hill 4 Enhancement Mod")]
[assembly: AssemblyCompany("Mohammed Alzanbahi")]
[assembly: AssemblyCopyright("Mod developed by Mohammed Alzanbahi")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.6.2")]

class Setup : Window
{
    const string Page = "https://github.com/RealM7md/SH4-Enhancement-Mod";
    Grid root; Scene scene; bool ar; string game; Engine job; CancellationTokenSource stop; readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
    FontFamily ui, display; bool removing, yesRemoves, admin; double speed; long lastNet; DateTime lastAt; int chainsNow; Action redraw; FrameworkElement beforeCredits;
    T F<T>(string n) where T : class { return (T)root.FindName(n); }
    string L(string a, string e) { return ar ? a : e; }

    public Setup(string folder, bool arabic)
    {
        ar = arabic; game = folder ?? Engine.FindGame(); if (game != null) game = System.IO.Path.GetFullPath(game).TrimEnd('\\');
        var fonts = new Uri("pack://application:,,,/"); ui = new FontFamily(fonts, "./fonts/#Tajawal, Segoe UI"); display = new FontFamily(fonts, "./fonts/#Amiri, Segoe UI");
        using (var m = new MemoryStream(Engine.Res("Main.xaml"))) root = (Grid)XamlReader.Load(m);
        Title = "Silent Hill 4 Enhancement Mod"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanMinimize; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Brushes.Black; FontFamily = ui;
        // small screens: shrink the whole window instead of cutting it
        double k = Math.Min(1, Math.Min(SystemParameters.WorkArea.Width / 1000, SystemParameters.WorkArea.Height / 640)); if (k < 1) root.LayoutTransform = new ScaleTransform(k, k);
        Content = root; scene = new Scene(display); F<Grid>("Stage").Children.Add(scene); F<TextBlock>("Title").FontFamily = display;
        root.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        On("BMin", () => WindowState = WindowState.Minimized); On("BClose", Close); On("Browse", Browse); On("BInstall", StartInstall); On("BRemove", AskRemove); On("BCancel", Cancel);
        On("BYes", () => { if (admin) Elevate(); else if (yesRemoves) StartRemove(); else Close(); }); On("BBack", GoHome); On("BLang", () => { ar = !ar; Words(); });
        On("BPage", () => Process.Start(Page)); On("BCredits", () => { beforeCredits = new[] { "Home", "Note" }.Select(n => F<FrameworkElement>(n)).FirstOrDefault(x => x.Visibility == Visibility.Visible); if (beforeCredits != null) Show("Credits"); }); On("BCreditsBack", () => Show(beforeCredits.Name));
        foreach (var n in new[] { "CArabic", "CHd", "CZealot" }) { F<CheckBox>(n).Checked += (s, e) => Home(); F<CheckBox>(n).Unchecked += (s, e) => Home(); }
        timer.Tick += (s, e) => Progress();
        Closing += (s, e) => { if (job == null) return; if (!job.CanCancel) { e.Cancel = true; F<TextBlock>("WNote").Text = L("لحظات ويخلص. الإغلاق الآن يترك ملفات اللعبة ناقصة.", "Almost done. Closing now would leave the game files incomplete."); } else stop.Cancel(); };
        Words(); GoHome();
    }
    void On(string n, Action a) { F<Button>(n).Click += (s, e) => a(); }
    void Show(string p) { foreach (var n in new[] { "Home", "Work", "Note", "Credits" }) F<FrameworkElement>(n).Visibility = n == p ? Visibility.Visible : Visibility.Collapsed; F<Button>("BCredits").Visibility = p == "Work" || p == "Credits" ? Visibility.Collapsed : Visibility.Visible; }

    static string Size(long b, bool ar) { return b >= 1000000000 ? (b / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + (ar ? " جيجا" : " GB") : Math.Max(1, b / 1000000) + (ar ? " ميجا" : " MB"); }
    static long Net(string g) { return Engine.Packs.Where(p => p.Group == g).Sum(p => p.Size); }
    UIElement Option(string head, string text, string size)
    {
        var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var s = new StackPanel(); s.Children.Add(new TextBlock { Text = head, FontSize = 17, Foreground = (Brush)root.FindResource("Bone") }); s.Children.Add(new TextBlock { Text = text, FontSize = 13.5, Foreground = (Brush)root.FindResource("Soft"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) }); g.Children.Add(s);
        var z = new TextBlock { Text = size, FontSize = 14, Foreground = (Brush)root.FindResource("Soft"), Margin = new Thickness(14, 2, 0, 0) }; Grid.SetColumn(z, 1); g.Children.Add(z); return g;
    }
    void Words()
    {
        root.FlowDirection = ar ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; root.Language = XmlLanguage.GetLanguage(ar ? "ar-SA" : "en-US");
        scene.Place(ar, L("\u200Fلا تخرج!!\u200F", "Don't go\nout!!"));
        F<StackPanel>("Chrome").HorizontalAlignment = HorizontalAlignment.Right; F<StackPanel>("Chrome").FlowDirection = ar ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        F<TextBlock>("Title").Text = L("سايلنت هيل 4: الغرفة", "Silent Hill 4: The Room"); F<TextBlock>("Title").FontSize = ar ? 46 : 41;
        F<TextBlock>("Sub").Text = L("مود التحسين، الإصدار " + Engine.Version, "Enhancement Mod, version " + Engine.Version); F<TextBlock>("By").Text = L("المود من تطوير محمد الزنبحي", "Mod developed by Mohammed Alzanbahi");
        F<CheckBox>("CBase").Content = Option(L("المود الأساسي", "The mod itself"), L("الكاميرا والتحكم والقوائم والنصوص العربية", "Camera, controls, Arabic menus and text"), L("داخل البرنامج", "Included"));
        F<CheckBox>("CArabic").Content = Option(L("الصور والأفلام العربية", "Arabic images and movies"), L("الخرائط واللوحات والأفلام التي فيها كتابة", "Maps, signs and movies that contain writing"), Size(Net("arabic"), ar));
        F<CheckBox>("CHd").Content = Option(L("الصور عالية الدقة", "HD textures"), L("2871 صورة أوضح 4 مرات، وتأخذ 8.2 جيجا بعد التركيب", "2871 textures upscaled 4x, 8.2 GB once installed"), Size(Net("hd"), ar));
        F<CheckBox>("CZealot").Content = Option(L("أوافق على تحميل مود الكاميرا Zealot v1.2", "Download Zealot's Camera Mod v1.2"), L("مطلوب. مود مجاني منفصل، يأتي من صفحة صاحبه على GitHub", "Required. A separate free mod, from its author's GitHub page"), L("0.5 ميجا", "0.5 MB"));
        F<Button>("Browse").Content = L("اختيار", "Choose"); F<Button>("BCancel").Content = L("إلغاء", "Cancel"); F<Button>("BCreditsBack").Content = L("رجوع", "Back");
        F<Button>("BCredits").Content = L("الحقوق والتراخيص", "Credits and licenses"); F<Button>("BPage").Content = L("صفحة المود", "Mod page"); F<Button>("BLang").Content = ar ? "English" : "العربية";
        AutomationProperties.SetName(F<Button>("BMin"), L("تصغير", "Minimize")); AutomationProperties.SetName(F<Button>("BClose"), L("إغلاق", "Close"));
        F<TextBlock>("CText").Text = L(
            "المود من تطوير محمد الزنبحي.\n\nمود الكاميرا Zealot Camera Mod من zealottormunds، ويُحمَّل من صفحته.\nControls2D 1.1 من andrewjose، بترخيص MIT.\nملاحظات اختيار الهدف من مشروع Drgwan.\nالخطوط: Tajawal وAmiri وNoto Naskh Arabic، بترخيص SIL OFL 1.1.\nتكبير الصور: Real-ESRGAN.\n\nأُنجز الكود والترجمة وتعديل الصور والأفلام باستخدام Claude من Anthropic، بإشراف محمد الزنبحي وتجربته داخل اللعبة.\n\nمود معجبين مجاني وغير رسمي، ولا علاقة له بشركة Konami. اللعبة الأصلية مطلوبة.",
            "Mod developed by Mohammed Alzanbahi.\n\nZealot Camera Mod by zealottormunds, downloaded from its author's page.\nControls2D 1.1 by andrewjose, MIT license.\nTarget selection notes from Drgwan's project.\nFonts: Tajawal, Amiri and Noto Naskh Arabic, SIL OFL 1.1.\nTexture upscaling: Real-ESRGAN.\n\nThe code, the translation and the image and movie edits were made with Claude by Anthropic, directed and tested in game by Mohammed Alzanbahi.\n\nFree, unofficial fan mod, not affiliated with Konami. The original game is required.");
        if (F<TextBlock>("CLegal").Text == "") F<TextBlock>("CLegal").Text = string.Join("\n\n\n", Engine.Payload().Where(k => k.Key.StartsWith("licenses/") || k.Key == "LICENSE").Select(k => System.IO.Path.GetFileName(k.Key) + "\n\n" + Encoding.UTF8.GetString(k.Value)));
        Home(); if (redraw != null) redraw();
    }

    // ---- home
    void GoHome()
    {
        job = null; redraw = null; admin = false; var s = Engine.Look(game); Show("Home");
        if (s == State.Installed) try { var i = System.IO.Path.Combine(game, Engine.BK, "setup.txt"); if (File.Exists(i)) { var t = File.ReadAllText(i); F<CheckBox>("CArabic").IsChecked = t.Contains("arabic"); F<CheckBox>("CHd").IsChecked = t.Contains("hd"); } } catch (IOException) { }
        Home(); scene.Chained(s == State.Installed ? 0 : scene.Count, true); scene.Open(s == State.Installed ? 1 : 0, true);
    }
    List<string> Groups() { var g = new List<string>(); if (F<CheckBox>("CArabic").IsChecked == true) g.Add("arabic"); if (F<CheckBox>("CHd").IsChecked == true) g.Add("hd"); return g; }
    void Home()
    {
        var s = Engine.Look(game); bool on = s == State.Installed, half = s == State.Partial, none = s == State.NoGame, agree = F<CheckBox>("CZealot").IsChecked == true;
        F<TextBlock>("Status").Text = none ? L("لم أجد اللعبة. اختر ملف تشغيلها", "Game not found. Choose its program file") : half ? L("التركيب السابق لم يكتمل", "The last installation did not finish") : on ? L("المود مركّب", "The mod is installed") : L("وجدت اللعبة", "Game found");
        F<TextBlock>("Where").Text = none ? "SILENT HILL 4.exe" : game; F<TextBlock>("Where").TextAlignment = ar ? TextAlignment.Right : TextAlignment.Left; F<TextBlock>("Where").ToolTip = game;
        long net = Groups().Sum(g => Net(g)) + 500000;
        F<Button>("BInstall").Content = (on || half ? L("إعادة التركيب", "Reinstall") : L("تركيب المود", "Install")); F<Button>("BInstall").IsEnabled = !none && agree;
        F<Button>("BInstall").Style = (Style)root.FindResource(on ? "Quiet" : "Main"); F<Button>("BRemove").Style = (Style)root.FindResource(on ? "Main" : "Quiet"); F<Button>("BRemove").Content = L("إزالة المود", "Remove the mod"); F<Button>("BRemove").Visibility = on || half ? Visibility.Visible : Visibility.Collapsed;
        F<TextBlock>("Hint").Text = none ? L("المود يعمل على نسخة GOG فقط.", "The mod works with the GOG version only.") : !agree ? L("للتركيب، وافق على تحميل مود الكاميرا أولًا.", "To install, agree to the camera mod download first.") : L("حجم التحميل: " + Size(net, true) + ". ملفات الحفظ لا تتغير.", "Download size: " + Size(net, false) + ". Your saves are not touched.");
    }
    void Browse()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "SILENT HILL 4.exe|SILENT HILL 4.exe", Title = L("اختر ملف SILENT HILL 4.exe من مجلد اللعبة", "Choose SILENT HILL 4.exe in the game folder") };
        if (Directory.Exists(game)) d.InitialDirectory = game;
        if (d.ShowDialog(this) == true) { game = System.IO.Path.GetDirectoryName(d.FileName); GoHome(); }
    }

    // ---- work
    void Begin(bool remove)
    {
        removing = remove; job = new Engine(game); stop = new CancellationTokenSource(); speed = 0; lastNet = 0; lastAt = DateTime.UtcNow; redraw = Progress; F<TextBlock>("WNote").Text = "";
        if (!remove) { scene.Open(0, false); scene.Chained(scene.Count, false); chainsNow = scene.Count; } else { scene.Open(0, false); chainsNow = 0; }
        Show("Work"); Progress(); timer.Start();
    }
    void StartInstall() { var g = Groups(); Begin(false); var j = job; var t = stop.Token; Run(() => j.Install(g, t)); }
    void StartRemove() { Begin(true); var j = job; Run(j.Uninstall); }
    async void Run(Action a)
    {
        Exception err = null; var j = job;
        try { await Task.Factory.StartNew(a, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default); } catch (Exception e) { err = e; }
        timer.Stop(); bool cancelled = stop.IsCancellationRequested && !(err is SetupError) && err != null; job = null;
        if (cancelled) { GoHome(); return; }
        if (err == null)
        {
            scene.Chained(removing ? scene.Count : 0, false); scene.Open(removing ? 0 : 1, false); var kept = j.KeptFiles;
            if (!removing) Result(() => Say(L("تم التركيب، والباب مفتوح", "Installed. The door is open"), L("شغّل اللعبة من مكانها المعتاد.\nللعربية: Settings، ثم الصفحة الثالثة، ثم Language.\nلإزالة المود، افتح هذا البرنامج مرة ثانية.", "Start the game the way you always do.\nFor Arabic: Settings, third page, Language.\nTo remove the mod, open this program again."), L("إغلاق", "Close"), L("الرئيسية", "Home")));
            else Result(() => Say(L("تمت إزالة المود", "The mod is removed"), L("رجعت ملفات اللعبة كما كانت، وملفات الحفظ لم تتغير.", "The game files are back as they were. Your saves were not touched.") + (kept == "" ? "" : "\n" + L("ملفات تغيّرت بعد التركيب فتركتها كما هي: ", "Left alone because they changed after installing: ") + kept), L("إغلاق", "Close"), L("الرئيسية", "Home")));
            return;
        }
        var x = err as SetupError; var st = Engine.Look(game); scene.Chained(st == State.Installed ? 0 : scene.Count, false); scene.Open(0, false); bool rm = removing;
        string more = x != null ? null : err.Message;
        Result(() => { admin = x != null && x.Admin; Say(rm ? L("لم تكتمل الإزالة", "The mod was not removed") : L("لم يكتمل التركيب", "The mod was not installed"), x != null ? L(x.Ar, x.En) : more, admin ? L("التشغيل كمسؤول", "Run as administrator") : L("إغلاق", "Close"), L("رجوع", "Back")); });
    }
    void Result(Action a) { yesRemoves = false; redraw = a; a(); }
    void Say(string head, string text, string yes, string back) { F<TextBlock>("NTitle").Text = head; F<TextBlock>("NText").Text = text; F<Button>("BYes").Content = yes; F<Button>("BBack").Content = back; Show("Note"); }
    void AskRemove()
    {
        yesRemoves = true; admin = false;
        redraw = () => Say(L("إزالة المود؟", "Remove the mod?"), L("إذا كانت لغة اللعبة عربية، فافتح اللعبة أولًا وأرجعها إلى English، ثم أغلقها.\nبعدها ترجع ملفات اللعبة كما كانت قبل المود.", "If the game is set to Arabic, open it first, switch it back to English and close it.\nThe game files then go back to how they were before the mod."), L("إزالة المود", "Remove the mod"), L("رجوع", "Back")); redraw();
    }
    void Cancel() { if (job != null && job.CanCancel) { stop.Cancel(); F<Button>("BCancel").IsEnabled = false; } }
    void Elevate()
    {
        try { Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--game \"" + game + "\" --lang " + (ar ? "ar" : "en") + " --wait " + Process.GetCurrentProcess().Id) { Verb = "runas", UseShellExecute = true }); Close(); } catch (System.ComponentModel.Win32Exception) { }
    }
    void Progress()
    {
        var j = job; if (j == null) return; double f = j.Fraction; var s = j.Stage;
        F<TextBlock>("WStage").Text = s == Stage.Checking ? L("أفحص ملفات اللعبة", "Checking the game files") : s == Stage.Zealot ? L("أجهّز مود الكاميرا", "Getting the camera mod") : s == Stage.Downloading ? L("أحمّل ملفات المود", "Downloading the mod files") : s == Stage.Verifying ? L("أتأكد من سلامة الملفات", "Checking the downloads") : s == Stage.Installing ? L("أركّب المود", "Installing the mod") : s == Stage.RollingBack ? L("حدث خطأ، أرجع الملفات كما كانت", "Something went wrong, putting files back") : s == Stage.Removing ? L("أزيل المود وأرجع الملفات", "Removing the mod") : L("انتهى", "Done");
        F<TextBlock>("WItem").Text = j.Item; F<TextBlock>("WItem").TextAlignment = ar ? TextAlignment.Right : TextAlignment.Left; F<Rectangle>("Bar").Width = 488 * f; F<TextBlock>("WPercent").Text = (int)(f * 100) + "%"; F<TextBlock>("WPercent").TextAlignment = ar ? TextAlignment.Right : TextAlignment.Left;
        var now = DateTime.UtcNow; double dt = (now - lastAt).TotalSeconds; if (dt >= 0.5) { double v = Math.Max(0, j.NetDone - lastNet) / dt; speed = speed == 0 ? v : speed * 0.8 + v * 0.2; lastNet = j.NetDone; lastAt = now; }
        string t = ""; if (s == Stage.Downloading) { t = Size(j.NetDone, ar) + L(" من ", " of ") + Size(j.NetTotal, ar); if (speed > 50000) { double left = (j.NetTotal - j.NetDone) / speed / 60; t += L("، باقي ", ", ") + (left < 1 ? L("أقل من دقيقة", "under a minute left") : L("نحو " + Math.Ceiling(left) + " دقيقة", "about " + Math.Ceiling(left) + " min left")); } }
        F<TextBlock>("WSpeed").Text = t; var c = F<Button>("BCancel"); c.Visibility = j.CanCancel ? Visibility.Visible : Visibility.Collapsed; c.IsEnabled = !stop.IsCancellationRequested;
        if (j.CanCancel) F<TextBlock>("WNote").Text = s == Stage.Downloading ? L("تقدر تلغي وتكمل لاحقًا من حيث توقف التحميل.", "You can cancel and continue later from where it stopped.") : ""; else if (s == Stage.Installing && F<TextBlock>("WNote").Text.Length > 0 && f < 0.02) F<TextBlock>("WNote").Text = "";
        int want = removing ? (int)(f * scene.Count) : scene.Count - (int)(f * scene.Count); if (s != Stage.RollingBack && (removing ? want > chainsNow : want < chainsNow)) { chainsNow = want; scene.Chained(want, false); }
    }

    // ---- start
    static bool Arabic() { try { if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" || CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "ar") return true; foreach (CultureInfo c in InputLanguageManager.Current.AvailableInputLanguages) if (c.TwoLetterISOLanguageName == "ar") return true; } catch (Exception) { } return false; }
    [STAThread]
    static int Main(string[] a)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; ServicePointManager.DefaultConnectionLimit = 8;
        Func<string, string> arg = n => { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; };
#if TEST
        if (arg("--base") != null) Engine.BaseUrl = arg("--base"); if (arg("--zurl") != null) Engine.ZUrl = arg("--zurl"); if (arg("--cache") != null) Engine.Cache = arg("--cache"); if (arg("--beside") != null) Engine.Beside = arg("--beside"); Engine.RetryDelay = 50;
        if (a.Length > 0 && a[0] == "engine") return Headless(a[1], arg);
#endif
        int pid; if (int.TryParse(arg("--wait") ?? "", out pid)) try { Process.GetProcessById(pid).WaitForExit(5000); } catch (ArgumentException) { }
        bool first; using (new Mutex(true, "SH4EnhancementModSetup" + (arg("--id") ?? ""), out first))
        {
            if (!first) { MessageBox.Show("البرنامج مفتوح.\nThis program is already open.", "Silent Hill 4 Enhancement Mod"); return 1; }
            var app = new Application(); var w = new Setup(arg("--game"), arg("--lang") == null ? Arabic() : arg("--lang") == "ar");
            app.DispatcherUnhandledException += (s, e) => { e.Handled = true; MessageBox.Show(e.Exception.Message, "Silent Hill 4 Enhancement Mod"); };
#if TEST
            if (arg("--shots") != null) w.Loaded += (s, e) => w.Script(arg("--shots"), arg("--do") ?? "home");
#endif
            return app.Run(w);
        }
    }
#if TEST
    static int Headless(string mode, Func<string, string> arg)
    {
        var e = new Engine(arg("--game")); var c = new CancellationTokenSource(); long stopAt = long.Parse(arg("--stop") ?? "0"); string outp = arg("--out"); double low = 0; bool back = false;
        var w = new Timer(_ => { var f = e.Fraction; if (f < low - 1e-9) back = true; low = f; if (stopAt > 0 && e.NetDone >= stopAt) c.Cancel(); }, null, 0, 5); int code = 0; string t = "OK";
        try { if (mode == "install") e.Install((arg("--packs") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), c.Token); else e.Uninstall(); }
        catch (SetupError x) { code = 1; t = x.En; } catch (OperationCanceledException) { code = 2; t = "cancelled"; } catch (Exception x) { code = 3; t = x.ToString(); }
        w.Dispose(); File.WriteAllText(outp, t + "\nfraction=" + e.Fraction + " backwards=" + back + " net=" + e.NetDone + " kept=" + e.KeptFiles); return code;
    }
    string shots; int shot;
    void Shot(string n) { var b = new RenderTargetBitmap(1000, 640, 96, 96, PixelFormats.Pbgra32); b.Render(root); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create(System.IO.Path.Combine(shots, (shot++).ToString("00") + "_" + n + ".png"))) p.Save(f); }
    void Press(string n) { var b = F<Button>(n); if (!b.IsEnabled || !b.IsVisible) throw new Exception(n + " cannot be pressed"); b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
    async void Script(string dir, string steps)
    {
        shots = dir; await Task.Delay(1200);
        try
        {
            foreach (var x in steps.Split(','))
            {
                var p = x.Split(':');
                if (p[0] == "shot") Shot(p[1]); else if (p[0] == "press") Press(p[1]); else if (p[0] == "tick") F<CheckBox>(p[1]).IsChecked = F<CheckBox>(p[1]).IsChecked != true; else if (p[0] == "wait") await Task.Delay(int.Parse(p[1]));
                else if (p[0] == "done") { int n = 0; while (job != null) { await Task.Delay(50); if (++n % int.Parse(p[1]) == 0) Shot("work"); } }
                await Task.Delay(60);
            }
            File.WriteAllText(System.IO.Path.Combine(dir, "result.txt"), "OK " + F<TextBlock>("NTitle").Text);
        }
        catch (Exception e) { File.WriteAllText(System.IO.Path.Combine(dir, "result.txt"), e.ToString()); }
        Close();
    }
#endif
}
