using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("쿠다닥")]

static class Program
{
    [STAThread]
    static void Main()
    {
        bool fresh;
        using (var m = new Mutex(true, "Cudadak_zky_single", out fresh))
        {
            if (!fresh) return; // already running
            Application.EnableVisualStyles();
            Application.Run(new MainForm());
        }
    }
}

// ---------- audio: pool of waveOut voices so fast typing overlaps instead of cutting off ----------
class Snd { public IntPtr Data; public int Len; }

class Audio : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }
    [StructLayout(LayoutKind.Sequential)]
    struct WAVEHDR { public IntPtr lpData; public uint dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public uint dwFlags, dwLoops; public IntPtr lpNext, reserved; }
    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int dev, ref WAVEFORMATEX f, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    const int VOICES = 10;
    static readonly int HDR = Marshal.SizeOf(typeof(WAVEHDR));
    readonly IntPtr[] dev = new IntPtr[VOICES];
    readonly IntPtr[] hdr = new IntPtr[VOICES];
    readonly bool[] prepared = new bool[VOICES];
    int next;
    readonly BlockingCollection<KeyValuePair<Snd, float>> queue = new BlockingCollection<KeyValuePair<Snd, float>>();

    public Audio()
    {
        var f = new WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = 44100, wBitsPerSample = 16, nBlockAlign = 2, nAvgBytesPerSec = 88200 };
        for (int i = 0; i < VOICES; i++)
        {
            hdr[i] = Marshal.AllocHGlobal(HDR);
            try { waveOutOpen(out dev[i], -1, ref f, IntPtr.Zero, IntPtr.Zero, 0); } catch { } // no audio device: stay silent instead of crashing
        }
        // play on a worker thread: the input hook must return fast or Windows drops it
        new Thread(() => { foreach (var s in queue.GetConsumingEnumerable()) PlayNow(s.Key, s.Value); }) { IsBackground = true }.Start();
    }

    public void Play(Snd s, float vol) { if (s != null && vol > 0) queue.Add(new KeyValuePair<Snd, float>(s, vol)); }

    void PlayNow(Snd s, float v)
    {
        int i = next; next = (next + 1) % VOICES;
        if (dev[i] == IntPtr.Zero) return;
        waveOutReset(dev[i]);
        if (prepared[i]) waveOutUnprepareHeader(dev[i], hdr[i], HDR);
        // volume applied by scaling into this voice's own buffer
        IntPtr buf = ScaledCopy(s, i, v);
        var h = new WAVEHDR { lpData = buf, dwBufferLength = (uint)s.Len };
        Marshal.StructureToPtr(h, hdr[i], false);
        prepared[i] = waveOutPrepareHeader(dev[i], hdr[i], HDR) == 0;
        if (prepared[i]) waveOutWrite(dev[i], hdr[i], HDR);
    }

    readonly IntPtr[] vbuf = new IntPtr[VOICES];
    readonly int[] vcap = new int[VOICES];
    IntPtr ScaledCopy(Snd s, int i, float v)
    {
        if (vcap[i] < s.Len) { if (vbuf[i] != IntPtr.Zero) Marshal.FreeHGlobal(vbuf[i]); vbuf[i] = Marshal.AllocHGlobal(s.Len); vcap[i] = s.Len; }
        var src = new short[s.Len / 2];
        Marshal.Copy(s.Data, src, 0, src.Length);
        for (int k = 0; k < src.Length; k++) src[k] = (short)(src[k] * v);
        Marshal.Copy(src, 0, vbuf[i], src.Length);
        return vbuf[i];
    }

    // 16-bit PCM wav at 44.1kHz; mono or stereo (stereo is downmixed)
    public static Snd Load(string path)
    {
        try
        {
            var b = File.ReadAllBytes(path);
            int ch = 1, bits = 16, rate = 44100, p = 12;
            while (p + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, p, 4);
                int sz = BitConverter.ToInt32(b, p + 4);
                if (id == "fmt ") { ch = BitConverter.ToInt16(b, p + 10); rate = BitConverter.ToInt32(b, p + 12); bits = BitConverter.ToInt16(b, p + 22); }
                if (id == "data")
                {
                    if (bits != 16) return null; // shortcut: only 16-bit wav supported; convert others first
                    sz = Math.Min(sz, b.Length - p - 8);
                    int n = sz / 2 / ch;
                    var mono = new short[n];
                    for (int k = 0; k < n; k++)
                    {
                        int acc = 0;
                        for (int c = 0; c < ch; c++) acc += BitConverter.ToInt16(b, p + 8 + (k * ch + c) * 2);
                        mono[k] = (short)(acc / ch);
                    }
                    if (rate != 44100) mono = Resample(mono, rate);
                    var s = new Snd { Len = mono.Length * 2, Data = Marshal.AllocHGlobal(mono.Length * 2) };
                    Marshal.Copy(mono, 0, s.Data, mono.Length);
                    return s;
                }
                p += 8 + sz + (sz & 1);
            }
        }
        catch { }
        return null;
    }

    static short[] Resample(short[] x, int rate)
    {
        int n = (int)((long)x.Length * 44100 / rate);
        var o = new short[n];
        for (int i = 0; i < n; i++) { double s = (double)i * rate / 44100; int a = (int)s; double fr = s - a; int b2 = Math.Min(a + 1, x.Length - 1); o[i] = (short)(x[a] * (1 - fr) + x[b2] * fr); }
        return o;
    }

    public void Dispose() { queue.CompleteAdding(); for (int i = 0; i < VOICES; i++) if (dev[i] != IntPtr.Zero) { waveOutReset(dev[i]); waveOutClose(dev[i]); } }
}

// ---------- a sound pack = one folder in sounds\ ----------
class Pack
{
    public string Folder, Name;
    public List<string> Keys = new List<string>();
    public Dictionary<string, Snd> All = new Dictionary<string, Snd>();
    public Snd Get(string n) { Snd s; return n != null && All.TryGetValue(n, out s) ? s : null; }
    public static readonly string[] Order = { "cream", "seasalt", "alpaca", "holypanda", "topre", "turquoise", "blackink", "redink",
        "mxbrown", "mxred", "mxblack", "mxblue", "boxnavy", "bluealps", "buckling", "animal", "pon", "marimba", "musicbox", "bubble", "water", "wood", "wood-deep", "real", "tak", "toktok", "switch", "toggle", "tick", "basic", "soft", "crisp", "pop", "bbok", "drop", "glass", "pluck" };
    public static readonly Dictionary<string, string> Kor = new Dictionary<string, string> {
        { "cream", "크림 (크리미)" }, { "seasalt", "바다소금" }, { "alpaca", "알파카" }, { "holypanda", "홀리판다 (도각)" },
        { "topre", "토프레 (무접점)" }, { "turquoise", "터콰이즈" }, { "blackink", "블랙잉크" }, { "redink", "레드잉크" },
        { "mxbrown", "갈축" }, { "mxblack", "흑축" }, { "mxblue", "청축 (찰칵)" }, { "boxnavy", "박스 네이비 (찰칵 묵직)" },
        { "bluealps", "청알프스" }, { "buckling", "버클링 (옛날 IBM)" }, { "animal", "동물 친구 말소리" }, { "pon", "퐁퐁" }, { "marimba", "마림바" }, { "musicbox", "오르골" }, { "bubble", "버블" }, { "water", "물방울" },
        { "wood", "나무" }, { "wood-deep", "나무 (묵직)" }, { "pop", "뽁" }, { "real", "진짜 마우스" }, { "tak", "탁" }, { "toktok", "톡톡" }, { "switch", "스위치" }, { "toggle", "토글" }, { "tick", "째깍" }, { "bbok", "뽀옥" }, { "drop", "물방울 톡" }, { "glass", "유리 땡" }, { "pluck", "퉁" }, { "basic", "기본 딸깍" }, { "soft", "소프트 톡" }, { "crisp", "또각" } };
    public static Pack Load(string dir)
    {
        var p = new Pack { Folder = dir };
        string f = Path.GetFileName(dir);
        p.Name = Kor.ContainsKey(f) ? Kor[f] : f;
        foreach (var w in Directory.GetFiles(dir, "*.wav").OrderBy(x => x))
        {
            string n = Path.GetFileNameWithoutExtension(w).ToLower();
            var s = Audio.Load(w);
            if (s == null) continue;
            p.All[n] = s;
            if (!n.EndsWith("_up") && n != "space" && n != "enter" && n != "backspace" && n != "down" && n != "up") p.Keys.Add(n);
        }
        return p.All.Count > 0 ? p : null;
    }
}

// ---------- global low-level hooks ----------
static class Hooks
{
    delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc fn, IntPtr mod, uint tid);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    static Proc kp, mp; static IntPtr kh, mh;
    public static Action<int, bool> Key;   // vk, down
    public static Action<bool> Mouse;      // down
    public static void Start()
    {
        IntPtr mod = GetModuleHandle(null);
        kp = (c, w, l) => { if (c >= 0) { int m = (int)w; int vk = Marshal.ReadInt32(l); if (m == 0x100 || m == 0x104) Key(vk, true); else if (m == 0x101 || m == 0x105) Key(vk, false); } return CallNextHookEx(kh, c, w, l); };
        mp = (c, w, l) => { if (c >= 0) { int m = (int)w; if (m == 0x201 || m == 0x204 || m == 0x207) Mouse(true); else if (m == 0x202 || m == 0x205 || m == 0x208) Mouse(false); } return CallNextHookEx(mh, c, w, l); };
        kh = SetWindowsHookEx(13, kp, mod, 0);
        mh = SetWindowsHookEx(14, mp, mod, 0);
    }
    public static void Stop() { UnhookWindowsHookEx(kh); UnhookWindowsHookEx(mh); }
}

// ---------- UI: light "keycap card" theme ----------
static class Theme
{
    public static readonly Color BG = Color.FromArgb(255, 248, 240), Card = Color.White, Line = Color.FromArgb(240, 226, 208),
        Accent = Color.FromArgb(46, 196, 166), Text = Color.FromArgb(60, 52, 48), Sub = Color.FromArgb(150, 136, 126), Off = Color.FromArgb(222, 214, 206);
    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
}

class Toggle : Control
{
    bool on; public event EventHandler Changed;
    public bool On { get { return on; } set { on = value; Invalidate(); } }
    public Toggle() { Size = new Size(50, 28); DoubleBuffered = true; Cursor = Cursors.Hand; BackColor = Theme.Card; }
    protected override void OnClick(EventArgs e) { On = !On; if (Changed != null) Changed(this, e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Theme.Round(new RectangleF(1, 3, Width - 3, Height - 7), (Height - 7) / 2f))
            g.FillPath(new SolidBrush(on ? Theme.Accent : Theme.Off), p);
        float k = Height - 11, x = on ? Width - k - 5 : 4;
        g.FillEllipse(new SolidBrush(Color.FromArgb(40, 0, 0, 0)), x, 6, k, k);
        g.FillEllipse(Brushes.White, x, 5, k, k);
    }
}

class Slider : Control
{
    int val; public event EventHandler Changed;
    public int Value { get { return val; } set { val = Math.Max(0, Math.Min(100, value)); Invalidate(); } }
    public Slider() { Size = new Size(170, 24); DoubleBuffered = true; Cursor = Cursors.Hand; BackColor = Theme.Card; }
    void Set(int x) { Value = (x - 8) * 100 / (Width - 16); if (Changed != null) Changed(this, EventArgs.Empty); }
    protected override void OnMouseDown(MouseEventArgs e) { Set(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Set(e.X); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = Width - 16, fx = 8 + w * val / 100, cy = Height / 2f;
        using (var p = Theme.Round(new RectangleF(8, cy - 3, w, 6), 3)) g.FillPath(new SolidBrush(Theme.Off), p);
        if (fx > 11) using (var p = Theme.Round(new RectangleF(8, cy - 3, fx - 8, 6), 3)) g.FillPath(new SolidBrush(Theme.Accent), p);
        g.FillEllipse(Brushes.White, fx - 8, cy - 8, 16, 16);
        g.DrawEllipse(new Pen(Theme.Accent, 2), fx - 8, cy - 8, 16, 16);
    }
}

// rounded "keycap" button showing the current sound; click opens the list
class Picker : Control
{
    public bool Center;
    public Picker() { Size = new Size(150, 30); DoubleBuffered = true; Cursor = Cursors.Hand; BackColor = Theme.Card; }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Theme.Round(new RectangleF(0.5f, 2.5f, Width - 2, Height - 4), 8)) g.FillPath(new SolidBrush(Theme.Line), p);
        using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 2, Height - 5), 8)) { g.FillPath(new SolidBrush(Theme.BG), p); g.DrawPath(new Pen(Theme.Line), p); }
        if (Center) { TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height - 3), Theme.Sub, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter); return; }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(10, 0, Width - 30, Height - 3), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, "▾", Font, new Rectangle(Width - 24, 0, 18, Height - 3), Theme.Sub, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
}

class MainForm : Form
{
    const string REG = @"Software\Tadak", RUN = @"Software\Microsoft\Windows\CurrentVersion\Run", APP = "쿠다닥";
    readonly Audio audio = new Audio();
    readonly List<Pack> packs = new List<Pack>();
    readonly List<Pack> mice = new List<Pack>();
    int packIdx, mouseIdx;
    readonly Dictionary<int, string> held = new Dictionary<int, string>(); // vk -> clip name pressed
    readonly Random rnd = new Random();
    Toggle tKey, tMouse, tAuto; Slider kvol, mvol; Picker keyPick, mousePick;
    NotifyIcon tray;
    readonly List<Rectangle> cards = new List<Rectangle>();
    static readonly string Dir = Path.GetDirectoryName(Application.ExecutablePath);

    public MainForm()
    {
        Text = APP; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        BackColor = Theme.BG; ForeColor = Theme.Text; DoubleBuffered = true;
        ClientSize = new Size(300, 406); StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Malgun Gothic", 10f);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        LoadSounds();

        var head = Lbl("쿠다닥", 20, 14, Theme.BG); head.Font = new Font("Malgun Gothic", 16f, FontStyle.Bold);
        var sub = Lbl("키보드 · 마우스 효과음", 22, 46, Theme.BG); sub.ForeColor = Theme.Sub; sub.Font = new Font("Malgun Gothic", 9f);
        try
        {
            var img = Image.FromStream(typeof(MainForm).Assembly.GetManifestResourceStream("chara.png"));
            var pic = new PictureBox { Image = img, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(70, 70), Location = new Point(168, 6), BackColor = Theme.BG };
            Controls.Add(pic);
        }
        catch { }
        var more = Lbl("⋯", 254, 16, Theme.BG); more.Font = new Font("Malgun Gothic", 14f, FontStyle.Bold); more.ForeColor = Theme.Sub; more.Cursor = Cursors.Hand;

        var cm = new ContextMenuStrip();
        cm.Items.Add("창 열기", null, (s, e) => ShowWin());
        cm.Items.Add("소리 폴더 열기", null, (s, e) => Process.Start("explorer.exe", "\"" + Path.Combine(Dir, "sounds") + "\""));
        cm.Items.Add("소리 다시 불러오기", null, (s, e) => { LoadSounds(); ShowPack(); });
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add("종료", null, (s, e) => Quit());
        more.Click += (s, e) => cm.Show(more, 0, more.Height);

        // card 1: keyboard
        int y = 78; Card(y, 124);
        var kt = Lbl("⌨  키보드", 32, y + 14, Theme.Card); kt.Font = new Font("Malgun Gothic", 11f, FontStyle.Bold);
        tKey = new Toggle { Location = new Point(218, y + 12) }; Controls.Add(tKey);
        keyPick = new Picker { Location = new Point(70, y + 48), Size = new Size(160, 30) }; Controls.Add(keyPick); Arrows(y + 48, d => CycleKey(d));
        Lbl("볼륨", 32, y + 90, Theme.Card).ForeColor = Theme.Sub;
        kvol = new Slider { Location = new Point(80, y + 88), Size = new Size(190, 24) }; Controls.Add(kvol);
        // card 2: mouse
        y += 136; Card(y, 124);
        var mt = Lbl("🖱  마우스", 32, y + 14, Theme.Card); mt.Font = kt.Font;
        tMouse = new Toggle { Location = new Point(218, y + 12) }; Controls.Add(tMouse);
        mousePick = new Picker { Location = new Point(70, y + 48), Size = new Size(160, 30) }; Controls.Add(mousePick); Arrows(y + 48, d => CycleMouse(d));
        Lbl("볼륨", 32, y + 90, Theme.Card).ForeColor = Theme.Sub;
        mvol = new Slider { Location = new Point(80, y + 88), Size = new Size(190, 24) }; Controls.Add(mvol);
        // card 3: autostart
        y += 136; Card(y, 48);
        Lbl("PC 켜면 자동 실행", 32, y + 14, Theme.Card).ForeColor = Theme.Sub;
        tAuto = new Toggle { Location = new Point(218, y + 10) }; Controls.Add(tAuto);

        keyPick.Click += (s, e) => PickMenu(packs, packIdx, i => { packIdx = i; KPlay(packs[i].Get(packs[i].Keys[0])); }, keyPick);
        mousePick.Click += (s, e) => PickMenu(mice, mouseIdx, i => { mouseIdx = i; MPlay(mice[i].Get("down")); }, mousePick);

        using (var k = Registry.CurrentUser.CreateSubKey(REG))
        {
            tKey.On = (int)k.GetValue("key", 1) == 1;
            tMouse.On = (int)k.GetValue("mouse", 1) == 1;
            int old = (int)k.GetValue("vol", 60);
            kvol.Value = (int)k.GetValue("kvol", old);
            mvol.Value = (int)k.GetValue("mvol", old);
            string pn = (string)k.GetValue("pack", "mxbrown"), mn = (string)k.GetValue("mousepack", "soft");
            packIdx = Math.Max(0, packs.FindIndex(p => Path.GetFileName(p.Folder) == pn));
            mouseIdx = Math.Max(0, mice.FindIndex(p => Path.GetFileName(p.Folder) == mn));
        }
        using (var r = Registry.CurrentUser.OpenSubKey(RUN)) tAuto.On = r != null && r.GetValue(APP) != null;
        ShowPack();

        tKey.Changed += (s, e) => Save(); tMouse.Changed += (s, e) => Save();
        kvol.Changed += (s, e) => Save(); mvol.Changed += (s, e) => Save();
        tAuto.Changed += (s, e) => SetAutoStart(tAuto.On);

        tray = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Text = APP, Visible = true, ContextMenuStrip = cm };
        tray.DoubleClick += (s, e) => ShowWin();

        Hooks.Key = (vk, down) =>
        {
            string name;
            if (!down)
            {
                if (held.TryGetValue(vk, out name))
                {
                    held.Remove(vk);
                    if (tKey.On && packs.Count > 0) { var p0 = packs[packIdx]; KPlay(p0.Get(name + "_up") ?? p0.Get("key_up")); }
                }
                return;
            }
            if (held.ContainsKey(vk) || !tKey.On || packs.Count == 0) return; // ignore auto-repeat while held
            var p = packs[packIdx];
            name = vk == 0x20 ? "space" : vk == 0x0D ? "enter" : vk == 0x08 ? "backspace" : null;
            if (p.Get(name) == null) name = p.Keys.Count > 0 ? p.Keys[rnd.Next(p.Keys.Count)] : null;
            held[vk] = name;
            KPlay(p.Get(name));
        };
        Hooks.Mouse = down => { if (tMouse.On && mice.Count > 0) MPlay(mice[mouseIdx].Get(down ? "down" : "up")); };
        try { Hooks.Start(); } catch { }

        startHidden = Environment.GetCommandLineArgs().Contains("/tray");
    }

    void KPlay(Snd s) { audio.Play(s, kvol.Value / 100f); }
    void MPlay(Snd s) { audio.Play(s, mvol.Value / 100f); }
    void Arrows(int y, Action<int> step)
    {
        var l = new Picker { Text = "◀", Center = true, Location = new Point(32, y), Size = new Size(34, 30) }; l.Click += (s, e) => step(-1); Controls.Add(l);
        var rt = new Picker { Text = "▶", Center = true, Location = new Point(234, y), Size = new Size(34, 30) }; rt.Click += (s, e) => step(1); Controls.Add(rt);
    }
    void CycleKey(int d)
    {
        if (packs.Count == 0) return;
        packIdx = (packIdx + d + packs.Count) % packs.Count; ShowPack(); Save();
        KPlay(packs[packIdx].Get(packs[packIdx].Keys[0]));
    }
    void CycleMouse(int d)
    {
        if (mice.Count == 0) return;
        mouseIdx = (mouseIdx + d + mice.Count) % mice.Count; ShowPack(); Save();
        MPlay(mice[mouseIdx].Get("down"));
    }
    void Card(int y, int h) { cards.Add(new Rectangle(16, y, 268, h)); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var c in cards)
            using (var p = Theme.Round(new RectangleF(c.X + 0.5f, c.Y + 0.5f, c.Width, c.Height), 14))
            { g.FillPath(new SolidBrush(Theme.Card), p); g.DrawPath(new Pen(Theme.Line), p); }
    }

    void PickMenu(List<Pack> list, int cur, Action<int> pick, Control under)
    {
        var m = new ContextMenuStrip { ShowCheckMargin = true, ShowImageMargin = false };
        for (int i = 0; i < list.Count; i++)
        {
            int ii = i;
            var it = new ToolStripMenuItem(list[i].Name) { Checked = i == cur };
            it.Click += (s, e) => { pick(ii); ShowPack(); Save(); };
            m.Items.Add(it);
        }
        m.Show(under, 0, under.Height);
    }

    void LoadSounds()
    {
        string sd = Path.Combine(Dir, "sounds");
        LoadPacks(packs, sd, p => p.Keys.Count > 0);
        LoadPacks(mice, Path.Combine(sd, "mouse"), p => p.Get("down") != null);
        if (packIdx >= packs.Count) packIdx = 0;
        if (mouseIdx >= mice.Count) mouseIdx = 0;
    }
    static void LoadPacks(List<Pack> list, string dir, Func<Pack, bool> ok)
    {
        list.Clear();
        if (!Directory.Exists(dir)) return;
        foreach (var d in Directory.GetDirectories(dir).OrderBy(d => { int i = Array.IndexOf(Pack.Order, Path.GetFileName(d)); return i < 0 ? 99 : i; }).ThenBy(d => d))
        {
            if (Path.GetFileName(d) == "mouse") continue;
            var p = Pack.Load(d); if (p != null && ok(p)) list.Add(p);
        }
    }

    void ShowPack()
    {
        keyPick.Text = packs.Count == 0 ? "(소리 없음)" : packs[packIdx].Name;
        mousePick.Text = mice.Count == 0 ? "(소리 없음)" : mice[mouseIdx].Name;
    }

    void Save()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(REG))
        {
            k.SetValue("key", tKey.On ? 1 : 0); k.SetValue("mouse", tMouse.On ? 1 : 0); k.SetValue("kvol", kvol.Value); k.SetValue("mvol", mvol.Value);
            if (packs.Count > 0) k.SetValue("pack", Path.GetFileName(packs[packIdx].Folder));
            if (mice.Count > 0) k.SetValue("mousepack", Path.GetFileName(mice[mouseIdx].Folder));
        }
    }

    void SetAutoStart(bool on)
    {
        using (var r = Registry.CurrentUser.CreateSubKey(RUN))
        {
            r.DeleteValue("KeySound", false); r.DeleteValue("타닥", false); // remove entries left by old versions
            if (on) r.SetValue(APP, "\"" + Application.ExecutablePath + "\" /tray");
            else r.DeleteValue(APP, false);
        }
    }

    bool startHidden;
    protected override void SetVisibleCore(bool v)
    {
        if (startHidden) { startHidden = false; v = false; if (!IsHandleCreated) CreateHandle(); }
        base.SetVisibleCore(v);
    }
    void ShowWin() { Show(); WindowState = FormWindowState.Normal; Activate(); }
    void Quit() { tray.Visible = false; Hooks.Stop(); audio.Dispose(); Application.Exit(); }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; Hide();
            tray.ShowBalloonTip(2000, APP, "트레이에서 계속 실행 중이에요. 끄려면 아이콘 우클릭 → 종료", ToolTipIcon.None);
            return;
        }
        tray.Visible = false; base.OnFormClosing(e);
    }

    Label Lbl(string t, int x, int y, Color bg) { var l = new Label { Text = t, Location = new Point(x, y), AutoSize = true, ForeColor = Theme.Text, BackColor = bg }; Controls.Add(l); return l; }
}
