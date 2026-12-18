using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace WardogsClicker
{
    /// <summary>
    /// Окошко статуса: висит поверх игры, не забирает фокус, таскается мышкой.
    /// Всё рисуется вручную в OnPaint.
    /// </summary>
    internal sealed class OverlayForm : Form
    {
        private enum Hit
        {
            None,
            Gear,
            Close,
            Voice,
            Update
        }

        private enum UpdState
        {
            None,
            Available,
            Downloading,
            Failed
        }

        private const string StatusOn = "КЛИКАЮ";
        private const string StatusHold = "ДЕРЖУ";
        private const string StatusOff = "ВЫКЛ";

        private Settings settings;
        private readonly Clicker clicker;
        private readonly VoiceSession voice;
        private readonly ToolStripMenuItem miVoice;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip trayMenu;
        private readonly Icon appIcon;
        private readonly float scale;

        private readonly Font fontStatus;
        private readonly Font fontSmall;
        private readonly Font fontChip;
        private readonly Font fontIcon;

        // разметка (в пикселях), считается в Relayout
        private int contentX;
        private int row1Y, row1H;
        private int row2Y, row2H;
        private int row3Y, row3H;
        private Rectangle gearRect, closeRect, voiceRect, updateRect;

        private Hit hover = Hit.None;
        private UpdState updState = UpdState.None;
        private ReleaseInfo latest;
        private long failUntil;
        private long lastTopmost;

        private SettingsForm activeSettings;
        private bool exitAfterSettings;
        private bool closing;

        // что сейчас нарисовано — чтобы перерисовывать только при изменениях
        private string shownStatus;
        private string shownLine2;
        private string shownTray;

        public OverlayForm(Settings settings)
        {
            this.settings = settings;

            scale = DeviceDpi / 96f;
            if (scale <= 0.1f) scale = 1f;

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Bg;
            Opacity = 0.94;
            Text = "WARDOGS autoclicker";
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            fontStatus = new Font(Theme.FontNameSemibold, 14f, FontStyle.Regular);
            fontSmall = new Font(Theme.FontName, 9f, FontStyle.Regular);
            fontChip = new Font(Theme.FontNameSemibold, 9f, FontStyle.Regular);
            fontIcon = new Font(Theme.FontNameSymbol, 11f, FontStyle.Regular);

            appIcon = Theme.LoadAppIcon();
            Icon = appIcon;

            clicker = new Clicker(settings);
            clicker.StateChanged += delegate { RefreshView(); };
            clicker.HideRequested += delegate { ToggleVisible(); };
            clicker.ExitRequested += delegate { ExitApp(); };
            clicker.Ticked += OnClickerTick;
            clicker.VoiceToggleRequested += delegate { ToggleVoice(); };

            voice = new VoiceSession(this);
            voice.Name = settings.VoiceName;
            voice.StateChanged += delegate { OnVoiceStateChanged(); };

            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Показать / скрыть окошко", null, delegate { ToggleVisible(); });
            trayMenu.Items.Add("Настройки…", null, delegate { BeginInvoke(new Action(OpenSettings)); });
            miVoice = new ToolStripMenuItem(VoiceMenuText());
            miVoice.Click += delegate { ToggleVoice(); };
            trayMenu.Items.Add(miVoice);
            trayMenu.Items.Add("Проверить обновления", null, delegate { CheckForUpdates(true); });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Выход", null, delegate { ExitApp(); });

            tray = new NotifyIcon();
            tray.Icon = appIcon;
            tray.Text = "WARDOGS autoclicker";
            tray.ContextMenuStrip = trayMenu;
            tray.DoubleClick += delegate { ToggleVisible(); };
            tray.Visible = true;

            Relayout();
            PlaceInitially();
            RefreshView();
        }

        // ---------------- окно без фокуса ----------------

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        private int S(float v)
        {
            return (int)Math.Round(v * scale);
        }

        // ---------------- тексты ----------------

        private string StatusText()
        {
            if (!clicker.Running) return StatusOff;
            return settings.Mode == ClickMode.Hold ? StatusHold : StatusOn;
        }

        private string Description()
        {
            string key = KeyNames.Name(settings.ActionKey);
            if (settings.Mode == ClickMode.Hold) return key + " · зажатие";
            if (settings.IntervalMin == settings.IntervalMax)
                return key + " · клик раз в " + settings.IntervalMin + " мс";
            return key + " · клик раз в " + settings.IntervalMin + "–" + settings.IntervalMax + " мс";
        }

        private string Line2Text()
        {
            if (!clicker.Running) return Description();
            if (settings.Mode == ClickMode.Hold)
            {
                TimeSpan t = clicker.HoldTime;
                return KeyNames.Name(settings.ActionKey) + " · держу: "
                    + string.Format("{0:00}:{1:00}", (int)t.TotalMinutes, t.Seconds);
            }
            return KeyNames.Name(settings.ActionKey) + " · кликов: " + clicker.Clicks;
        }

        private string UpdateText()
        {
            switch (updState)
            {
                case UpdState.Downloading: return "Скачиваю…";
                case UpdState.Failed: return "Не удалось обновить";
                default: return "⬇  Обновить до v" + (latest != null ? latest.Version.ToString(3) : "?");
            }
        }

        private string VoiceOffText()
        {
            return "♥  Надрачивать словесно " + settings.VoiceName;
        }

        private const string VoiceOnText = "♥  Хватит, я всё";

        private string VoiceMenuText()
        {
            return "Надрачивать словесно " + settings.VoiceName;
        }

        private string TrayText()
        {
            string s = "WARDOGS autoclicker — ";
            if (!clicker.Running) return s + "выкл";
            return s + (settings.Mode == ClickMode.Hold ? "держу" : "кликаю");
        }

        // ---------------- разметка ----------------

        private void Relayout()
        {
            int pad = S(12);
            int btn = S(26);
            int dot = S(10);
            contentX = S(4 + 14);

            // строка 1: точка + статус, справа две иконки
            int statusW = Math.Max(Theme.Measure(StatusOn, fontStatus).Width,
                Math.Max(Theme.Measure(StatusHold, fontStatus).Width, Theme.Measure(StatusOff, fontStatus).Width));
            int statusH = Theme.Measure(StatusOff, fontStatus).Height;
            row1Y = S(10);
            row1H = Math.Max(statusH, btn);
            int row1W = contentX + dot + S(8) + statusW + S(16) + btn * 2 + S(2) + S(8);

            // строка 2: описание / счётчик
            string desc = Description();
            string sample = KeyNames.Name(settings.ActionKey)
                + (settings.Mode == ClickMode.Hold ? " · держу: 000:00" : " · кликов: 0000000");
            row2Y = row1Y + row1H + S(2);
            row2H = Theme.Measure(desc, fontSmall).Height;
            int row2W = contentX + Math.Max(Theme.Measure(desc, fontSmall).Width, Theme.Measure(sample, fontSmall).Width) + pad;

            // строка 3: чипы с клавишами
            row3Y = row2Y + row2H + S(10);
            row3H = Theme.Measure("F7", fontChip).Height + S(6);
            int row3W = contentX + ChipsWidth() + pad;

            // строка-кнопка словесного режима
            int voiceTextW = Math.Max(Theme.Measure(VoiceOffText(), fontChip).Width, Theme.Measure(VoiceOnText, fontChip).Width);
            int voiceW = contentX + voiceTextW + S(24) + pad;

            int width = Math.Max(S(280), Math.Max(Math.Max(row1W, voiceW), Math.Max(row2W, row3W)));
            voiceRect = new Rectangle(contentX, row3Y + row3H + S(10), width - contentX - pad, S(28));
            int height = voiceRect.Bottom + S(12);

            if (updState != UpdState.None)
            {
                updateRect = new Rectangle(contentX, voiceRect.Bottom + S(8), width - contentX - pad, S(30));
                height = updateRect.Bottom + S(12);
            }
            else
            {
                updateRect = Rectangle.Empty;
            }

            gearRect = new Rectangle(width - S(8) - btn * 2 - S(2), S(8), btn, btn);
            closeRect = new Rectangle(width - S(8) - btn, S(8), btn, btn);

            Size newSize = new Size(width, height);
            if (Size != newSize)
            {
                Size = newSize;
                if (settings.HasCustomPosition) KeepOnScreen();
                else PlaceDefault();
            }
            UpdateRegionShape();
            Invalidate();
        }

        private static readonly string[] ChipLabels = { "вкл/выкл", "скрыть", "выход" };

        private int[] ChipKeys()
        {
            return new int[] { settings.ToggleKey, settings.HideKey, settings.ExitKey };
        }

        private int ChipsWidth()
        {
            int[] keys = ChipKeys();
            int total = 0;
            for (int i = 0; i < keys.Length; i++)
            {
                if (i > 0) total += S(12);
                total += Theme.Measure(KeyNames.Name(keys[i]), fontChip).Width + S(12);
                total += S(5) + Theme.Measure(ChipLabels[i], fontSmall).Width;
            }
            return total;
        }

        private void UpdateRegionShape()
        {
            Region old = Region;
            using (GraphicsPath path = Theme.RoundedRect(new RectangleF(0, 0, Width, Height), S(12)))
            {
                Region = new Region(path);
            }
            if (old != null) old.Dispose();
        }

        private void PlaceInitially()
        {
            if (settings.HasCustomPosition)
            {
                Location = new Point(settings.OverlayX, settings.OverlayY);
                KeepOnScreen();
            }
            else
            {
                PlaceDefault();
            }
        }

        private void PlaceDefault()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - S(20), wa.Top + S(20));
        }

        private void KeepOnScreen()
        {
            Rectangle wa = Screen.FromPoint(Location).WorkingArea;
            int x = Math.Min(Math.Max(Left, wa.Left), Math.Max(wa.Left, wa.Right - Width));
            int y = Math.Min(Math.Max(Top, wa.Top), Math.Max(wa.Top, wa.Bottom - Height));
            if (x != Left || y != Top) Location = new Point(x, y);
        }

        // ---------------- отрисовка ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);

            bool on = clicker.Running;

            // акцентная полоса слева
            using (SolidBrush b = new SolidBrush(on ? Theme.Green : Theme.Idle))
            {
                g.FillRectangle(b, 0, 0, S(4), Height);
            }

            // рамка
            Theme.DrawRounded(g, Theme.Border, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), S(12), 1f);

            // строка 1: индикатор + статус
            int dot = S(10);
            int cy = row1Y + row1H / 2;
            Color statusColor = on ? Theme.Green : Theme.Red;
            using (SolidBrush b = new SolidBrush(statusColor))
            {
                g.FillEllipse(b, (float)contentX, cy - dot / 2f, (float)dot, (float)dot);
            }
            int statusX = contentX + dot + S(8);
            Rectangle statusRect = new Rectangle(statusX, row1Y, Math.Max(1, gearRect.Left - statusX), row1H);
            TextRenderer.DrawText(g, StatusText(), fontStatus, statusRect, statusColor,
                Theme.TextFlags | TextFormatFlags.VerticalCenter);

            // иконки-кнопки
            DrawGear(g, gearRect, hover == Hit.Gear);
            DrawClose(g, closeRect, hover == Hit.Close);

            // строка 2
            Rectangle line2Rect = new Rectangle(contentX, row2Y, Math.Max(1, Width - contentX - S(8)), row2H);
            TextRenderer.DrawText(g, Line2Text(), fontSmall, line2Rect, on ? Theme.Text : Theme.Grey,
                Theme.TextFlags | TextFormatFlags.EndEllipsis);

            // строка 3: чипы
            int[] keys = ChipKeys();
            int x = contentX;
            for (int i = 0; i < keys.Length; i++)
            {
                if (i > 0) x += S(12);
                string name = KeyNames.Name(keys[i]);
                int chipW = Theme.Measure(name, fontChip).Width + S(12);
                Rectangle chip = new Rectangle(x, row3Y, chipW, row3H);
                Theme.FillRounded(g, Theme.Chip, chip, S(5));
                TextRenderer.DrawText(g, name, fontChip, chip, Theme.Text,
                    Theme.TextFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += chipW + S(5);
                int labelW = Theme.Measure(ChipLabels[i], fontSmall).Width;
                Rectangle labelRect = new Rectangle(x, row3Y, labelW + 2, row3H);
                TextRenderer.DrawText(g, ChipLabels[i], fontSmall, labelRect, Theme.Grey,
                    Theme.TextFlags | TextFormatFlags.VerticalCenter);
                x += labelW;
            }

            // кнопка словесного режима
            {
                bool on2 = voice.Active;
                bool hot = hover == Hit.Voice;
                Color bg = on2 ? (hot ? Theme.PinkBgHover : Theme.PinkBg) : (hot ? Theme.Hover : Theme.Chip);
                Theme.FillRounded(g, bg, voiceRect, S(6));
                if (on2) Theme.DrawRounded(g, Theme.Pink, voiceRect, S(6), 1f);
                TextRenderer.DrawText(g, on2 ? VoiceOnText : VoiceOffText(), fontChip, voiceRect,
                    on2 ? Theme.Pink : (hot ? Theme.Text : Theme.Grey),
                    Theme.TextFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            // кнопка обновления
            if (updState != UpdState.None && !updateRect.IsEmpty)
            {
                bool hot = hover == Hit.Update && updState == UpdState.Available;
                Theme.FillRounded(g, hot ? Theme.UpdateBgHover : Theme.UpdateBg, updateRect, S(6));
                Color c = updState == UpdState.Failed ? Theme.Red : Theme.Green;
                TextRenderer.DrawText(g, UpdateText(), fontChip, updateRect, c,
                    Theme.TextFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private void DrawGear(Graphics g, Rectangle r, bool hot)
        {
            if (hot) Theme.FillRounded(g, Theme.Hover, r, S(6));
            TextRenderer.DrawText(g, "⚙", fontIcon, r, hot ? Theme.Text : Theme.Grey,
                Theme.TextFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void DrawClose(Graphics g, Rectangle r, bool hot)
        {
            if (hot) Theme.FillRounded(g, Theme.Hover, r, S(6));
            float inset = r.Width * 0.33f;
            using (Pen pen = new Pen(hot ? Theme.Red : Theme.Grey, Math.Max(1f, 1.6f * scale)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, r.Left + inset, r.Top + inset, r.Right - inset, r.Bottom - inset);
                g.DrawLine(pen, r.Right - inset, r.Top + inset, r.Left + inset, r.Bottom - inset);
            }
        }

        // ---------------- состояние ----------------

        private void RefreshView()
        {
            if (IsDisposed) return;
            string status = StatusText();
            string line2 = Line2Text();
            if (status != shownStatus || line2 != shownLine2)
            {
                shownStatus = status;
                shownLine2 = line2;
                Invalidate();
            }
            string trayText = TrayText();
            if (trayText != shownTray)
            {
                shownTray = trayText;
                try { tray.Text = trayText; } catch { }
            }
        }

        private void OnClickerTick(object sender, EventArgs e)
        {
            if (IsDisposed || closing) return;
            long now = clicker.NowMs;

            if (Visible) RefreshView();

            if (updState == UpdState.Failed && now >= failUntil)
            {
                updState = UpdState.Available;
                Relayout();
            }

            // Раз в пару секунд заново поднимаем окно наверх (игры любят перекрывать)
            if (Visible && activeSettings == null && now - lastTopmost > 2000)
            {
                TopMost = false;
                TopMost = true;
                lastTopmost = now;
            }
        }

        private void ToggleVisible()
        {
            if (IsDisposed || closing) return;
            if (Visible)
            {
                Hide();
            }
            else
            {
                shownStatus = null;
                RefreshView();
                Show();
                TopMost = true;
            }
        }

        // ---------------- мышь ----------------

        private Hit HitTest(Point p)
        {
            if (gearRect.Contains(p)) return Hit.Gear;
            if (closeRect.Contains(p)) return Hit.Close;
            if (voiceRect.Contains(p)) return Hit.Voice;
            if (updState == UpdState.Available && !updateRect.IsEmpty && updateRect.Contains(p)) return Hit.Update;
            return Hit.None;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetHover(HitTest(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(Hit.None);
        }

        private void SetHover(Hit h)
        {
            if (h == hover) return;
            hover = h;
            Cursor = h == Hit.None ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            switch (HitTest(e.Location))
            {
                case Hit.Gear:
                    BeginInvoke(new Action(OpenSettings));
                    return;
                case Hit.Close:
                    ExitApp();
                    return;
                case Hit.Voice:
                    ToggleVoice();
                    return;
                case Hit.Update:
                    StartUpdate();
                    return;
            }

            // перетаскивание за любое место
            Point before = Location;
            Native.ReleaseCapture();
            Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)Native.HTCAPTION, IntPtr.Zero);
            if (!IsDisposed && Location != before)
            {
                settings.OverlayX = Left;
                settings.OverlayY = Top;
                settings.Save();
            }
        }

        // ---------------- настройки ----------------

        private void OpenSettings()
        {
            if (IsDisposed || closing || activeSettings != null) return;

            clicker.Stop(false);
            clicker.HotkeysEnabled = false;
            try
            {
                using (SettingsForm f = new SettingsForm(settings, appIcon))
                {
                    activeSettings = f;
                    DialogResult result = f.ShowDialog();
                    activeSettings = null;
                    if (result == DialogResult.OK && f.Result != null && !exitAfterSettings && !IsDisposed)
                    {
                        Settings ns = f.Result;
                        ns.OverlayX = settings.OverlayX;
                        ns.OverlayY = settings.OverlayY;
                        bool turnedOnUpdates = ns.CheckUpdates && !settings.CheckUpdates;
                        settings = ns;
                        settings.Save();
                        clicker.ApplySettings(settings);
                        voice.Name = settings.VoiceName;
                        miVoice.Text = VoiceMenuText();
                        Relayout();
                        shownStatus = null;
                        RefreshView();
                        if (turnedOnUpdates) CheckForUpdates(false);
                    }
                }
            }
            finally
            {
                activeSettings = null;
                if (!IsDisposed) clicker.HotkeysEnabled = true;
            }

            if (exitAfterSettings) ExitApp();
        }

        // ---------------- словесный режим ----------------

        private void ToggleVoice()
        {
            if (IsDisposed || closing) return;
            if (voice.Active)
            {
                voice.Stop();
                return;
            }
            if (!voice.Start())
                Balloon("Не нашёл русский голос Windows или звуковое устройство. Голос: Параметры → Время и язык → Речь", ToolTipIcon.Warning);
        }

        private void OnVoiceStateChanged()
        {
            if (IsDisposed) return;
            try { miVoice.Checked = voice.Active; } catch { }
            Invalidate();
        }

        // ---------------- обновления ----------------

        private void CheckForUpdates(bool manual)
        {
            if (IsDisposed || closing) return;
            Updater.CheckInBackground(this, delegate (ReleaseInfo info, bool ok)
            {
                if (IsDisposed || closing) return;
                if (!ok || info == null)
                {
                    if (manual) Balloon("Не удалось проверить обновления", ToolTipIcon.Warning);
                    return;
                }
                if (info.Version > Updater.CurrentVersion)
                {
                    latest = info;
                    if (updState == UpdState.None) updState = UpdState.Available;
                    Relayout();
                    if (manual)
                    {
                        if (!Visible) ToggleVisible();
                        Balloon("Есть версия v" + info.Version.ToString(3) + " — жми кнопку в окошке", ToolTipIcon.Info);
                    }
                }
                else if (manual)
                {
                    Balloon("У тебя последняя версия (" + Updater.CurrentVersionText + ")", ToolTipIcon.Info);
                }
            });
        }

        private void StartUpdate()
        {
            if (updState != UpdState.Available || latest == null) return;
            updState = UpdState.Downloading;
            SetHover(Hit.None);
            Relayout();

            Updater.DownloadInBackground(this, latest, delegate (string path, Exception error)
            {
                if (IsDisposed || closing) return;
                if (error != null || path == null)
                {
                    FailUpdate();
                    return;
                }
                clicker.Stop(false);
                try
                {
                    Updater.InstallAndRestart(path);
                }
                catch
                {
                    FailUpdate();
                    return;
                }
                ExitApp();
            });
        }

        private void FailUpdate()
        {
            updState = UpdState.Failed;
            failUntil = clicker.NowMs + 4000;
            Relayout();
        }

        private void Balloon(string text, ToolTipIcon icon)
        {
            try
            {
                tray.ShowBalloonTip(4000, "WARDOGS autoclicker", text, icon);
            }
            catch
            {
            }
        }

        // ---------------- жизненный цикл ----------------

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            clicker.StartPolling();
            if (settings.CheckUpdates) CheckForUpdates(false);
        }

        public void ExitApp()
        {
            if (closing || IsDisposed) return;
            if (activeSettings != null)
            {
                // сначала закрываем модальное окно, выход — после возврата из ShowDialog
                exitAfterSettings = true;
                activeSettings.Close();
                return;
            }
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            closing = true;
            clicker.Stop(false);
            clicker.Dispose();
            voice.Dispose();
            try
            {
                tray.Visible = false;
                tray.Dispose();
            }
            catch
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                clicker.Dispose();
                voice.Dispose();
                tray.Dispose();
                trayMenu.Dispose();
                fontStatus.Dispose();
                fontSmall.Dispose();
                fontChip.Dispose();
                fontIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
