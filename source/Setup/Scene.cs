// The door: drawn in code, no game images. Chains are small rope simulations; they break as the setup advances.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class Chain
{
    public Point A, B; public double Slack; public Point[] P, Q; public double Alpha = 1; public bool Broken, Gone, Shown = true; public double Since; public int Cut;
    public void Reset()
    {
        double len = (B - A).Length * Slack; int n = Math.Max(6, (int)(len / 11)); P = new Point[n + 1]; Q = new Point[n + 1]; seg = len / n;
        for (int i = 0; i <= n; i++) { double t = i / (double)n; P[i] = Q[i] = new Point(A.X + (B.X - A.X) * t, A.Y + (B.Y - A.Y) * t + 40 * t * (1 - t)); }
        Cut = (int)(n * 0.45); Broken = Gone = false; Since = 0; Alpha = 1;
        for (int k = 0; k < 260; k++) Step(1 / 60.0);
        for (int i = 0; i <= n; i++) Q[i] = P[i];
    }
    double seg;
    public void Step(double dt)
    {
        int n = P.Length - 1; double damp = Broken ? 0.992 : 0.94; if (Broken) Since += dt;
        bool a = !Broken || Since < 0.16, b = !Broken || Since < 0.34;
        for (int i = 0; i <= n; i++) { var v = (P[i] - Q[i]) * damp; Q[i] = P[i]; P[i] += v + new Vector(0, 1500 * dt * dt); }
        for (int k = 0; k < 14; k++)
        {
            if (a) P[0] = A; if (b) P[n] = B;
            for (int i = 0; i < n; i++)
            {
                if (Broken && i == Cut) continue;
                var d = P[i + 1] - P[i]; double l = d.Length; if (l < 1e-6) continue; d *= 0.5 * (l - seg) / l; P[i] += d; P[i + 1] -= d;
            }
        }
        if (a) P[0] = A; if (b) P[n] = B;
        if (Broken && Since > 1.9) Gone = true;
    }
    public void Snap()
    {
        Broken = true; Since = 0; var r = new Random(Cut * 31 + (int)A.X); int n = P.Length - 1;
        for (int i = 0; i <= n; i++) { double f = Math.Exp(-Math.Abs(i - Cut) / 5.0); Q[i] = P[i] - new Vector((i <= Cut ? -5 : 5) * f + r.NextDouble() - .5, -3.5 * f); }
    }
}

class Scene : FrameworkElement
{
    public const double W = 1000, H = 640, DW = 286, DH = 560, DY = 52;
    readonly DrawingVisual wall = new DrawingVisual(), gap = new DrawingVisual(), leaf = new DrawingVisual(), glow = new DrawingVisual(), plates = new DrawingVisual(), chains = new DrawingVisual();
    readonly VisualCollection kids; readonly List<Chain> list = new List<Chain>(); readonly ScaleTransform hinge = new ScaleTransform(1, 1);
    readonly FontFamily hand; double doorX; string words = ""; double open, openTo; TimeSpan last; bool ticking; readonly bool motion = SystemParameters.ClientAreaAnimation;
    public Scene(FontFamily writing)
    {
        hand = writing; Width = W; Height = H; FlowDirection = FlowDirection.LeftToRight; IsHitTestVisible = false; ClipToBounds = true;
        kids = new VisualCollection(this) { wall, gap, leaf, glow, plates, chains }; wall.CacheMode = new BitmapCache(1.5); leaf.CacheMode = new BitmapCache(1.5); leaf.Transform = hinge;
    }
    protected override int VisualChildrenCount { get { return kids == null ? 0 : kids.Count; } }
    protected override Visual GetVisualChild(int i) { return kids[i]; }
    protected override Size MeasureOverride(Size s) { return new Size(W, H); }
    public int Count { get { return list.Count; } }

    public void Place(bool left, string text)
    {
        words = text; double x = left ? 66 : W - 66 - DW;
        bool moved = x != doorX; doorX = x; hinge.CenterX = left ? doorX : doorX + DW;
        if (moved)
        {
            var shown = new List<bool>(); foreach (var c in list) shown.Add(!c.Broken && !c.Gone && c.Shown);
            list.Clear();
            Action<double, double, double, double, double> add = (ax, ay, bx, by, s) => { var c = new Chain { A = new Point(doorX + ax, DY + ay), B = new Point(doorX + bx, DY + by), Slack = s }; c.Reset(); list.Add(c); };
            add(-22, 66, DW + 22, 74, 1.012); add(-22, 120, DW + 20, 330, 1.008); add(DW + 24, 130, -20, 318, 1.008);
            add(-24, 262, DW + 24, 226, 1.016); add(-20, 372, DW + 22, 482, 1.008); add(DW + 22, 388, -22, 492, 1.01); add(-22, 436, DW + 22, 424, 1.02);
            for (int i = 0; i < shown.Count; i++) if (!shown[i]) { list[i].Shown = false; list[i].Gone = true; }
        }
        DrawWall(left); DrawLeaf(left); DrawLight(); DrawChains();
    }
    // how many chains hold the door (0..Count), and how far it is open (0..1)
    public void Chained(int n, bool instantly)
    {
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i]; bool want = i >= list.Count - n, has = c.Shown && !c.Broken && !c.Gone;
            if (want && !has) { c.Reset(); c.Shown = true; c.Alpha = instantly || !motion ? 1 : 0; }
            else if (!want && has) { if (instantly || !motion) { c.Gone = true; c.Shown = false; } else c.Snap(); }
        }
        Wake(); DrawChains();
    }
    public void Open(double to, bool instantly) { openTo = to; if (instantly || !motion) { open = to; DrawLight(); } Wake(); }
    public void Finish() { foreach (var c in list) if (c.Broken) c.Gone = true; else c.Alpha = 1; open = openTo; DrawLight(); DrawChains(); }

    void Wake() { if (ticking) return; ticking = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Tick; }
    double owed;
    void Tick(object o, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return;
        double dt = last == TimeSpan.Zero ? 1 / 60.0 : Math.Min(0.05, (now - last).TotalSeconds); last = now; owed += dt; bool busy = false;
        while (owed >= 1 / 120.0) { owed -= 1 / 120.0; foreach (var c in list) if (c.Broken && !c.Gone) c.Step(1 / 120.0); }
        foreach (var c in list) { if (c.Broken && !c.Gone) busy = true; if (c.Alpha < 1) { c.Alpha = Math.Min(1, c.Alpha + dt * 2.2); busy = true; } }
        if (Math.Abs(open - openTo) > 0.002) { open += (openTo - open) * Math.Min(1, dt * 2.0); busy = true; DrawLight(); } else if (open != openTo) { open = openTo; DrawLight(); }
        DrawChains(); if (!busy) { ticking = false; CompositionTarget.Rendering -= Tick; }
    }

    // ---- drawing
    static Color C(uint v) { return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v); }
    static SolidColorBrush S(uint v) { var b = new SolidColorBrush(C(v)); b.Freeze(); return b; }
    static LinearGradientBrush V(double angle, params object[] a) { var g = new GradientStopCollection(); for (int i = 0; i < a.Length; i += 2) g.Add(new GradientStop(C((uint)a[i + 1]), (double)a[i])); var b = new LinearGradientBrush(g, angle); b.Freeze(); return b; }
    static BitmapSource Noise(int w, int h, int seed, double lo, double hi, int cell)
    {   // layered value noise, black with varying alpha: plaster stains and worn paint
        var r = new Random(seed); var sum = new double[w * h]; double amp = 1, tot = 0;
        for (int s = cell; s >= 1; s /= 2)
        {
            int gw = w / s + 2, gh = h / s + 2; var g = new double[gw * gh]; for (int i = 0; i < g.Length; i++) g[i] = r.NextDouble();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    int gx = x / s, gy = y / s; double fx = (x % s) / (double)s, fy = (y % s) / (double)s; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); int k = gy * gw + gx;
                    sum[y * w + x] += amp * ((g[k] * (1 - fx) + g[k + 1] * fx) * (1 - fy) + (g[k + gw] * (1 - fx) + g[k + gw + 1] * fx) * fy);
                }
            tot += amp; amp *= 0.62;
        }
        var px = new byte[w * h * 4];
        for (int i = 0; i < sum.Length; i++) { double v = (sum[i] / tot - lo) / (hi - lo); px[i * 4 + 3] = (byte)(255 * Math.Max(0, Math.Min(1, v))); }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4); b.Freeze(); return b;
    }
    static readonly BitmapSource stains = Noise(500, 320, 7, 0.38, 1.05, 64), worn = Noise(286, 560, 21, 0.40, 1.02, 64);

    void DrawWall(bool left)
    {
        using (var d = wall.RenderOpen())
        {
            d.DrawRectangle(V(90, 0.0, 0xFF1B1F1Bu, 0.55, 0xFF2A2E28u, 1.0, 0xFF12150Fu + 0x010000u), null, new Rect(0, 0, W, H));
            d.DrawImage(stains, new Rect(0, 0, W, H));
            double fl = DY + DH; // floor and skirting
            d.DrawRectangle(V(90, 0.0, 0xFF0A0C0Au, 1.0, 0xFF151813u), null, new Rect(0, fl, W, H - fl));
            d.DrawRectangle(S(0xFF242821), null, new Rect(0, fl - 26, W, 24)); d.DrawRectangle(S(0x66000000), null, new Rect(0, fl - 3, W, 5)); d.DrawRectangle(S(0x22FFFFFF), null, new Rect(0, fl - 27, W, 1));
            // lamp light falling from above the door
            var lamp = new RadialGradientBrush(C(0x4AD9D6BE), C(0x00D9D6BE)) { MappingMode = BrushMappingMode.Absolute, Center = new Point(doorX + DW / 2, 40), GradientOrigin = new Point(doorX + DW / 2, 0), RadiusX = 340, RadiusY = 470 };
            d.DrawRectangle(lamp, null, new Rect(0, 0, W, H));
            // frame
            var fr = new Rect(doorX - 24, DY - 24, DW + 48, DH + 24);
            d.DrawRectangle(S(0x70000000), null, new Rect(fr.X - 7, fr.Y - 5, fr.Width + 16, fr.Height + 5));
            d.DrawRectangle(V(90, 0.0, 0xFF6A6B5Eu, 0.5, 0xFF45483Eu, 1.0, 0xFF25281Fu + 0x010101u), new Pen(S(0xFF0D0F0C), 1.5), fr);
            d.DrawRectangle(null, new Pen(S(0x30FFFFFF), 1), new Rect(fr.X + 2, fr.Y + 2, fr.Width - 4, fr.Height)); d.DrawRectangle(S(0xFF050605), null, new Rect(doorX - 4, DY - 4, DW + 8, DH + 4));
            // dark side for the text
            d.DrawRectangle(left ? V(0, 0.0, 0x00090B09u, 0.36, 0x00090B09u, 0.50, 0xE8090B09u, 1.0, 0xFA090B09u) : V(0, 0.0, 0xFA090B09u, 0.50, 0xE8090B09u, 0.64, 0x00090B09u, 1.0, 0x00090B09u), null, new Rect(0, 0, W, H));
        }
        using (var d = plates.RenderOpen()) // steel plates that hold the chains
        {
            var seen = new List<Point>(); foreach (var c in list) { seen.Add(c.A); seen.Add(c.B); }
            foreach (var p in seen)
            {
                d.DrawRectangle(S(0x80000000), null, new Rect(p.X - 11, p.Y - 13, 26, 32)); d.DrawRectangle(V(60, 0.0, 0xFF4A4C45u, 1.0, 0xFF1D1F1Bu), new Pen(S(0xFF0B0C0A), 1), new Rect(p.X - 13, p.Y - 16, 26, 32));
                foreach (int sx in new[] { -1, 1 }) foreach (int sy in new[] { -1, 1 }) { var q = new Point(p.X + sx * 8.5, p.Y + sy * 11.5); d.DrawEllipse(S(0xFF0E0F0D), null, q, 2.2, 2.2); d.DrawEllipse(S(0xFF77786E), null, new Point(q.X - .5, q.Y - .5), 1.1, 1.1); }
                d.DrawEllipse(null, new Pen(S(0xFF0A0B09), 5), p, 5, 5); d.DrawEllipse(null, new Pen(S(0xFF6B6D64), 2.4), p, 5, 5);
            }
        }
    }
    void DrawLeaf(bool left)
    {
        using (var d = leaf.RenderOpen())
        {
            var r = new Rect(doorX, DY, DW, DH); d.DrawRectangle(V(90, 0.0, 0xFF8C8B7Au, 0.35, 0xFF6C6D5Fu, 1.0, 0xFF31342Bu), null, r);
            Action<Rect> panel = p =>
            {
                d.DrawRectangle(S(0xFF2A2C25), null, p); var i = p; i.Inflate(-3, -3); d.DrawRectangle(S(0x50FFFFFF), null, new Rect(i.X, i.Bottom, i.Width, 2)); i.Inflate(-7, -7);
                d.DrawRectangle(V(90, 0.0, 0xFF57594Du, 0.15, 0xFF7C7C6Cu, 1.0, 0xFF45483Du), new Pen(S(0x90000000), 1.2), i);
            };
            panel(new Rect(doorX + 46, DY + 34, DW - 92, 290)); panel(new Rect(doorX + 46, DY + 360, DW - 92, 166));
            d.DrawImage(worn, r);
            d.DrawRectangle(V(0, 0.0, 0x80000000u, 0.08, 0x00000000u, 0.92, 0x00000000u, 1.0, 0x80000000u), null, r);
            // handle and lock on the side away from the hinge
            double kx = left ? doorX + DW - 23 : doorX + 23;
            d.DrawEllipse(S(0x90000000), null, new Point(kx + 2, DY + 346), 14, 15); d.DrawEllipse(new RadialGradientBrush(C(0xFFA39A7C), C(0xFF2B281D)) { GradientOrigin = new Point(.35, .25) }, new Pen(S(0xFF11100B), 1), new Point(kx, DY + 342), 12.5, 12.5);
            d.DrawEllipse(S(0xFF1A1912), new Pen(S(0xFF6F6953), 1.5), new Point(kx, DY + 300), 8, 8); d.DrawRectangle(S(0xFF6F6953), null, new Rect(kx - 1.2, DY + 295, 2.4, 10));
            // peephole
            var eye = new Point(doorX + DW / 2, DY + 104); d.DrawEllipse(S(0xFF161711), new Pen(S(0xFF85816A), 2.5), eye, 10, 10); d.DrawEllipse(new RadialGradientBrush(C(0xFFF0EAC8), C(0x10B8AE80)) { GradientOrigin = new Point(.4, .35) }, null, eye, 5, 5);
            // the warning
            var t = new FormattedText(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(hand, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 35, S(0xC88E1C14), 1.0) { TextAlignment = TextAlignment.Center, MaxTextWidth = 190, LineHeight = words.Contains("\n") ? 38 : 0 };
            d.PushTransform(new RotateTransform(-4, doorX + DW / 2, DY + 170)); d.DrawText(t, new Point(doorX + DW / 2 - 95, DY + 130)); d.Pop();
        }
    }
    void DrawLight()
    {
        bool left = hinge.CenterX == doorX; hinge.ScaleX = 1 - 0.17 * open; double w = DW * 0.17 * open, x = left ? doorX + DW - w : doorX;
        using (var d = gap.RenderOpen()) if (open > 0) { d.DrawRectangle(S(0xFFF6EFD2), null, new Rect(x, DY, w, DH)); }
        using (var d = glow.RenderOpen())
        {
            if (open <= 0) return;
            d.PushOpacity(open); double cx = x + w / 2;
            var halo = new RadialGradientBrush(C(0xA0F3E7BC), C(0x00F3E7BC)) { MappingMode = BrushMappingMode.Absolute, Center = new Point(cx, 330), GradientOrigin = new Point(cx, 330), RadiusX = 210, RadiusY = 400 }; d.DrawRectangle(halo, null, new Rect(0, 0, W, H));
            // the beam on the floor
            var g = new StreamGeometry(); double dir = left ? 1 : -1; using (var c = g.Open()) { c.BeginFigure(new Point(cx - w / 2, DY + DH), true, true); c.LineTo(new Point(cx + w / 2, DY + DH), false, false); c.LineTo(new Point(cx + w / 2 + dir * 200 + 60, H), false, false); c.LineTo(new Point(cx - w / 2 + dir * 200 - 60, H), false, false); }
            d.DrawGeometry(V(90, 0.0, 0xB0F3E7BCu, 1.0, 0x10F3E7BCu), null, g); d.Pop();
        }
    }
    static Pen P(uint c, double w) { var p = new Pen(S(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }
    static readonly Pen dark = P(0xFF0A0B09, 5.2), steel = P(0xFF6E7067, 2.5), shine = P(0xFFAEB0A2, 0.9), edgeD = P(0xFF0A0B09, 5.4), edge = P(0xFF55574F, 3.0), shade = P(0x58000000, 6);
    void DrawChains()
    {
        using (var d = chains.RenderOpen())
            foreach (var c in list)
            {
                if (c.Gone || !c.Shown) continue;
                d.PushOpacity(c.Broken ? Math.Max(0, Math.Min(1, 2.0 - c.Since * 1.1)) : c.Alpha);
                if (!c.Broken) for (int i = 0; i < c.P.Length - 1; i++) d.DrawLine(shade, c.P[i] + new Vector(5, 9), c.P[i + 1] + new Vector(5, 9));
                for (int pass = 0; pass < 2; pass++)
                    for (int i = pass; i < c.P.Length - 1; i += 2)
                    {
                        if (c.Broken && i == c.Cut) continue;
                        Point a = c.P[i], b = c.P[i + 1]; var v = b - a; var m = a + v / 2; double ang = Math.Atan2(v.Y, v.X) * 180 / Math.PI;
                        if (pass == 1) { d.DrawLine(edgeD, a, b); d.DrawLine(edge, a, b); continue; }
                        d.PushTransform(new MatrixTransform(Turn(ang, m))); var r = new Rect(-9, -4.6, 18, 9.2);
                        d.DrawRoundedRectangle(null, dark, r, 4.6, 4.6); d.DrawRoundedRectangle(null, steel, r, 4.6, 4.6); d.DrawLine(shine, new Point(-4.5, -5), new Point(4.5, -5)); d.Pop();
                    }
                d.Pop();
            }
    }
    static Matrix Turn(double a, Point p) { var m = Matrix.Identity; m.Rotate(a); m.Translate(p.X, p.Y); return m; }
}
