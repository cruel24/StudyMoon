using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using System.Threading.Tasks;
using System.Windows.Forms;

// 静态类 PetFocus 与本类 RPC 方法 PetFocus 同名：用别名 PF 引用静态类型，避免成员查找遮蔽。
using PF = global::PetFocus;

// ============================================================================
// Wave 2b · w2-pet-win · PetWindow.cs
// 宿主 WinForms 层：演化自基线 App.cs:1376–2110 的 PetForm。输入分类 / 拖动甩飞 /
// 菜单 / 热键 / 计时 / 多形态渲染接线 / 气泡联动 / 自动隐藏 / 运行态（growth/focusState）
// / 新 RPC 方法。文件末尾保留 `PetForm : PetWindow` 兼容壳。
// 全局命名空间，C# 7.0，net48 BCL；不使用 Math.Clamp / System.Text.Json。
// ============================================================================

/// <summary>气泡锚点接口（若 w2-pet-bubble 的 PetBubble 改为读该接口，PetWindow 即实现它）。</summary>
public interface IPetAnchor
{
    /// <summary>返回当前形态的气泡锚点矩形（窗内逻辑像素）。</summary>
    Rectangle GetAnchorRect();
}

/// <summary>桌宠宿主窗体。</summary>
public class PetWindow : Form, IPetAnchor
{
    // ---- 兼容公共字段（基线 App.cs:1389–1402，一个不能丢）----
    /// <summary>截图热键注册是否成功。</summary>
    public bool CaptureHotkeyOk = true;
    /// <summary>选区热键注册是否成功。</summary>
    public bool SelectionHotkeyOk = true;
    /// <summary>热键状态提示文案。</summary>
    public string HotkeyMessage = "";
    /// <summary>状态镜像字符串（旧调用点读取；权威态在状态机）。</summary>
    public string State = "idle";
    /// <summary>最近一次自定义头像错误。</summary>
    public string LastAvatarError = "";

    private const int HK_CAPTURE = 0x3101;
    private const int HK_SELECTION = 0x3102;

    // ---- 定时器 ----
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer autoHideTimer = new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer flingTimer = new System.Windows.Forms.Timer();
    private System.Windows.Forms.Timer singleClick;
    private readonly System.Windows.Forms.Timer longPress = new System.Windows.Forms.Timer();
    private readonly ToolTip hint = new ToolTip();

    private Image art;

    // ---- 偏好 / 运行态 ----
    private PetPreferences pref = PetPreferences.Defaults();
    private PetGrowthState growth;
    private PetFocusState focusState;
    private bool growthDirty;
    private bool focusDirty;
    private long lastPersistMs;
    private int growthTickCounter;

    // ---- V11.10.0 行为：连点躺平 / 叫法计数 / 问候 / 触摸分区 / 打工睡觉 / 闲置漂移 ----
    private PetBehaviorData behavior;
    private readonly List<long> _clickTimes = new List<long>();
    private bool lyingDown;
    private long lieDownUntilMs;
    private Point _homePos;
    private bool _homeValid;
    private bool _drifted;
    private long _workAccumMs;
    private long _sleepAccumMs;
    private long _lastRuntimeMs;
    private bool _initializing = true;

    // ---- 状态机运行时 ----
    private PetState state = PetState.Idle;
    private string stateVariant = "";
    private long stateSinceMs;
    private PetState preHover = PetState.Idle;
    private readonly double phaseSeed = new Random().NextDouble() * Math.PI * 2.0;

    // ---- 输入 / 拖动 / 甩飞 ----
    private PetVelocityTracker tracker = new PetVelocityTracker();
    private PetFlingState fling;
    private Point dragOrigin;
    private bool dragging;
    private bool moved;

    // ---- 台词数据 ----
    private Dictionary<string, object> lastUsage;
    private string lastLine = "";
    private string lastLineScene = "";

    // ---- 自动隐藏 ----
    private bool autoHidden;
    private string autoHideReason = "";
    private Point hideSnapshot;
    private int nonFullCount;
    private bool _autoStartSynced;

    // ---- 皮肤包 ----
    private PetPackStore packStore;

    // ---- 台词选取 ----
    private readonly Random _rng = new Random();
    private LinePicker _picker;

    // ---- 分层窗口 ULW 表面（逐像素 alpha + alpha 掩码命中测试）----
    private LayeredSurface _surface;
    private const byte HitAlphaThreshold = 24;

    // ---- 鲸鱼娘（whale）自由散步 / 朝向状态（V11.7.0）----
    private int whaleView = PetWhaleRenderer.ViewFront;
    private bool whaleFlip;
    private double whaleWalkPhase;
    private double whaleWalkWeight;
    private double whaleDirX, whaleDirY;
    private double whalePosX, whalePosY;
    private bool whalePosValid;
    private bool whaleWalking;
    private long whaleNextDecisionMs;
    private long whalePauseUntilMs;
    private long whaleLastTickMs;
    private double whaleCurSpeed;
    // ---- 转向 / 停步状态量（D：渲染器按同名公开属性读取）----
    private int whaleAppliedView;
    private bool whaleAppliedFlip;
    private long whaleTurnUntilMs;
    private long whaleSettleUntilMs;

    // ---- 鲸鱼娘台词气泡 / 零食盘 / 硬件巡检（V11.8.0）----
    private PetSpeechBubble speech;
    private PetFoodPanel foodPanel;
    private PetSystemMonitor sysMonitor;
    private long nextSysCheckMs;
    private bool sysCheckBusy;
    private bool weatherBusy;
    private string lastWhaleSpeech = "";
    private long lastWhaleSpeechMs;

    // ---- 转向交叉淡化跟踪（视图 / 镜像变化时记录旧值，crossT 逐 tick 衰减）----
    private int whalePrevView;
    private bool whalePrevFlip;
    private int whaleRenderedView;
    private bool whaleRenderedFlip;
    private double whaleCrossT;

    // ---- 转向 / 停步公开状态量（渲染器按名字读取，勿改名）----
    /// <summary>转向权重 0..1：1 = 正在转身（朝向翻转过渡中）。</summary>
    public float TurnWeight { get; private set; }
    /// <summary>转向方向：+1 朝右 / -1 朝左，0 = 无转向。</summary>
    public float TurnDir { get; private set; }
    /// <summary>停步权重 0..1：1 = 停住站立（含短暂 settle）。</summary>
    public float StopWeight { get; private set; }
    /// <summary>当前速度归一化 0..1。</summary>
    public float SpeedNorm { get; private set; }

    // ==================================================================== 构造

    /// <summary>构造桌宠窗体并接线全部事件。</summary>
    public PetWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Text = "StudyMoon";
        BackColor = Color.FromArgb(255, 30, 30, 58);

        LoadGrowth();
        LoadFocus();
        LoadBehavior();
        _picker = new LinePicker(pref.Lines.Mode, _rng);

        timer.Interval = 50;
        timer.Tick += delegate { OnTick(); };
        singleClick = new System.Windows.Forms.Timer();
        singleClick.Interval = SystemInformation.DoubleClickTime;
        singleClick.Tick += delegate
        {
            singleClick.Stop();
            // 守卫：隐藏/退出后不再唤起助手；拖动不计为点击（对齐基线 App.cs:1476–1479）。
            if (!moved && !dragging && Visible && !App.Exiting) App.ShowAssistant();
        };
        autoHideTimer.Interval = 1500;
        autoHideTimer.Tick += delegate { OnAutoHideTick(); };
        flingTimer.Interval = 16;
        flingTimer.Tick += delegate { OnFlingTick(); };
        longPress.Interval = 500;
        longPress.Tick += delegate { DoPetHead(); };

        // 鲸鱼娘专用台词气泡 / 零食盘 / 硬件巡检；任一组件缺失不影响主流程。
        try
        {
            speech = new PetSpeechBubble { AnchorForm = this };
            foodPanel = new PetFoodPanel();
            foodPanel.FoodPicked += OnFoodPicked;
            sysMonitor = new PetSystemMonitor();
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow whale init: " + ex.Message); }
        BuildMenu();

        LoadAvatar();
        ApplyPrefsToWindow();
        _initializing = false;

        MouseEnter += delegate { OnMouseEnter(); };
        MouseLeave += delegate { OnMouseLeave(); };
        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += OnMouseUp;
        MouseClick += OnMouseClick;
        MouseDoubleClick += OnMouseDoubleClick;
        VisibleChanged += delegate
        {
            if (Visible) StartTimers(); else StopTimers();
        };
        Shown += delegate { StartTimers(); RenderFrame(); MaybeStartupGreeting(); ApplyPassThrough(); };
        FormClosed += delegate { OnFormClosed(); };

        hint.SetToolTip(this, "单击提问，双击打开工作台");
    }

    // ================================================================= 窗口样式

    /// <summary>不激活样式：NOACTIVATE + TOOLWINDOW + LAYERED（ULW 逐像素 alpha 必备）。</summary>
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
            cp.ExStyle |= 0x00080000; // WS_EX_LAYERED（UpdateLayeredWindow 逐像素 alpha）
            return cp;
        }
    }

    /// <summary>显示时不抢前台焦点。</summary>
    protected override bool ShowWithoutActivation { get { return true; } }

    // ============================================================== 偏好与持久化

    /// <summary>应用存档设置（启动与前端 saveSettings 后回调；旧三键语义不动）。</summary>
    public void ApplySettings(Dictionary<string, object> settings)
    {
        Dictionary<string, object> pet = settings != null && settings.ContainsKey("pet")
            ? MiniJson.Obj(settings["pet"]) : null;
        pref = PetPreferences.Parse(pet);
        ApplyPrefsToWindow();
    }

    /// <summary>当前窗口 DPI 缩放因子（DeviceDpi / 96；PerMonitorV2 下随所在屏幕变化）。</summary>
    private double DpiK()
    {
        int fallback = 96;
        try { fallback = DeviceDpi; } catch { }
        return PetDpi.Factor(IsHandleCreated ? Handle : IntPtr.Zero, fallback);
    }

    private int DpiPx(double logical)
    {
        return (int)Math.Round(logical * DpiK(), MidpointRounding.AwayFromZero);
    }

    /// <summary>把当前偏好落到窗口外观（尺寸 / 不透明度 / 置顶 / 位置）。</summary>
    private void ApplyPrefsToWindow()
    {
        // 皮肤偏好接入渲染器；切皮肤后表面重建 / 重绘由 RenderFrame 触发。
        PetWhaleRenderer.SetSkin(pref.Skin);
        TopMost = pref.AlwaysOnTop;
        // 注意：ULW 模式下不设置 Form.Opacity（那会走 SetLayeredWindowAttributes，与
        // UpdateLayeredWindow 冲突）；整窗不透明度由每帧 Present 的恒定 alpha 施加。
        PetLayoutRects layout = PetLayout.Resolve(pref.Form, pref.Scale, 0, DpiK());
        Size = new Size(layout.WindowW, layout.WindowH);
        if (pref.X.HasValue && pref.Y.HasValue)
        {
            Location = ClampToWorkArea(new Point(pref.X.Value, pref.Y.Value));
        }
        else
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int margin = DpiPx(160);
            Location = new Point(wa.Right - Width - margin, wa.Bottom - Height - margin);
        }
        if (pref.Form == "whale")
        {
            whalePosX = Location.X; whalePosY = Location.Y; whalePosValid = true;
            whaleNextDecisionMs = 0; whalePauseUntilMs = 0;
            whaleCurSpeed = 0; whaleCrossT = 0;
            whaleAppliedView = whaleView; whaleAppliedFlip = whaleFlip;
            whaleTurnUntilMs = 0; whaleSettleUntilMs = 0;
            TurnWeight = 0; TurnDir = 0; StopWeight = 0; SpeedNorm = 0;
        }
        else
        {
            ResetWhaleRoam();
            if (speech != null) { try { speech.HideNow(); } catch { } }
        }
        // 启动时恢复鼠标穿透；开机自启注册表仅在首次落地时按偏好同步一次。
        ApplyPassThrough();
        if (!_autoStartSynced)
        {
            _autoStartSynced = true;
            SetAutoStart(pref.AutoStart);
        }
        RenderFrame();
    }

    /// <summary>写回偏好块到 Store，并向工作台推送 <c>petSettings</c> 事件。</summary>
    private void PersistPrefs()
    {
        if (App.Store == null) return;
        Dictionary<string, object> settings = App.Store.LoadSettings();
        Dictionary<string, object> pet = pref.ToDictionary();
        settings["pet"] = pet;
        App.Store.SaveSettings(settings);
        NotifyPetSettings(pet);
    }

    /// <summary>推送当前 pet 偏好块到 WebView2（入队容错，导航完成后补发）。</summary>
    private void NotifyPetSettings(Dictionary<string, object> pet)
    {
        try
        {
            if (App.MainWin == null || App.MainWin.IsDisposed) return;
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["pet"] = pet ?? new Dictionary<string, object>();
            App.MainWin.PostEvent("petSettings", payload);
        }
        catch { }
    }

    /// <summary>保存当前位置到偏好块（拖动 / 甩飞结束后调用）。</summary>
    private void PersistPosition()
    {
        pref.X = Location.X;
        pref.Y = Location.Y;
        PersistPrefs();
    }

    /// <summary>静默保存当前位置（自由散步歇脚 / 关闭时用，不向工作台推送 petSettings 事件）。</summary>
    private void PersistPositionQuiet()
    {
        pref.X = Location.X;
        pref.Y = Location.Y;
        if (App.Store == null) return;
        try
        {
            Dictionary<string, object> settings = App.Store.LoadSettings();
            settings["pet"] = pref.ToDictionary();
            App.Store.SaveSettings(settings);
        }
        catch { }
    }

    // ============================================================== 状态机接入

    /// <summary>请求切换状态（归一化 + 迁移裁决；空 / 未知 → idle）；切换后立即重绘。</summary>
    public void SetState(string s)
    {
        if (string.IsNullOrEmpty(s)) s = "idle";
        PetState req;
        bool recognized = PetMachine.TryNormalize(s, out req);
        long now = NowMs();
        PetState next;
        string variant;
        PetMachine.Request(state, s, now, out next, out variant);
        if (next != state)
        {
            state = next;
            stateVariant = variant;
            stateSinceMs = now;
        }
        State = recognized ? s : "idle";
        RenderFrame();
    }

    // ==================================================================== 定时器

    private void StartTimers()
    {
        ApplyFrameInterval();
    }

    private void StopTimers()
    {
        timer.Stop();
    }

    private void ApplyFrameInterval()
    {
        int interval = PetFrameClock.Resolve(pref.PowerSave, IsOnBattery(), Visible,
            IdleSeconds() > 60, state, pref.Animations);
        if (interval <= 0) { timer.Stop(); return; }
        if (timer.Interval != interval) timer.Interval = interval;
        if (!timer.Enabled) timer.Start();
    }

    private void OnTick()
    {
        if (IsDisposed || !Visible || App.Exiting) return;
        try
        {
            long now = NowMs();
            PetState ticked = PetMachine.Tick(state, stateSinceMs, now);
            if (ticked != state) { state = ticked; stateSinceMs = now; }

            ApplyFrameInterval();
            TickRuntime(now);
            CheckLieDown(now);
            CheckIdleDrift(now);
            StepWhaleRoam(now);
            CheckSysMonitor(now);
            RenderFrame();
        }
        catch (Exception ex)
        {
            Trace.WriteLine("PetWindow tick: " + ex.Message);
        }
    }

    // ============================================================== 运行态（growth/focusState）

    private void LoadGrowth()
    {
        string raw = "";
        try { raw = App.Store != null ? App.Store.GetMeta("pet.growth") : ""; } catch { raw = ""; }
        Dictionary<string, object> m = string.IsNullOrEmpty(raw) ? null : MiniJson.Obj(MiniJson.TryParse(raw));
        growth = PetGrowth.Parse(m, NowMs(), TodayStr());
    }

    private void LoadFocus()
    {
        string raw = "";
        try { raw = App.Store != null ? App.Store.GetMeta("pet.focus") : ""; } catch { raw = ""; }
        Dictionary<string, object> m = string.IsNullOrEmpty(raw) ? null : MiniJson.Obj(MiniJson.TryParse(raw));
        focusState = PF.Parse(m);
    }

    private void LoadBehavior()
    {
        string raw = "";
        try { raw = App.Store != null ? App.Store.GetMeta("pet.behavior") : ""; } catch { raw = ""; }
        Dictionary<string, object> m = string.IsNullOrEmpty(raw) ? null : MiniJson.Obj(MiniJson.TryParse(raw));
        long bnow = NowMs();
        behavior = PetBehavior.Parse(m, bnow);
        if (behavior != null && behavior.LastInteractMs <= 0) behavior.LastInteractMs = bnow;
        PetBehavior.NormalizeDaily(behavior, TodayStr());
    }

    private void PersistGrowth()
    {
        if (App.Store == null) { growthDirty = false; return; }
        try { App.Store.SetMeta("pet.growth", MiniJson.Write(PetGrowth.ToMap(growth))); } catch { }
        growthDirty = false;
    }

    private void PersistFocus()
    {
        if (App.Store == null) { focusDirty = false; return; }
        try { App.Store.SetMeta("pet.focus", MiniJson.Write(PF.ToMap(focusState))); } catch { }
        focusDirty = false;
    }

    private void PersistBehavior()
    {
        if (App.Store == null || behavior == null) return;
        try { App.Store.SetMeta("pet.behavior", MiniJson.Write(PetBehavior.ToMap(behavior))); } catch { }
    }

    private void TickRuntime(long now)
    {
        // 番茄钟：每 tick（1s 粒度）判定完成。
        FocusTickResult r = PF.Tick(focusState, now);
        if (r.JustCompleted) OnFocusCompleted();
        focusDirty = true;

        // 养成：每 ~30s 衰减一次。
        growthTickCounter++;
        if (growthTickCounter >= 30)
        {
            growthTickCounter = 0;
            double dtHours = (now - growth.LastTickAt) / 3600000.0;
            growth = PetGrowth.Tick(growth, now, dtHours, IsStudying(), DateTime.Now.Hour, TodayStr());
            growthDirty = true;
        }

        long dtMs = _lastRuntimeMs > 0 ? now - _lastRuntimeMs : 50;
        if (dtMs < 0) dtMs = 50;
        _lastRuntimeMs = now;
        WorkSleepTicks(now, dtMs);

        if ((growthDirty || focusDirty) && now - lastPersistMs >= 5000)
        {
            PersistGrowth();
            PersistFocus();
            PersistBehavior();
            lastPersistMs = now;
        }
    }

    /// <summary>打工 / 睡觉轻量数值：学习态每 10s 50% 得 treats；睡眠态每 30s 精力 +4。</summary>
    private void WorkSleepTicks(long now, long dtMs)
    {
        bool behaved = false;
        bool working = state == PetState.Work || state == PetState.Think || state == PetState.Organize;
        if (working)
        {
            _workAccumMs += dtMs;
            _sleepAccumMs = 0;
            while (_workAccumMs >= PetBehavior.WorkTickMs)
            {
                _workAccumMs -= PetBehavior.WorkTickMs;
                bool ok = PetBehavior.WorkRoll(_rng.NextDouble(), PetBehavior.WorkSuccessProbability);
                if (ok)
                {
                    behavior.Treats++;
                    PlayActionOverride("work_success", now + 1500);
                    SpeakWhale(PetWhaleLines.Pick("workSuccess", _rng), false, false, "workSuccess");
                }
                else
                {
                    PlayActionOverride("work_fail", now + 1500);
                    SpeakWhale(PetWhaleLines.Pick("workFail", _rng), false, false, "workFail");
                }
                behaved = true;
            }
        }
        else
        {
            _workAccumMs = 0;
        }

        if (state == PetState.Sleep)
        {
            _sleepAccumMs += dtMs;
            while (_sleepAccumMs >= PetBehavior.SleepTickMs)
            {
                _sleepAccumMs -= PetBehavior.SleepTickMs;
                growth.Energy = ClampInt(growth.Energy + PetBehavior.SleepEnergyPerTick, 0, 100);
                growthDirty = true;
            }
        }
        else
        {
            _sleepAccumMs = 0;
        }

        if (behaved) PersistBehavior();
    }

    /// <summary>动作轨覆盖接线（渲染器图集缺失时自行回落状态轨）。</summary>
    private void PlayActionOverride(string track, long untilMs)
    {
        PetWhaleRenderer.PlayAction(track, untilMs);
    }

    private static int ClampInt(int v, int lo, int hi)
    {
        return v < lo ? lo : (v > hi ? hi : v);
    }

    private void OnFocusCompleted()
    {
        SetState("celebrate");
        lastLine = PickLine("focus");
        lastLineScene = "focus";
        SpeakWhale(lastLine, false, true, "focus");
        if (focusState.CountToStudy && App.Clock != null)
        {
            try { App.Clock.Record("studymoon", focusState.Minutes * 60); } catch { }
        }
    }

    private bool IsStudying()
    {
        return state == PetState.Work || state == PetState.Focus;
    }

    private static string TodayStr()
    {
        return DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    // ===================================================================== 输入

    private void OnMouseDown(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        MarkInteract(NowMs());
        dragging = true;
        // 拖拽期间保持鼠标捕获：移到透明区也不丢拖动（命中测试不影响捕获消息）。
        Capture = true;
        moved = false;
        dragOrigin = PointToScreen(e.Location);
        tracker.Clear();
        tracker.Add(dragOrigin.X, dragOrigin.Y, NowMs());
        longPress.Start();
        // 被拎起时暂停散步，松手后短暂歇脚。
        whalePauseUntilMs = NowMs() + 6000;
        whaleWalking = false;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!dragging) return;
        MarkInteract(NowMs());
        Point cur = PointToScreen(e.Location);
        if (Math.Abs(cur.X - dragOrigin.X) + Math.Abs(cur.Y - dragOrigin.Y) > 2) moved = true;
        if (pref.Form == "whale" && moved)
            UpdateWhaleFacing(cur.X - dragOrigin.X, cur.Y - dragOrigin.Y);
        PetRect wa = NearestScreen(cur.X, cur.Y);
        PetRect clamped = PetGeometry.ClampToBounds(
            new PetRect(cur.X - Width / 2, cur.Y - Height / 2, Width, Height), wa, DpiPx(8));
        Location = new Point(clamped.X, clamped.Y);
        dragOrigin = cur;
        tracker.Add(cur.X, cur.Y, NowMs());
        if (speech != null && speech.IsSpeaking) speech.RefreshPosition();
    }

    private void OnMouseUp(object sender, MouseEventArgs e)
    {
        dragging = false;
        Capture = false;
        longPress.Stop();
        if (App.Exiting) return;
        whalePosValid = false;
        whalePauseUntilMs = NowMs() + 2800;
        // 拖动松手：50% 概率甩一句拖拽台词（对齐上游 drag 台词）。
        if (pref.Form == "whale" && moved && _rng.NextDouble() < 0.50)
        {
            SpeakWhale(PetWhaleLines.Pick("drag", _rng), false, false, "drag");
        }
        double vx, vy;
        tracker.VelocityPxPerSec(out vx, out vy);
        if (PetPhysics.ShouldFling(vx, vy, DpiK()))
        {
            StartFling(vx, vy);
        }
        else
        {
            double x = Location.X, y = Location.Y;
            PetPhysics.SnapIfNearEdge(ref x, ref y, Width, Height, Screens(), DpiPx(24), DpiK());
            Location = new Point((int)x, (int)y);
            PersistPosition();
        }
    }

    private void OnMouseClick(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || moved) return;
        longPress.Stop();
        long now = NowMs();

        // 躺平期间：不打开 AI 助手，只嘀咕 zzZ。
        if (lyingDown)
        {
            singleClick.Stop();
            SpeakWhale(PetWhaleLines.Pick("lie", _rng), false, true, "lie");
            return;
        }

        MarkInteract(now);

        // 连点 4 次（2.6s 窗口内）→ 躺平。
        int count = PetBehavior.AddClick(_clickTimes, now);
        if (PetBehavior.LieDownTriggered(count))
        {
            StartLieDown(now);
            return;
        }

        singleClick.Stop();
        singleClick.Start();

        // 触摸分区：按窗口高度占比裁决头 / 身体 / 腿，写亲密度并播分区台词。
        double ratio = Height > 0 ? e.Location.Y / (double)Height : 0.0;
        PetTouchOutcome touch = PetBehavior.ApplyTouch(PetBehavior.TouchZone(ratio), _rng.NextDouble());
        growth.Intimacy = ClampInt(growth.Intimacy + touch.IntimacyDelta, 0, 100);
        growthDirty = true;
        SpeakWhale(PetWhaleLines.Pick(touch.LineScene, _rng), false, false, touch.LineScene);

        // 鲸鱼娘单击先蹦一下（"回嘴"由随后打开的助手面板承担），保留单击唤起助手的原行为。
        if (pref.Form == "whale" && state != PetState.Happy)
        {
            SetState("happy");
            whalePauseUntilMs = now + 2600;
        }

        // jyn 皮肤：按概率播单击动作轨（图集缺失由渲染器回落 idle）。
        if (pref.Form == "whale" && PetWhaleRenderer.IsJynSkin)
        {
            string track = PetBehavior.PickJynClickAction(pref.Skin, _rng.NextDouble());
            if (!string.IsNullOrEmpty(track)) PlayActionOverride(track, now + 1600);
        }

        if (pref.Form == "whale" && _rng.NextDouble() < 0.60)
        {
            SpeakWhale(PetWhaleLines.Pick("react", _rng), false, false, "react");
        }
    }

    private void OnMouseDoubleClick(object sender, MouseEventArgs e)
    {
        singleClick.Stop();
        if (e.Button != MouseButtons.Left || moved || App.Exiting) return;
        MarkInteract(NowMs());
        // 鲸鱼娘双击打开零食盘；其余形态保持双击打开工作台。
        if (pref.Form == "whale")
        {
            if (speech != null) { try { speech.HideNow(); } catch { } }
            if (foodPanel != null) { RefreshFoodPanelStock(); try { foodPanel.ShowFor(this); } catch { } }
            return;
        }
        if (App.MainWin != null) App.MainWin.ShowWorkbench();
    }

    private void OnMouseEnter()
    {
        preHover = state;
        SetState("hover");
    }

    private void OnMouseLeave()
    {
        if (state == PetState.Hover)
        {
            state = preHover == PetState.Hover ? PetState.Idle : preHover;
            stateSinceMs = NowMs();
            RenderFrame();
        }
    }

    /// <summary>长按 500ms：摸头反应（happy 五变体）+ 亲密度增长 + 台词。</summary>
    private void DoPetHead()
    {
        if (moved || IsDisposed || App.Exiting) return;
        PetGrowth.Pet(growth, NowMs());
        growthDirty = true;
        PersistGrowth();

        PetActionDef def = PetActionRegistry.Get("happy");
        if (def != null && def.Variants.Length > 0)
            stateVariant = def.Variants[_rng.Next(def.Variants.Length)];
        SetState("happy");

        lastLine = PickLine("click");
        lastLineScene = "click";
        SpeakWhale(lastLine, false, true, "click");
    }

    // ================================================================== 甩飞物理

    private void StartFling(double vx, double vy)
    {
        fling = new PetFlingState
        {
            X = Location.X,
            Y = Location.Y,
            Vx = vx,
            Vy = vy,
            W = Width,
            H = Height
        };
        SetState("fling");
        flingTimer.Start();
    }

    private void OnFlingTick()
    {
        if (fling == null) return;
        try
        {
            bool bounced, landed;
            PetPhysics.Step(ref fling, 16, Screens(), out bounced, out landed, DpiK());
            Location = new Point((int)fling.X, (int)fling.Y);
            if (speech != null && speech.IsSpeaking) speech.RefreshPosition();
            if (landed)
            {
                flingTimer.Stop();
                PetPhysics.SnapIfNearEdge(ref fling.X, ref fling.Y, Width, Height, Screens(), DpiPx(24), DpiK());
                Location = new Point((int)fling.X, (int)fling.Y);
                fling = null;
                SetState("idle");
                PersistPosition();
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine("PetWindow fling: " + ex.Message);
            flingTimer.Stop();
            fling = null;
        }
    }

    // ============================================================== 鲸鱼娘自由散步

    /// <summary>复位鲸鱼娘散步状态（切到其它形态时调用）。</summary>
    private void ResetWhaleRoam()
    {
        whaleView = PetWhaleRenderer.ViewFront;
        whaleFlip = false;
        whaleAppliedView = PetWhaleRenderer.ViewFront;
        whaleAppliedFlip = false;
        whaleWalkWeight = 0;
        whaleWalkPhase = 0;
        whaleWalking = false;
        whalePosValid = false;
        whaleNextDecisionMs = 0;
        whalePauseUntilMs = 0;
        whaleCurSpeed = 0;
        whaleCrossT = 0;
        whaleTurnUntilMs = 0;
        whaleSettleUntilMs = 0;
        TurnWeight = 0;
        TurnDir = 0;
        StopWeight = 0;
        SpeedNorm = 0;
    }

    /// <summary>按散步方向向量切换三视图：横向走用侧面（向右镜像），向上用背面，向下用正面。</summary>
    private void UpdateWhaleFacingFromDir()
    {
        int view; bool flip;
        DecideFacing(Math.Abs(whaleDirX), Math.Abs(whaleDirY), whaleDirX > 0, whaleDirY < 0, out view, out flip);
        SetFacingTarget(view, flip, NowMs());
    }

    /// <summary>拖拽方向 → 朝向（拖向哪边就朝哪边）。</summary>
    private void UpdateWhaleFacing(double dx, double dy)
    {
        if (Math.Abs(dx) + Math.Abs(dy) < 1.0) return;
        int view; bool flip;
        DecideFacing(Math.Abs(dx), Math.Abs(dy), dx > 0, dy < 0, out view, out flip);
        SetFacingTarget(view, flip, NowMs());
    }

    /// <summary>按分量裁决目标视图 / 镜像（纯几何，不写状态）。</summary>
    private static void DecideFacing(double ax, double ay, bool xPositive, bool yNegative, out int view, out bool flip)
    {
        if (ax >= ay * 0.82) { view = PetWhaleRenderer.ViewSide; flip = xPositive; }
        else if (yNegative) { view = PetWhaleRenderer.ViewBack; flip = false; }
        else { view = PetWhaleRenderer.ViewFront; flip = false; }
    }

    /// <summary>
    /// 设定朝向目标：与当前目标不一致时启动平滑转向——先抬 <see cref="TurnWeight"/>、记录
    /// <see cref="TurnDir"/>，延迟约 150ms（配合 whaleCrossT 交叉淡化）再切 applied 视图，避免瞬间镜像。
    /// </summary>
    private void SetFacingTarget(int view, bool flip, long now)
    {
        if (whaleView == view && whaleFlip == flip) return;
        bool horizontalFlip = whaleView == PetWhaleRenderer.ViewSide && view == PetWhaleRenderer.ViewSide && whaleFlip != flip;
        whaleView = view;
        whaleFlip = flip;
        TurnDir = horizontalFlip ? (flip ? 1f : -1f) : 0f;
        whaleTurnUntilMs = now + 150;
    }

    /// <summary>
    /// 鲸鱼娘活动调度（移植自 dafeiyu-pet 的 wander / follow / still 三模式）：
    /// wander 随机八方向溜达、follow 跟随鼠标、still 原地待机；待机小动作与随机台词在此触发。
    /// </summary>
    private void StepWhaleRoam(long now)
    {
        double dt = whaleLastTickMs > 0 ? (now - whaleLastTickMs) / 1000.0 : 0.05;
        whaleLastTickMs = now;
        if (dt <= 0) dt = 0.05;
        if (dt > 0.25) dt = 0.25;

        // 交叉淡化权重按墙钟衰减到 0（视图切换由 OnPaint 记录旧视图并置 1）。
        whaleCrossT = Math.Max(0.0, whaleCrossT - dt * 5.0);

        bool whaleLike = pref.Form == "whale" && pref.Animations && !dragging && fling == null &&
                         !autoHidden && Visible && !App.Exiting && !_drifted && !lyingDown;
        bool roamableState = state == PetState.Idle || state == PetState.Work || state == PetState.Think || state == PetState.Organize;
        if (!whaleLike || !roamableState)
        {
            whaleWalking = false;
            whaleCurSpeed = 0;
            if (whaleWalkWeight > 0.001) whaleWalkWeight = Math.Max(0, whaleWalkWeight - dt * 6.0);
            whalePosValid = false;
            UpdateFacingAndMotion(now, dt);
            return;
        }

        if (!whalePosValid)
        {
            whalePosX = Location.X; whalePosY = Location.Y; whalePosValid = true;
            whaleNextDecisionMs = now + 1500 + _rng.Next(0, 1500);
        }

        // 待机小动作 + 随机台词（wander 歇脚 / follow 停留 / still 待机都会触发）。
        MaybeWhaleIdleAction(now);

        if (pref.WhaleMode == "still")
        {
            // 原地待着：不移动，仅保持呼吸与待机姿态。
            whaleWalking = false;
            whaleCurSpeed = 0;
            whaleWalkWeight += (0.0 - whaleWalkWeight) * Math.Min(1.0, dt * 7.0);
            whaleWalkPhase += dt * 1.2;
        }
        else if (now < whalePauseUntilMs)
        {
            whaleWalking = false;
            whaleCurSpeed += (0.0 - whaleCurSpeed) * Math.Min(1.0, dt * 5.0);
            whaleWalkWeight += (0.0 - whaleWalkWeight) * Math.Min(1.0, dt * 7.0);
            whaleWalkPhase += dt * 1.2;
        }
        else if (pref.WhaleMode == "follow") FollowWhale(now, dt);
        else WanderWhale(now, dt);

        UpdateFacingAndMotion(now, dt);
    }

    /// <summary>
    /// 每 tick 收口：转向过渡到期后落地 applied 视图；平滑 <see cref="TurnWeight"/> /
    /// <see cref="StopWeight"/>；按当前速度与目标速度折算 <see cref="SpeedNorm"/>。
    /// </summary>
    private void UpdateFacingAndMotion(long now, double dt)
    {
        // 延迟到期后再把 applied 视图切到目标；过渡期间由 crossfade 承担。
        if ((whaleAppliedView != whaleView || whaleAppliedFlip != whaleFlip) && now >= whaleTurnUntilMs)
        {
            whaleAppliedView = whaleView;
            whaleAppliedFlip = whaleFlip;
        }

        bool turning = whaleAppliedView != whaleView || whaleAppliedFlip != whaleFlip || now < whaleTurnUntilMs;
        double turnTarget = turning ? 1.0 : 0.0;
        double tw = TurnWeight;
        tw += (turnTarget - tw) * Math.Min(1.0, dt * 8.0);
        if (!turning && tw < 0.02) { tw = 0; TurnDir = 0f; }
        TurnWeight = (float)tw;

        // 停步：行走 → 0；刚停下进入 600ms settle 保持 1，随后回落 0。
        if (!whaleWalking && StopWeight < 0.01 && whaleSettleUntilMs == 0) whaleSettleUntilMs = now + 600;
        if (whaleWalking) whaleSettleUntilMs = 0;
        double stopTarget = whaleWalking ? 0.0 : (now < whaleSettleUntilMs ? 1.0 : 0.0);
        double sw = StopWeight;
        sw += (stopTarget - sw) * Math.Min(1.0, dt * 6.0);
        if (whaleWalking && sw < 0.02) sw = 0;
        StopWeight = (float)sw;

        double targetSpeed = pref.WhaleMode == "follow" ? 95.0 * DpiK() : 42.0 * DpiK();
        SpeedNorm = (float)Math.Min(1.0, Math.Abs(whaleCurSpeed) / Math.Max(1.0, targetSpeed));
    }

    /// <summary>wander 模式：八方向随机走动，34% 概率歇脚；速度平滑加减速。</summary>
    private void WanderWhale(long now, double dt)
    {
        if (now >= whaleNextDecisionMs)
        {
            if (whaleWalking) PersistPositionQuiet();
            if (_rng.NextDouble() < 0.34)
            {
                // 歇脚：停 1.6–4.2 秒，期间保持当前朝向呼吸张望。
                whaleWalking = false;
                whalePauseUntilMs = now + 1600 + _rng.Next(0, 2600);
                whaleNextDecisionMs = whalePauseUntilMs + 40;
            }
            else
            {
                int dir = _rng.Next(8); // 8 方向：0=右 2=下 4=左 6=上
                double ang = dir * Math.PI / 4.0;
                whaleDirX = Math.Cos(ang); whaleDirY = Math.Sin(ang);
                if (Math.Abs(whaleDirX) < 1e-6) whaleDirX = 0;
                if (Math.Abs(whaleDirY) < 1e-6) whaleDirY = 0;
                whaleWalking = true;
                whaleNextDecisionMs = now + 2300 + _rng.Next(0, 3200);
                UpdateWhaleFacingFromDir();
            }
        }

        double target = whaleWalking ? 1.0 : 0.0;
        whaleWalkWeight += (target - whaleWalkWeight) * Math.Min(1.0, dt * 7.0);
        if (!whaleWalking)
        {
            whaleCurSpeed += (0.0 - whaleCurSpeed) * Math.Min(1.0, dt * 5.0);
            whaleWalkPhase += dt * 1.2;
            return;
        }

        whaleWalkPhase += dt * 8.6;
        double k = DpiK();
        double targetSpeed = 42.0 * k; // 逻辑 42 px/s，走路不慌不忙
        whaleCurSpeed += (targetSpeed - whaleCurSpeed) * Math.Min(1.0, dt * 5.0);
        if (Math.Abs(whaleCurSpeed) <= 0.1) return;

        double nx = whalePosX + whaleDirX * whaleCurSpeed * dt;
        double ny = whalePosY + whaleDirY * whaleCurSpeed * dt;
        PetRect wa = NearestScreen((int)(nx + Width / 2.0), (int)(ny + Height / 2.0));
        if (!wa.IsEmpty)
        {
            int m = DpiPx(6);
            int minX = wa.X + m, maxX = wa.Right - m - Width;
            int minY = wa.Y + m, maxY = wa.Bottom - m - Height;
            if (nx < minX) { nx = minX; whaleDirX = Math.Abs(whaleDirX); }
            else if (nx > maxX) { nx = maxX; whaleDirX = -Math.Abs(whaleDirX); }
            if (ny < minY) { ny = minY; whaleDirY = Math.Abs(whaleDirY); }
            else if (ny > maxY) { ny = maxY; whaleDirY = -Math.Abs(whaleDirY); }
        }
        whalePosX = nx; whalePosY = ny;
        UpdateWhaleFacingFromDir();
        CommitWhaleLocation();
    }

    /// <summary>follow 模式：朝向鼠标移动，光标进入身边 100 逻辑 px 范围即停住。</summary>
    private void FollowWhale(long now, double dt)
    {
        double k = DpiK();
        Point cursor = System.Windows.Forms.Cursor.Position;
        int pad = DpiPx(100);
        bool near = cursor.X >= Location.X - pad && cursor.X <= Location.X + Width + pad &&
                    cursor.Y >= Location.Y - pad && cursor.Y <= Location.Y + Height + pad;
        if (near)
        {
            whaleWalking = false;
            whaleCurSpeed += (0.0 - whaleCurSpeed) * Math.Min(1.0, dt * 5.0);
            whaleWalkWeight += (0.0 - whaleWalkWeight) * Math.Min(1.0, dt * 7.0);
            whaleWalkPhase += dt * 1.2;
            return;
        }

        double tx = cursor.X - Width / 2.0;
        double ty = cursor.Y - 90.0 * k;
        PetRect wa = NearestScreen(cursor.X, cursor.Y);
        if (!wa.IsEmpty)
        {
            int m = DpiPx(6);
            tx = Math.Max(wa.X + m, Math.Min(wa.Right - m - Width, tx));
            ty = Math.Max(wa.Y + m, Math.Min(wa.Bottom - m - Height, ty));
        }

        double dx = tx - whalePosX;
        double dy = ty - whalePosY;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < 12.0)
        {
            whaleWalking = false;
            whaleCurSpeed += (0.0 - whaleCurSpeed) * Math.Min(1.0, dt * 5.0);
            whalePauseUntilMs = now + 800 + _rng.Next(0, 1000);
            return;
        }

        whaleWalking = true;
        whaleWalkWeight += (1.0 - whaleWalkWeight) * Math.Min(1.0, dt * 7.0);
        whaleWalkPhase += dt * 8.6;
        double targetSpeed = 95.0 * k;
        whaleCurSpeed += (targetSpeed - whaleCurSpeed) * Math.Min(1.0, dt * 5.0);
        if (Math.Abs(whaleCurSpeed) <= 0.1) return;

        double step = whaleCurSpeed * dt;
        whalePosX += dx / dist * step;
        whalePosY += dy / dist * step;
        UpdateWhaleFacing(dx, dy);
        CommitWhaleLocation();
    }

    /// <summary>提交鲸鱼娘位置：写回偏好坐标，并刷新台词气泡锚点。</summary>
    private void CommitWhaleLocation()
    {
        Point loc = new Point((int)Math.Round(whalePosX), (int)Math.Round(whalePosY));
        if (loc.X != Location.X || loc.Y != Location.Y)
        {
            Location = loc;
            pref.X = loc.X; pref.Y = loc.Y;
            if (speech != null && speech.IsSpeaking) speech.RefreshPosition();
        }
    }

    /// <summary>台词助手：一律走专用台词气泡（PetSpeechBubble），不再回退旧信息气泡。</summary>
    private void SpeakWhale(string text, bool inner = false, bool force = false, string scene = null)
    {
        if (string.IsNullOrEmpty(text)) return;
        long now = NowMs();
        // 同文本 2 秒内且非强制不重复（对齐上游 say 去重）。
        if (!force && speech != null && speech.IsSpeaking &&
            text == lastWhaleSpeech && now - lastWhaleSpeechMs < 2000) return;
        lastWhaleSpeech = text;
        lastWhaleSpeechMs = now;
        lastLine = text;
        lastLineScene = scene ?? (inner ? "inner" : "react");
        if (speech != null) { try { speech.Say(text, inner); } catch { } }
    }

    // ============================================================== V11.10.0 行为接线

    /// <summary>标记一次用户交互：刷新闲置时间戳；若已漂移则回到 home 位置。</summary>
    private void MarkInteract(long now)
    {
        if (behavior != null) behavior.LastInteractMs = now;
        if (_drifted) RestoreHome();
    }

    /// <summary>启动躺平：帧冻结 + 压扁倾斜，6 秒后由 <see cref="CheckLieDown"/> 唤醒。</summary>
    private void StartLieDown(long now)
    {
        lyingDown = true;
        lieDownUntilMs = now + PetBehavior.LieDownMs;
        _clickTimes.Clear();
        singleClick.Stop();
        PetWhaleRenderer.FreezeAnim = true;
        PetWhaleRenderer.LieDown = true;
        whalePauseUntilMs = lieDownUntilMs;
        SpeakWhale(PetWhaleLines.Pick("lie", _rng), false, true, "lie");
    }

    /// <summary>躺平到时唤醒：复位冻结姿态并播一句醒来台词。</summary>
    private void CheckLieDown(long now)
    {
        if (!lyingDown || now < lieDownUntilMs) return;
        lyingDown = false;
        PetWhaleRenderer.FreezeAnim = false;
        PetWhaleRenderer.LieDown = false;
        SetState("idle");
        SpeakWhale(PetWhaleLines.Pick("lieWake", _rng), false, true, "lieWake");
    }

    /// <summary>闲置 10 分钟漂移到最近屏幕角落（仅视觉移动，不写偏好坐标）；交互即回 home。</summary>
    private void CheckIdleDrift(long now)
    {
        if (dragging || fling != null || autoHidden || !Visible || App.Exiting || lyingDown) return;
        if (state == PetState.Drag || state == PetState.Fling) return;
        bool idle = behavior != null && now - behavior.LastInteractMs > PetBehavior.IdleCornerMs;
        if (idle && !_drifted)
        {
            _homePos = Location;
            _homeValid = true;
            Location = NearestCorner();
            _drifted = true;
            whalePauseUntilMs = long.MaxValue;
            whaleWalking = false;
            whaleWalkWeight = 0;
        }
        else if (!idle && _drifted)
        {
            RestoreHome();
        }
    }

    /// <summary>漂移结束回到 home 位置（不写 pref.X/Y、不 PersistPosition）。</summary>
    private void RestoreHome()
    {
        if (_homeValid) Location = _homePos;
        _drifted = false;
        whalePauseUntilMs = 0;
    }

    /// <summary>当前所在屏幕工作区的四个角，取离当前窗口最近的一个。</summary>
    private Point NearestCorner()
    {
        PetRect wa = NearestScreen(Location.X, Location.Y);
        int m = DpiPx(12);
        int xL = wa.X + m, xR = wa.Right - m - Width;
        int yT = wa.Y + m, yB = wa.Bottom - m - Height;
        Point[] corners = { new Point(xL, yT), new Point(xR, yT), new Point(xL, yB), new Point(xR, yB) };
        Point cur = Location;
        Point best = corners[3];
        long bestD = long.MaxValue;
        foreach (Point c in corners)
        {
            long d = (long)(Math.Pow(c.X - cur.X, 2) + Math.Pow(c.Y - cur.Y, 2));
            if (d < bestD) { bestD = d; best = c; }
        }
        return best;
    }

    /// <summary>右键叫法：fat 生气计数 / jing 开心计数，当日计数跨日由纯逻辑重置。</summary>
    private void CallPet(string kind)
    {
        long now = NowMs();
        MarkInteract(now);
        string today = TodayStr();
        if (kind == "fat")
        {
            PetBehavior.RecordFat(behavior, now, today);
            SetState("happy");
            PlayActionOverride("angry", now + 2200);
            SpeakWhale(PetWhaleLines.Pick("fat", _rng), false, true, "fat");
        }
        else
        {
            PetBehavior.RecordJing(behavior, now, today);
            SetState("happy");
            SpeakWhale(PetWhaleLines.Pick("jing", _rng), false, true, "jing");
        }
        PersistBehavior();
    }

    /// <summary>启动问候：首见 shy / 久别 reunited / 次日 greet-cold·greet-warm，每天最多一次。</summary>
    private void MaybeStartupGreeting()
    {
        if (behavior == null) return;
        long now = NowMs();
        string today = TodayStr();
        PetGreetKind kind = PetBehavior.DecideGreeting(behavior, now, today);
        if (kind == PetGreetKind.None)
        {
            behavior.LastSeenMs = now;
            PersistBehavior();
            return;
        }
        if (behavior.FirstSeenMs <= 0) behavior.FirstSeenMs = now;
        behavior.GreetDate = today;
        behavior.LastSeenMs = now;
        string scene = PetBehavior.GreetScene(kind);
        SpeakWhale(PetWhaleLines.Pick(scene, _rng), false, true, scene);
        PersistBehavior();
    }

    /// <summary>待机小动作：低概率蹦跳 / 摇摆 / 伸展停顿；台词按 45s 间隔随机心声或日常。</summary>
    private void MaybeWhaleIdleAction(long now)
    {
        if (pref.Form != "whale" || dragging || fling != null) return;
        if (!(state == PetState.Idle || state == PetState.Work || state == PetState.Think || state == PetState.Organize)) return;

        if (_rng.NextDouble() < 0.002)
        {
            double roll = _rng.NextDouble();
            if (roll < 0.35)
            {
                // 蹦跳：happy 单次态由状态机自动回落 Idle。
                SetState("happy");
                whalePauseUntilMs = now + 900;
            }
            else if (roll < 0.60)
            {
                // 摇摆：复用 happy 弹跳姿态。
                SetState("happy");
                whalePauseUntilMs = now + 900;
            }
            else if (roll < 0.80)
            {
                // 伸展：保持 Idle，短暂停顿（Stretch 为循环态，避免卡住不回落）。
                whalePauseUntilMs = now + 1400;
            }
        }

        // 待机台词：距上次鲸鱼台词 >= 45s；20% 心声 / 80% 日常；正在说话时不抢占。
        if (pref.Lines.Enabled && now - lastWhaleSpeechMs >= 45000)
        {
            if (speech == null || !speech.IsSpeaking)
            {
                bool inner = _rng.NextDouble() < 0.20;
                SpeakWhale(PetWhaleLines.Pick(inner ? "inner" : "idle", _rng), inner, false, inner ? "inner" : "idle");
                lastWhaleSpeechMs = now;
            }
        }
    }

    /// <summary>硬件状态巡检：仅 whale 形态运行；后台线程取提醒文案，回 UI 线程播报。</summary>
    private void CheckSysMonitor(long now)
    {
        if (pref.Form != "whale" || !pref.SysMonitor || sysCheckBusy) return;
        if (now < nextSysCheckMs) return;
        sysCheckBusy = true;
        nextSysCheckMs = now + 1000;
        Task.Run(delegate
        {
            string w = null;
            try { w = sysMonitor != null ? sysMonitor.Check() : null; } catch { w = null; }
            try
            {
                if (IsDisposed) { sysCheckBusy = false; return; }
                BeginInvoke((MethodInvoker)delegate
                {
                    sysCheckBusy = false;
                    if (!IsDisposed && w != null) SpeakWhale(w, false, true);
                });
            }
            catch { sysCheckBusy = false; }
        });
    }

    // ============================================================== 旧信息气泡（v4 起停用）

    /// <summary>
    /// 旧信息气泡刷新入口（public 签名保留，供 RPC / 旧外部调用兼容）。
    /// v4 起旧 <c>PetBubble</c> 已不再实例化，本方法为安全空操作；台词一律走 <see cref="PetSpeechBubble"/>。
    /// </summary>
    public void RefreshBubbleData()
    {
        // 有意留空：旧余额 / 用量 / 学习计时 / 专注倒计时信息气泡不再显示于桌面。
    }

    // ================================================================== 头像

    /// <summary>从 meta 加载自定义头像，失败回落内置默认。</summary>
    private void LoadAvatar()
    {
        Image builtin = PetAvatar.LoadDefault();
        Image custom = null;
        LastAvatarError = "";
        string raw = "";
        try { raw = App.Store != null ? App.Store.GetMeta("pet.avatar") : ""; } catch { raw = ""; }
        if (!string.IsNullOrEmpty(raw))
        {
            string err;
            custom = PetAvatar.LoadFromBase64(raw, out err);
            if (custom == null) LastAvatarError = err;
        }
        if (art != null) art.Dispose();
        art = custom ?? builtin;
        if (custom != null && builtin != null) builtin.Dispose();
    }

    /// <summary>解码、校验并持久化自定义头像；返回 null 时 <paramref name="error"/> 给出原因。</summary>
    public string SetAvatarFromBase64(string dataUrl, out string error)
    {
        Image img = PetAvatar.LoadFromBase64(dataUrl, out error);
        if (img == null) return null;
        byte[] bytes = null;
        try
        {
            using (var ms = new MemoryStream())
            {
                img.Save(ms, ImageFormat.Png);
                bytes = ms.ToArray();
            }
            if (App.Store == null) throw new InvalidDataException("数据目录尚未初始化");
            App.Store.SetMeta("pet.avatar", Convert.ToBase64String(bytes));
        }
        catch (Exception ex)
        {
            error = "无法识别的图片格式（WebP 请先转换为 PNG / JPG）：" + ex.Message;
            img.Dispose();
            return null;
        }
        img.Dispose();
        LastAvatarError = "";
        LoadAvatar();
        return "ok";
    }

    /// <summary>清除自定义头像，恢复内置默认。</summary>
    public void ResetAvatar()
    {
        try { if (App.Store != null) App.Store.SetMeta("pet.avatar", ""); } catch { }
        LastAvatarError = "";
        LoadAvatar();
    }

    // ============================================================== 自动隐藏 / 省电

    private bool IsOnBattery()
    {
        try { return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; }
        catch { return false; }
    }

    private void OnAutoHideTick()
    {
        if (IsDisposed || App.Exiting) return;
        if (!pref.AutoHide)
        {
            if (autoHidden) RestoreFromAutoHide();
            return;
        }
        PetForegroundInfo fg = ProbeForeground();
        PetScreenBox[] screens = ScreenBoxes();
        int selfPid = Process.GetCurrentProcess().Id;
        bool hide = PetAutoHide.ShouldHide(fg, screens, pref.AutoHide, selfPid);
        if (hide)
        {
            if (!autoHidden)
            {
                hideSnapshot = Location;
                autoHidden = true;
                autoHideReason = "fullscreen";
                Hide();
                StopTimers();
            }
        }
        else
        {
            nonFullCount++;
            if (autoHidden && nonFullCount >= 2) RestoreFromAutoHide();
        }
    }

    private void RestoreFromAutoHide()
    {
        autoHidden = false;
        autoHideReason = "";
        nonFullCount = 0;
        try { Location = hideSnapshot; } catch { }
        Show();
        StartTimers();
    }

    private PetForegroundInfo ProbeForeground()
    {
        var fg = new PetForegroundInfo();
        IntPtr h = GetForegroundWindow();
        if (h == IntPtr.Zero) return fg;
        RECT rc;
        GetWindowRect(h, out rc);
        fg.Rect = new PetScreenBox(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
        var sb = new StringBuilder(256);
        GetClassName(h, sb, sb.Capacity);
        fg.ClassName = sb.ToString();
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        fg.ProcessId = (int)pid;
        try { fg.ProcessName = Process.GetProcessById((int)pid).ProcessName; } catch { }
        return fg;
    }

    private static PetScreenBox[] ScreenBoxes()
    {
        var list = new List<PetScreenBox>();
        foreach (Screen scr in Screen.AllScreens)
        {
            Rectangle wa = scr.WorkingArea;
            list.Add(new PetScreenBox(wa.X, wa.Y, wa.Width, wa.Height));
        }
        return list.ToArray();
    }

    private PetRect[] Screens()
    {
        var list = new List<PetRect>();
        foreach (Screen scr in Screen.AllScreens)
        {
            Rectangle wa = scr.WorkingArea;
            list.Add(new PetRect(wa.X, wa.Y, wa.Width, wa.Height));
        }
        return list.ToArray();
    }

    private PetRect NearestScreen(int x, int y)
    {
        return PetGeometry.NearestScreen(x, y, Screens());
    }

    private Point ClampToWorkArea(Point p)
    {
        PetRect wa = NearestScreen(p.X, p.Y);
        PetRect r = PetGeometry.ClampToBounds(new PetRect(p.X, p.Y, Width, Height), wa, DpiPx(8));
        return new Point(r.X, r.Y);
    }

    /// <summary>把当前窗口夹回所在屏幕工作区内（不写偏好）。</summary>
    private void ClampToWorkArea()
    {
        Location = ClampToWorkArea(Location);
    }

    /// <summary>「回到屏幕内」：夹回可用工作区并持久化当前位置。</summary>
    private void MoveBackToScreen()
    {
        Location = ClampToWorkArea(Location);
        PersistPosition();
    }

    // ==================================================================== 热键

    /// <summary>注册 / 刷新全局热键（截图 / 选区）。</summary>
    public void ApplyHotkeys(Dictionary<string, object> settings)
    {
        if (IsHandleCreated)
        {
            UnregisterHotKey(Handle, HK_CAPTURE);
            UnregisterHotKey(Handle, HK_SELECTION);
        }
        Dictionary<string, object> sc = settings != null && settings.ContainsKey("shortcuts")
            ? MiniJson.Obj(settings["shortcuts"]) : null;
        string cap = sc != null ? MiniJson.Str(sc, "capture", "Alt+Q") : "Alt+Q";
        string sel = sc != null ? MiniJson.Str(sc, "selection", "Alt+Shift+S") : "Alt+Shift+S";
        if (string.IsNullOrWhiteSpace(cap)) cap = "Alt+Q";
        if (string.IsNullOrWhiteSpace(sel)) sel = "Alt+Shift+S";

        int mod, vk;
        CaptureHotkeyOk = !IsHandleCreated || (PetHotkey.Parse(cap, out mod, out vk) && RegisterHotKey(Handle, HK_CAPTURE, mod, vk));
        SelectionHotkeyOk = !IsHandleCreated || (PetHotkey.Parse(sel, out mod, out vk) && RegisterHotKey(Handle, HK_SELECTION, mod, vk));
        HotkeyMessage = CaptureHotkeyOk
            ? "快捷键已生效：" + cap
            : "快捷键 " + cap + " 被其他程序占用，可在托盘或按钮中截图";
    }

    /// <summary>句柄创建后按存档注册热键。</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyHotkeys(App.Store != null ? App.Store.LoadSettings() : null);
        ApplyPassThrough();
    }

    /// <summary>WM_HOTKEY / WM_NCHITTEST 分发：热键走截图流程；透明像素命中穿透。</summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312)
        {
            int id = m.WParam.ToInt32();
            if (id == HK_CAPTURE || id == HK_SELECTION)
            {
                BeginInvoke((MethodInvoker)delegate { App.ShowCapture(); });
                return;
            }
        }
        if (m.Msg == WM_NCHITTEST)
        {
            long lp = m.LParam.ToInt64();
            int sx = (short)(lp & 0xFFFF);
            int sy = (short)((lp >> 16) & 0xFFFF);
            m.Result = (IntPtr)NcHitTest(sx, sy);
            return;
        }
        base.WndProc(ref m);
    }

    /// <summary>
    /// 命中测试：穿透模式整窗 HTTRANSPARENT；否则按当前帧 alpha 掩码判定，
    /// 透明像素（alpha &lt; 24）返回 HTTRANSPARENT，不透明像素返回 HTCLIENT。
    /// </summary>
    private int NcHitTest(int screenX, int screenY)
    {
        if (pref.PassThrough) return HTTRANSPARENT;
        Point client = PointToClient(new Point(screenX, screenY));
        if (client.X < 0 || client.Y < 0 || client.X >= Width || client.Y >= Height) return HTTRANSPARENT;
        if (_surface != null && _surface.HitMaskReady)
            return _surface.HitTest(client.X, client.Y, HitAlphaThreshold) ? HTCLIENT : HTTRANSPARENT;
        return HTCLIENT;
    }

    private void UnregisterHotkeys()
    {
        if (!IsHandleCreated) return;
        try
        {
            UnregisterHotKey(Handle, HK_CAPTURE);
            UnregisterHotKey(Handle, HK_SELECTION);
        }
        catch { }
    }

    // ===================================================================== 菜单

    private ToolStripMenuItem _topmostItem;
    private ToolStripMenuItem _passThroughItem;
    private ToolStripMenuItem _autoStartItem;
    private ToolStripMenuItem _modeMenu;
    private readonly List<ToolStripMenuItem> _modeItems = new List<ToolStripMenuItem>();
    private readonly List<ToolStripMenuItem> _sizeItems = new List<ToolStripMenuItem>();
    private readonly List<ToolStripMenuItem> _skinItems = new List<ToolStripMenuItem>();

    private void BuildMenu()
    {
        ContextMenuStrip menu = new ContextMenuStrip();

        // ① 动作组（提问入口保留，文案与上游一致）
        menu.Items.Add("打开工作台", null, delegate { if (App.MainWin != null) App.MainWin.ShowWorkbench(); });
        menu.Items.Add("问 AI · 解题 / 用量与余额", null, delegate { App.ShowAssistant(); });
        menu.Items.Add("题目截图（Alt+Q）", null, delegate { App.ShowCapture(); });
        menu.Items.Add(new ToolStripSeparator());

        // ② 模式子菜单：自由散步 / 跟随鼠标 / 原地待着。
        _modeMenu = new ToolStripMenuItem("模式");
        string[][] modeKinds = new string[][]
        {
            new[] { "wander", "自由散步" },
            new[] { "follow", "跟随鼠标" },
            new[] { "still", "原地待着" }
        };
        foreach (string[] kv in modeKinds)
        {
            string mode = kv[0];
            ToolStripMenuItem it = new ToolStripMenuItem(kv[1]) { Tag = mode, Checked = pref.WhaleMode == mode };
            it.Click += delegate { SetWhaleMode(mode); };
            _modeItems.Add(it);
            _modeMenu.DropDownItems.Add(it);
        }
        menu.Items.Add(_modeMenu);

        // 大小子菜单：小 0.9 / 中 1.15 / 大 1.5（对齐上游视觉高度）。
        var sizeMenu = new ToolStripMenuItem("大小");
        object[][] sizes = new object[][]
        {
            new object[] { "small", "小", 0.9 },
            new object[] { "medium", "中", 1.15 },
            new object[] { "large", "大", 1.5 }
        };
        foreach (object[] kv in sizes)
        {
            double scale = (double)kv[2];
            ToolStripMenuItem it = new ToolStripMenuItem((string)kv[1]) { Tag = kv[0] };
            it.Click += delegate
            {
                pref.Scale = scale;
                PersistPrefs();
                ApplyPrefsToWindow();
                ClampToWorkArea();
            };
            _sizeItems.Add(it);
            sizeMenu.DropDownItems.Add(it);
        }
        menu.Items.Add(sizeMenu);

        // 皮肤子菜单：契约 13 套（标签见 SKIN_MANIFEST_V1110.md）。
        var skinMenu = new ToolStripMenuItem("皮肤");
        string[][] skins = new string[][]
        {
            new[] { "original", "原版蓝鲸" },
            new[] { "deepsea", "深海蓝" },
            new[] { "sakura", "樱花粉" },
            new[] { "mint", "薄荷绿" },
            new[] { "twilight", "暮光紫" },
            new[] { "caramel", "焦糖金" },
            new[] { "silver", "雪白银" },
            new[] { "ink", "墨黑" },
            new[] { "ember", "余烬红" },
            new[] { "jyn-anyejinjin", "女仆·暗夜鎏金" },
            new[] { "jyn-lanhainishang", "女仆·蓝海霓裳" },
            new[] { "jyn-bingjing", "女仆·冰晶公主" },
            new[] { "foxtail", "狗尾巴草·帧动画" }
        };
        foreach (string[] kv in skins)
        {
            string skin = kv[0];
            ToolStripMenuItem it = new ToolStripMenuItem(kv[1]) { Tag = skin, Checked = pref.Skin == skin };
            it.Click += delegate { SetSkin(skin); };
            _skinItems.Add(it);
            skinMenu.DropDownItems.Add(it);
        }
        menu.Items.Add(skinMenu);

        // 叫法互动：大肥鱼（生气计数）/ 鲸鲸（开心计数）。
        menu.Items.Add("叫它 大肥鱼", null, delegate { CallPet("fat"); });
        menu.Items.Add("叫它 鲸鲸", null, delegate { CallPet("jing"); });

        // ③ 配置 / 互动
        menu.Items.Add("设置 Key…", null, delegate { if (App.MainWin != null) App.MainWin.ShowWorkbench(); });
        menu.Items.Add("查看天气", null, delegate { OnCheckWeather(); });
        menu.Items.Add("设置城市…", null, delegate { OnSetCity(); });

        // 专注子菜单（StudyMoon 番茄钟保留）。
        var focusMenu = new ToolStripMenuItem("专注");
        focusMenu.DropDownItems.Add("开始 25 分钟", null, delegate { PetFocusStart(25, true); });
        focusMenu.DropDownItems.Add("停止专注", null, delegate { PetFocusStop(); });
        menu.Items.Add(focusMenu);
        menu.Items.Add(new ToolStripSeparator());

        // ④ 显示 / 位置 / 开关
        menu.Items.Add("显示/隐藏", null, delegate
        {
            if (Visible) Hide();
            else { Show(); BringToFront(); }
        });
        menu.Items.Add("回到屏幕内", null, delegate { MoveBackToScreen(); });

        _passThroughItem = new ToolStripMenuItem("鼠标穿透（点不到它）") { Checked = pref.PassThrough };
        _passThroughItem.Click += delegate
        {
            pref.PassThrough = !pref.PassThrough;
            PersistPrefs();
            ApplyPassThrough();
            SyncMenuChecks();
            if (pref.PassThrough) SpeakWhale("我隐身了！右键托盘图标解除～", false, true);
        };
        menu.Items.Add(_passThroughItem);

        _topmostItem = new ToolStripMenuItem("窗口置顶") { Checked = pref.AlwaysOnTop };
        _topmostItem.Click += delegate
        {
            pref.AlwaysOnTop = !pref.AlwaysOnTop;
            PersistPrefs();
            TopMost = pref.AlwaysOnTop;
        };
        menu.Items.Add(_topmostItem);

        _autoStartItem = new ToolStripMenuItem("开机自启") { Checked = pref.AutoStart };
        _autoStartItem.Click += delegate
        {
            pref.AutoStart = !pref.AutoStart;
            SetAutoStart(pref.AutoStart);
            PersistPrefs();
            SyncMenuChecks();
            SpeakWhale(pref.AutoStart ? "已开机自启，明天见～" : "已取消开机自启", false, true);
        };
        menu.Items.Add(_autoStartItem);
        menu.Items.Add(new ToolStripSeparator());

        // ⑤ 退出组
        menu.Items.Add("退出星月", null, delegate { App.Exit(); });

        menu.Opening += delegate { MarkInteract(NowMs()); SyncMenuChecks(); };
        ContextMenuStrip = menu;
    }

    private void SyncMenuChecks()
    {
        if (_topmostItem != null) _topmostItem.Checked = pref.AlwaysOnTop;
        if (_passThroughItem != null) _passThroughItem.Checked = pref.PassThrough;
        if (_autoStartItem != null) _autoStartItem.Checked = pref.AutoStart;
        foreach (ToolStripMenuItem it in _modeItems)
            it.Checked = object.Equals(it.Tag, pref.WhaleMode);
        foreach (ToolStripMenuItem it in _sizeItems)
            it.Checked = Math.Abs(pref.Scale - SizeOfTag(it.Tag)) < 0.01;
        foreach (ToolStripMenuItem it in _skinItems)
            it.Checked = object.Equals(it.Tag, pref.Skin);
    }

    private static double SizeOfTag(object tag)
    {
        string t = tag as string;
        if (t == "small") return 0.9;
        if (t == "large") return 1.5;
        return 1.15;
    }

    /// <summary>切换鲸鱼娘活动模式并同步兼容字段 Roam、复位散步状态。</summary>
    private void SetWhaleMode(string mode)
    {
        bool ok = false;
        foreach (string id in PetPreferences.WhaleModeIds) { if (id == mode) { ok = true; break; } }
        if (!ok) mode = "wander";
        pref.WhaleMode = mode;
        pref.Roam = mode != "still";
        whalePosValid = false;
        whalePauseUntilMs = 0;
        whaleCurSpeed = 0;
        PersistPrefs();
        SyncMenuChecks();
        RenderFrame();
    }

    /// <summary>切换皮肤：写偏好并持久化，交渲染器换肤；表面重建 / 重绘由 ApplyPrefsToWindow 触发。</summary>
    private void SetSkin(string id)
    {
        bool ok = false;
        foreach (string sid in PetPreferences.SkinIds) { if (string.Equals(sid, id, StringComparison.OrdinalIgnoreCase)) { ok = true; break; } }
        string prev = pref.Skin;
        pref.Skin = ok ? id : "original";
        MarkInteract(NowMs());
        PersistPrefs();
        ApplyPrefsToWindow();
        SyncMenuChecks();
        RenderFrame();
        // 非启动初始化、且确实换了皮肤：随机说一句换肤台词。
        if (!_initializing && !string.Equals(prev, pref.Skin, StringComparison.OrdinalIgnoreCase))
            SpeakWhale(PetWhaleLines.Pick("skinChange", _rng), false, true, "skinChange");
    }

    private void OnOpenFoodPanel()
    {
        if (speech != null) { try { speech.HideNow(); } catch { } }
        if (foodPanel == null) return;
        RefreshFoodPanelStock();
        try { foodPanel.ShowFor(this); } catch { }
    }

    /// <summary>把当前零食库存同步给零食盘（0 库存时按钮禁用置灰）。</summary>
    private void RefreshFoodPanelStock()
    {
        if (foodPanel == null) return;
        foodPanel.SetStock(behavior != null ? Math.Max(0, behavior.Treats) : 0);
    }

    /// <summary>随机日常（小概率心声），台词走专用台词气泡。</summary>
    private void OnWhaleSpeakMenu()
    {
        bool inner = _rng.NextDouble() < 0.15;
        SpeakWhale(PetWhaleLines.Pick(inner ? "inner" : "idle", _rng), inner, true, inner ? "inner" : "idle");
    }

    /// <summary>「查看天气」菜单：后台线程同步取天气，回 UI 线程播报；防重入。</summary>
    private void OnCheckWeather()
    {
        if (weatherBusy) return;
        weatherBusy = true;
        SpeakWhale("看看今天天气…", false, true);
        string city = pref.WeatherCity;
        Task.Run(delegate
        {
            string result;
            try { result = PetWhaleWeather.Fetch(city); }
            catch { result = "天气获取失败"; }
            try
            {
                if (IsDisposed) { weatherBusy = false; return; }
                BeginInvoke((MethodInvoker)delegate
                {
                    weatherBusy = false;
                    if (!IsDisposed) SpeakWhale(result, false, true);
                });
            }
            catch { weatherBusy = false; }
        });
    }

    /// <summary>「设置城市」菜单：文本框录入并落库，确认后播报。</summary>
    private void OnSetCity()
    {
        string input = PetTextPrompt.Show("设置城市", "输入城市名（例如 哈尔滨）：", pref.WeatherCity);
        if (input == null) return;
        string city = input.Trim();
        if (city.Length > 24) city = city.Substring(0, 24);
        if (city.Length == 0) return;
        pref.WeatherCity = city;
        PersistPrefs();
        SpeakWhale("记住啦，以后看" + city + "的天气", false, true);
    }

    /// <summary>零食盘回调：统一走 <see cref="TryFeedPet"/> 裁决（冷却 / 缺货不播 eat / 食物台词）。</summary>
    private void OnFoodPicked(string foodId)
    {
        try { TryFeedPet(foodId); }
        catch (Exception ex) { Trace.WriteLine("PetWindow food: " + ex.Message); }
    }

    /// <summary>
    /// 统一喂食裁决：库存不足 → 反馈「零食没有了」；30s 冷却 → 反馈「刚吃过啦」；
    /// 仅成功才扣 1 个库存、进 eat 态、播对应食物台词并刷新暂停时长。返回 RPC 结果字典。
    /// </summary>
    private Dictionary<string, object> TryFeedPet(string foodId)
    {
        if (!PetWhaleLines.IsFood(foodId)) foodId = "fish";
        long now = NowMs();
        MarkInteract(now);

        // 库存不足：不扣库存、不播 eat / 食物台词。
        if (behavior == null || behavior.Treats <= 0)
        {
            SpeakWhale("零食没有了，去打工赚一些吧", false, true, "feed");
            var empty = new Dictionary<string, object>
            {
                { "ok", false }, { "reason", "empty" }, { "error", "empty" }, { "foodId", foodId }
            };
            return empty;
        }

        long tokens = lastUsage != null ? N(lastUsage, "todayTokens") : 0;
        PetGrowth.PetFeedResult result = PetGrowth.FeedFood(growth, now, tokens, _rng, foodId);
        if (result.Cooldown)
        {
            SpeakWhale("刚吃过啦，等一会儿再喂", false, true, "feed");
            var cd = new Dictionary<string, object>
            {
                { "ok", false }, { "reason", "cooldown" }, { "error", "cooldown" }, { "foodId", foodId }
            };
            return cd;
        }

        // 成功：扣 1 个库存（仅成功扣减），持久化成长与行为库存。
        PetBehavior.TryConsumeTreat(behavior);
        growthDirty = true;
        PersistGrowth();
        PersistBehavior();

        // 重复喂食成功时重置完整 eat 时长（对齐状态机 3000ms）。
        if (state == PetState.Eat) { stateSinceMs = now; }
        else SetState("eat");
        string line = PetWhaleLines.PickFood(foodId, _rng);
        SpeakWhale(line, false, true, "feed");
        whalePauseUntilMs = now + 1800;

        var r = Ok();
        r["reason"] = "ok";
        r["foodId"] = foodId;
        r["fedToday"] = growth.FedToday;
        r["fedTotal"] = growth.FedTotal;
        r["variant"] = result.Variant;
        r["treats"] = behavior.Treats;
        r["growth"] = PetGrowth.ToMap(growth);
        return r;
    }

    private void PetFocusStart(int minutes, bool countToStudy)
    {
        focusState = PF.Start(focusState, NowMs(), minutes, countToStudy);
        SetState("focus");
        PersistFocus();
    }

    private void PetFocusStop()
    {
        focusState = PF.Stop(focusState, NowMs());
        SetState("idle");
        PersistFocus();
    }

    // ================================================================== 绘制 / ULW 表面

    /// <summary>分层窗口：抑制背景擦除（ULW 每帧整幅提交，无需 WM_ERASEBKGND 清底）。</summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 有意留空：不刷 BackColor，避免透明底被不透明背景覆盖。
    }

    /// <summary>尺寸变化（含 DPI 跨屏移动导致的重排）后重建表面并重绘。</summary>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RenderFrame();
    }

    /// <summary>跨屏 DPI 变化：按新 DPI 重算布局 / 尺寸并重绘。</summary>
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        RenderFrame();
    }

    /// <summary>WM_PAINT 入口：分层窗口不依赖系统重绘，统一走 <see cref="RenderFrame"/>。</summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        RenderFrame();
    }

    /// <summary>
    /// 每帧渲染：按 DPI / 布局准备姿态与渲染器上下文，画到 ULW 后台位图并经
    /// UpdateLayeredWindow 提交。句柄未创建 / 已释放 / 不可见时直接返回。
    /// </summary>
    private void RenderFrame()
    {
        if (IsDisposed || !IsHandleCreated || !Visible) return;
        try
        {
            double k = DpiK();
            PetLayoutRects layout = PetLayout.Resolve(pref.Form, pref.Scale, 0, k);
            // 跨屏 DPI 变化 / 缩放改变时窗口尺寸随之更新（几何按 k 缩放）。
            if (Size.Width != layout.WindowW || Size.Height != layout.WindowH)
                Size = new Size(layout.WindowW, layout.WindowH);
            PetRenderer.DpiScale = (float)k;
            long tMs = NowMs() - stateSinceMs;
            double progress = 0.0;
            if (focusState != null && focusState.Running && focusState.Minutes > 0)
                progress = 1.0 - PF.RemainSec(focusState, NowMs()) / (double)(focusState.Minutes * 60);
            PetPose pose = PetTimeline.Resolve(state, tMs, phaseSeed, pref.Animations, progress);
            int badge = pref.ShowLevelBadge ? PetGrowth.IntimacyLevel(growth.Intimacy) : 0;

            // 把散步朝向 / 行走相位交给鲸鱼娘渲染器；状态决定的三视图在渲染器内统一解析。
            int drawView; bool drawFlip;
            PetWhaleRenderer.ResolveDrawView(state, whaleAppliedView, whaleAppliedFlip, out drawView, out drawFlip);
            PetWhaleRenderer.ActiveView = drawView;
            PetWhaleRenderer.ActiveFlip = drawFlip;
            PetWhaleRenderer.WanderView = whaleAppliedView;
            PetWhaleRenderer.WanderFlip = whaleAppliedFlip;
            PetWhaleRenderer.WalkPhase = whaleWalkPhase;
            PetWhaleRenderer.WalkWeight = whaleWalkWeight;
            PetWhaleRenderer.TurnWeight = TurnWeight;
            PetWhaleRenderer.TurnDir = TurnDir;
            PetWhaleRenderer.StopWeight = StopWeight;
            PetWhaleRenderer.SpeedNorm = SpeedNorm;
            PetWhaleRenderer.ClockMs = NowMs();
            PetWhaleRenderer.StateElapsedMs = tMs;
            PetWhaleRenderer.LieDown = lyingDown;
            PetWhaleRenderer.FreezeAnim = lyingDown;
            // 转向交叉淡化：视图 / 镜像变化时记录旧视图并置 CrossAlpha=1，权重在 StepWhaleRoam 逐 tick 衰减。
            if (drawView != whaleRenderedView || drawFlip != whaleRenderedFlip)
            {
                whalePrevView = whaleRenderedView;
                whalePrevFlip = whaleRenderedFlip;
                whaleCrossT = 1.0;
                whaleRenderedView = drawView;
                whaleRenderedFlip = drawFlip;
            }
            PetWhaleRenderer.PrevView = whalePrevView;
            PetWhaleRenderer.PrevFlip = whalePrevFlip;
            PetWhaleRenderer.CrossAlpha = whaleCrossT;

            if (_surface == null) _surface = new LayeredSurface(Handle);
            // DIB / ULW 尺寸必须与窗口物理像素一致（borderless 窗体 ClientSize == Size）。
            using (Graphics g = _surface.BeginFrame(ClientSize.Width, ClientSize.Height))
            {
                PetRenderer.Draw(g, ClientSize, pref, layout, state, pose, art, badge);
            }
            _surface.Present(pref.Opacity);
        }
        catch (Exception ex)
        {
            Trace.WriteLine("PetWindow render: " + ex.Message);
        }
    }

    /// <summary>气泡锚点矩形（IPetAnchor 实现；按当前形态取布局锚点）。</summary>
    public Rectangle GetAnchorRect()
    {
        PetLayoutRects layout = PetLayout.Resolve(pref.Form, pref.Scale, 0, DpiK());
        PetRect a = layout.AnchorRect;
        return new Rectangle(a.X, a.Y, a.W, a.H);
    }

    // ============================================================== 生命周期

    private void OnFormClosed()
    {
        StopTimers();
        flingTimer.Stop();
        if (speech != null) { try { speech.HideNow(); } catch { } }
        if (pref.Form == "whale" && pref.Roam && whalePosValid && !App.Exiting) PersistPositionQuiet();
        if (behavior != null) behavior.LastSeenMs = NowMs();
        PersistGrowth();
        PersistFocus();
        PersistBehavior();
        UnregisterHotkeys();
    }

    /// <summary>统一释放定时器 / 菜单 / 气泡 / 头像 / ULW 表面 / 热键。</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { timer.Dispose(); } catch { }
            try { autoHideTimer.Dispose(); } catch { }
            try { flingTimer.Dispose(); } catch { }
            if (singleClick != null) { try { singleClick.Dispose(); } catch { } }
            try { longPress.Dispose(); } catch { }
            try { hint.Dispose(); } catch { }
            if (speech != null) { try { speech.Dispose(); } catch { } }
            if (foodPanel != null) { try { foodPanel.Dispose(); } catch { } }
            if (art != null) { try { art.Dispose(); } catch { } }
            if (ContextMenuStrip != null) { try { ContextMenuStrip.Dispose(); } catch { } }
            PetRenderer.DisposeCache();
            PetWhaleRenderer.DisposeCache();
            if (_surface != null) { try { _surface.Dispose(); } catch { } _surface = null; }
        }
        base.Dispose(disposing);
    }

    // ============================================================== 新 RPC 方法

    private static Dictionary<string, object> Ok()
    {
        return new Dictionary<string, object> { { "ok", true } };
    }

    private static Dictionary<string, object> Fail(string error)
    {
        return new Dictionary<string, object> { { "ok", false }, { "error", error ?? "未知错误" } };
    }

    /// <summary>RPC：逐键合并偏好补丁并落库。</summary>
    public Dictionary<string, object> PetApplyPatch(Dictionary<string, object> p)
    {
        try
        {
            Dictionary<string, object> patch = p != null && p.ContainsKey("patch")
                ? MiniJson.Obj(p["patch"]) : null;
            PetPreferences.ApplyPatch(pref, patch);
            ApplyPrefsToWindow();
            SetAutoStart(pref.AutoStart);
            PersistPrefs();
            var r = Ok();
            r["pet"] = pref.ToDictionary();
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：重置偏好为默认并落库。</summary>
    public Dictionary<string, object> PetResetDefaults(Dictionary<string, object> p)
    {
        try
        {
            pref = PetPreferences.Defaults();
            _autoStartSynced = false;
            ApplyPrefsToWindow();
            PersistPrefs();
            var r = Ok();
            r["pet"] = pref.ToDictionary();
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：读取当前桌宠状态（偏好 / 运行态 / 台词）。</summary>
    public Dictionary<string, object> PetGetState(Dictionary<string, object> p)
    {
        try
        {
            var r = Ok();
            r["state"] = State;
            r["variant"] = stateVariant ?? "";
            r["form"] = pref.Form;
            r["roam"] = pref.Roam;
            r["whaleMode"] = pref.WhaleMode;
            r["skin"] = pref.Skin;
            r["passThrough"] = pref.PassThrough;
            r["autoStart"] = pref.AutoStart;
            r["weatherCity"] = pref.WeatherCity;
            r["sysMonitor"] = pref.SysMonitor;
            r["speaking"] = speech != null && speech.IsSpeaking;
            r["scale"] = pref.Scale;
            r["opacity"] = pref.Opacity;
            r["alwaysOnTop"] = pref.AlwaysOnTop;
            r["animations"] = pref.Animations;
            r["autoHidden"] = autoHidden;
            r["autoHideReason"] = autoHideReason;
            r["powerSave"] = pref.PowerSave;
            r["onBattery"] = IsOnBattery();
            r["autoHideEnabled"] = pref.AutoHide;
            r["growth"] = PetGrowth.ToMap(growth);
            r["focus"] = FocusMap();
            Dictionary<string, object> line = null;
            if (!string.IsNullOrEmpty(lastLine))
            {
                line = new Dictionary<string, object> { { "text", lastLine }, { "scene", lastLineScene } };
            }
            r["line"] = line;
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：触发指定动作状态。</summary>
    public Dictionary<string, object> PetAction(Dictionary<string, object> p)
    {
        try
        {
            string action = AsStr(p, "action", "idle");
            SetState(action);
            var r = Ok();
            r["state"] = State;
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：喂饭（成长四维 + 喂饭计数 + 变体；可带 foodId，缺省 fish；冷却 / 缺货返回 ok:false）。</summary>
    public Dictionary<string, object> PetFeed(Dictionary<string, object> p)
    {
        try
        {
            string foodId = AsStr(p, "foodId", "fish");
            return TryFeedPet(foodId);
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：进入睡眠态。</summary>
    public Dictionary<string, object> PetSleep(Dictionary<string, object> p)
    {
        try
        {
            SetState("sleep");
            var r = Ok();
            r["state"] = State;
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：番茄钟 start / stop / set。</summary>
    public Dictionary<string, object> PetFocus(Dictionary<string, object> p)
    {
        try
        {
            string op = AsStr(p, "op", "");
            if (op == "start")
            {
                int minutes = AsInt(p, "minutes", 25);
                bool count = AsBool(p, "countToStudy", true);
                focusState = PF.Start(focusState, NowMs(), minutes, count);
                SetState("focus");
            }
            else if (op == "stop")
            {
                focusState = PF.Stop(focusState, NowMs());
                SetState("idle");
            }
            else if (op == "set")
            {
                int minutes = AsInt(p, "minutes", 25);
                PF.SetMinutes(focusState, minutes);
            }
            else
            {
                return Fail("unknown op");
            }
            PersistFocus();
            var r = Ok();
            r["focus"] = FocusMap();
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：账本汇总（今日 / 余额；只读，不额外联网）。</summary>
    public Dictionary<string, object> PetLedger(Dictionary<string, object> p)
    {
        try
        {
            Dictionary<string, object> usage = null;
            try { usage = AiBridge.Usage(App.Store, null); } catch { usage = null; }

            long tokens = N(usage, "todayTokens");
            string cost = U(usage, "todayCost", "0.00");
            long requests = N(usage, "todayRequests");
            var today = new Dictionary<string, object>
            {
                { "tokens", tokens },
                { "cost", cost },
                { "requests", requests }
            };
            var days = new List<object>();
            var bal = new Dictionary<string, object>
            {
                { "ok", usage != null && usage.ContainsKey("ok") && usage["ok"] is bool && (bool)usage["ok"] },
                { "balance", U(usage, "balance", "") },
                { "todayCost", U(usage, "todayCost", "0.00") },
                { "provider", U(usage, "provider", "") },
                { "model", U(usage, "model", "") }
            };
            var r = Ok();
            r["today"] = today;
            r["days"] = days;
            r["balance"] = bal;
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：列出全部皮肤包（内置 5 + 已导入）。</summary>
    public Dictionary<string, object> PetListPacks(Dictionary<string, object> p)
    {
        try
        {
            EnsurePackStore();
            var list = new List<object>();
            string[][] builtin = new string[][]
            {
                new[] { "whale", "鲸鱼娘·大肥鱼" },
                new[] { "classic", "经典悬浮球" },
                new[] { "capsule", "迷你胶囊" },
                new[] { "full", "完整桌宠" },
                new[] { "ring", "进度环" }
            };
            foreach (string[] kv in builtin)
            {
                bool active = string.IsNullOrEmpty(pref.Pack)
                    ? string.Equals(pref.Form, kv[0], StringComparison.OrdinalIgnoreCase)
                    : string.Equals(pref.Pack, kv[0], StringComparison.OrdinalIgnoreCase);
                list.Add(new Dictionary<string, object>
                {
                    { "id", kv[0] },
                    { "name", kv[1] },
                    { "author", "" },
                    { "version", "" },
                    { "base", kv[0] },
                    { "builtin", true },
                    { "active", active },
                    { "hasPreview", false }
                });
            }
            if (packStore != null)
            {
                foreach (PetPackInfo info in packStore.List())
                {
                    list.Add(new Dictionary<string, object>
                    {
                        { "id", info.Id },
                        { "name", info.Name },
                        { "author", info.Author },
                        { "version", info.Version },
                        { "base", info.Base },
                        { "builtin", false },
                        { "active", pref.Pack == info.Id },
                        { "hasPreview", info.HasPreview }
                    });
                }
            }
            var r = Ok();
            r["packs"] = list;
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：导入皮肤包（base64 zip），成功后推送 <c>petPacks</c> 事件。</summary>
    public Dictionary<string, object> PetImportPack(Dictionary<string, object> p)
    {
        try
        {
            string name = AsStr(p, "name", "");
            string b64 = AsStr(p, "dataBase64", "");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(b64); }
            catch { return Fail("包数据无法解析"); }
            EnsurePackStore();
            string error;
            string id = packStore.Import(name, bytes, true, out error);
            if (id == null) return Fail(error);
            try
            {
                if (App.MainWin != null && !App.MainWin.IsDisposed)
                {
                    var ev = new Dictionary<string, object> { { "packs", PackListDicts() } };
                    App.MainWin.PostEvent("petPacks", ev);
                }
            }
            catch { }
            var r = Ok();
            r["id"] = id;
            r["name"] = name;
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：移除皮肤包；若移除当前包则清空启用项并落库。</summary>
    public Dictionary<string, object> PetRemovePack(Dictionary<string, object> p)
    {
        try
        {
            string id = AsStr(p, "id", "");
            EnsurePackStore();
            string error;
            bool ok = packStore.Remove(id, out error);
            if (!ok) return Fail(error);
            if (pref.Pack == id) { pref.Pack = ""; PersistPrefs(); }
            return Ok();
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：启用指定皮肤包并落库。</summary>
    public Dictionary<string, object> PetSetPack(Dictionary<string, object> p)
    {
        try
        {
            string id = AsStr(p, "id", "");
            pref.Pack = id;
            PersistPrefs();
            ApplyPrefsToWindow();
            var r = Ok();
            r["pet"] = pref.ToDictionary();
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：读取皮肤包预览图（base64 dataUrl）。</summary>
    public Dictionary<string, object> PetGetPackPreview(Dictionary<string, object> p)
    {
        try
        {
            string id = AsStr(p, "id", "");
            if (string.IsNullOrEmpty(id) || !PetPack.IsSafeId(id)) return Fail("bad_id");
            EnsurePackStore();
            string path = Path.Combine(packStore.PacksDir, id, "preview.png");
            if (!File.Exists(path))
            {
                var r = Ok();
                r["ok"] = false;
                return r;
            }
            byte[] bytes = File.ReadAllBytes(path);
            var rr = Ok();
            rr["dataUrl"] = "data:image/png;base64," + Convert.ToBase64String(bytes);
            return rr;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：读取台词偏好与内置台词库。</summary>
    public Dictionary<string, object> PetGetLines(Dictionary<string, object> p)
    {
        try
        {
            var lines = new Dictionary<string, object>
            {
                { "enabled", pref.Lines.Enabled },
                { "mode", pref.Lines.Mode },
                { "custom", CustomDict() }
            };
            var builtin = new List<object>();
            foreach (PetLine l in PetLines.All)
            {
                builtin.Add(new Dictionary<string, object>
                {
                    { "id", l.Id },
                    { "scene", l.Scene },
                    { "text", l.Text }
                });
            }
            var r = Ok();
            r["lines"] = lines;
            r["builtin"] = builtin;
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：校验并写入自定义台词（敏感词 / 长度 / 条数护栏）。</summary>
    public Dictionary<string, object> PetSetLines(Dictionary<string, object> p)
    {
        try
        {
            Dictionary<string, object> linesDict = p != null && p.ContainsKey("lines")
                ? MiniJson.Obj(p["lines"]) : null;
            if (linesDict == null) return Fail("lines 缺失");

            var all = new Dictionary<string, string[]>();
            foreach (KeyValuePair<string, object> kv in linesDict)
                all[kv.Key] = MiniJson.Strings(kv.Value).ToArray();

            Dictionary<string, string[]> cleaned;
            string error;
            if (!PetLines.ValidateCustom(all, out error, out cleaned)) return Fail(error);

            pref.Lines.Enabled = AsBool(linesDict, "enabled", true);
            string modeRaw = (AsStr(linesDict, "mode", "shuffle") ?? "").Trim().ToLowerInvariant();
            pref.Lines.Mode = modeRaw == "random" ? "random" : "shuffle";
            pref.Lines.Custom = cleaned;
            PersistPrefs();

            var r = Ok();
            r["lines"] = LinesDict();
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    /// <summary>RPC：按场景触发一条台词并显示到气泡。</summary>
    public Dictionary<string, object> PetTriggerLine(Dictionary<string, object> p)
    {
        try
        {
            string scene = AsStr(p, "scene", "idle");
            string text = PickLine(scene);
            lastLine = text;
            lastLineScene = scene;
            SpeakWhale(text, false, true, scene);
            var r = Ok();
            r["text"] = text;
            r["scene"] = scene;
            return r;
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow rpc: " + ex); return Fail("internal_error"); }
    }

    // ============================================================== 台词 / 包辅助

    private string PickLine(string scene)
    {
        string[] pool;
        if (pref.Lines.Custom.ContainsKey(scene)) pool = pref.Lines.Custom[scene];
        else pool = null;
        string want = string.Equals(pref.Lines.Mode, "random", StringComparison.Ordinal) ? "random" : "shuffle";
        if (_picker == null || !string.Equals(_picker.Mode, want, StringComparison.Ordinal))
            _picker = new LinePicker(want, _rng);
        return _picker.Pick(scene, pool);
    }

    private void EnsurePackStore()
    {
        if (packStore == null && App.Store != null)
            packStore = new PetPackStore(App.Store.Root);
    }

    private List<object> PackListDicts()
    {
        var list = new List<object>();
        if (packStore == null) return list;
        foreach (PetPackInfo info in packStore.List())
        {
            list.Add(new Dictionary<string, object>
            {
                { "id", info.Id },
                { "name", info.Name },
                { "author", info.Author },
                { "version", info.Version },
                { "base", info.Base },
                { "builtin", false },
                { "active", pref.Pack == info.Id },
                { "hasPreview", info.HasPreview }
            });
        }
        return list;
    }

    private Dictionary<string, object> FocusMap()
    {
        var m = PF.ToMap(focusState);
        m["remainSec"] = PF.RemainSec(focusState, NowMs());
        return m;
    }

    private Dictionary<string, object> LinesDict()
    {
        return new Dictionary<string, object>
        {
            { "enabled", pref.Lines.Enabled },
            { "mode", pref.Lines.Mode },
            { "custom", CustomDict() }
        };
    }

    private Dictionary<string, object> CustomDict()
    {
        var d = new Dictionary<string, object>();
        foreach (KeyValuePair<string, string[]> kv in pref.Lines.Custom)
            d[kv.Key] = new List<object>(kv.Value);
        return d;
    }

    // =================================================================== 取值辅助

    private static long NowMs()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    private static string U(Dictionary<string, object> u, string key, string def)
    {
        return u != null && u.ContainsKey(key) && u[key] != null
            ? Convert.ToString(u[key], CultureInfo.InvariantCulture) : def;
    }

    private static long N(Dictionary<string, object> u, string key)
    {
        long n;
        return u != null && long.TryParse(U(u, key, "0"), NumberStyles.None, CultureInfo.InvariantCulture, out n)
            ? Math.Max(0, n) : 0;
    }

    private static string AsStr(Dictionary<string, object> d, string key, string def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        return Convert.ToString(d[key], CultureInfo.InvariantCulture);
    }

    private static int AsInt(Dictionary<string, object> d, string key, int def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        long n;
        return long.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? (int)n : def;
    }

    private static bool AsBool(Dictionary<string, object> d, string key, bool def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        object v = d[key];
        if (v is bool) return (bool)v;
        return string.Equals(Convert.ToString(v, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);
    }

    // ============================================================== 鼠标穿透 / 开机自启

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WM_NCHITTEST = 0x0084;
    private const int HTTRANSPARENT = -1;
    private const int HTCLIENT = 1;
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "StudyMoon";

    /// <summary>
    /// 按偏好应用鼠标穿透样式（仅 WS_EX_TRANSPARENT）。
    /// ULW 模式下不再调用 SetLayeredWindowAttributes——它与 UpdateLayeredWindow 冲突；
    /// WS_EX_LAYERED 已在 CreateParams 中常驻。
    /// </summary>
    private void ApplyPassThrough()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            int ex = GetWindowLong(Handle, GWL_EXSTYLE);
            if (pref.PassThrough) ex |= WS_EX_TRANSPARENT;
            else ex &= ~WS_EX_TRANSPARENT;
            SetWindowLong(Handle, GWL_EXSTYLE, ex);
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow passThrough: " + ex.Message); }
    }

    /// <summary>当前是否处于鼠标穿透状态（供托盘菜单勾选同步）。</summary>
    public bool PassThroughEnabled { get { return !IsDisposed && pref.PassThrough; } }

    /// <summary>托盘入口：切换鼠标穿透（线程安全，供托盘菜单解除隐身）。</summary>
    public void TogglePassThroughFromTray()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke((MethodInvoker)delegate { TogglePassThroughFromTray(); });
            return;
        }
        pref.PassThrough = !pref.PassThrough;
        PersistPrefs();
        ApplyPassThrough();
        SyncMenuChecks();
    }

    /// <summary>写/删 HKCU Run 键开机自启（无需管理员权限）。</summary>
    private static void SetAutoStart(bool enable)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null) return;
                if (enable) key.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\"");
                else key.DeleteValue(RunValueName, false);
            }
        }
        catch (Exception ex) { Trace.WriteLine("PetWindow autoStart: " + ex.Message); }
    }

    // ============================================================== Win32 热键 / 前台

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetClassName(IntPtr hWnd, StringBuilder buf, int maxLen);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    private int IdleSeconds()
    {
        LASTINPUTINFO li = new LASTINPUTINFO();
        li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
        if (!GetLastInputInfo(ref li)) return 0;
        return (int)(unchecked((uint)Environment.TickCount - li.dwTime) / 1000);
    }
}

/// <summary>兼容壳：保留旧类型名 <c>PetForm</c>，App 侧全部调用点零改动。</summary>
public class PetForm : PetWindow
{
}
