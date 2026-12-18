using System;
using System.Diagnostics;
using System.Threading;

namespace WardogsClicker
{
    /// <summary>
    /// Логика кликера: опрос хоткеев таймером (GetAsyncKeyState, по фронту) и отправка кликов/зажатия.
    /// Все методы вызываются из UI-потока, кроме ReleaseHeld (его можно звать откуда угодно).
    /// </summary>
    internal sealed class Clicker : IDisposable
    {
        private const int HoldRecheckMs = 250;

        /// <summary>Текущий экземпляр — для аварийного отпускания клавиши из глобальных обработчиков ошибок.</summary>
        public static Clicker Current;

        private Settings settings;
        private readonly System.Windows.Forms.Timer timer;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly Random random = new Random();

        private volatile bool running;
        private volatile bool holding;
        private int heldKey;
        private long nextClickAt;
        private long startedAt;
        private long lastHoldCheck;
        private int clicks;

        private bool prevToggle;
        private bool prevHide;
        private bool prevExit;
        private bool prevVoice;
        private bool hotkeysEnabled = true;
        private bool disposed;

        public event EventHandler StateChanged;
        public event EventHandler HideRequested;
        public event EventHandler ExitRequested;
        public event EventHandler VoiceToggleRequested;
        public event EventHandler Ticked;

        public Clicker(Settings settings)
        {
            this.settings = settings;
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 15;
            timer.Tick += OnTick;
            SyncKeyStates();
            Current = this;
        }

        public bool Running { get { return running; } }
        public int Clicks { get { return clicks; } }
        public long NowMs { get { return clock.ElapsedMilliseconds; } }

        public TimeSpan HoldTime
        {
            get { return running ? TimeSpan.FromMilliseconds(clock.ElapsedMilliseconds - startedAt) : TimeSpan.Zero; }
        }

        public bool HotkeysEnabled
        {
            get { return hotkeysEnabled; }
            set
            {
                hotkeysEnabled = value;
                // чтобы клавиша, зажатая в момент включения, не сработала как нажатие
                if (value) SyncKeyStates();
            }
        }

        public void StartPolling()
        {
            if (!disposed) timer.Start();
        }

        public void ApplySettings(Settings newSettings)
        {
            Stop(false);
            settings = newSettings;
            SyncKeyStates();
        }

        private void SyncKeyStates()
        {
            prevToggle = Native.IsDown(settings.ToggleKey);
            prevHide = Native.IsDown(settings.HideKey);
            prevExit = Native.IsDown(settings.ExitKey);
            prevVoice = settings.VoiceKey != 0 && Native.IsDown(settings.VoiceKey);
        }

        public void Toggle()
        {
            if (running) Stop(true);
            else Start(true);
        }

        public void Start(bool beep)
        {
            if (running || disposed) return;
            long now = clock.ElapsedMilliseconds;
            clicks = 0;
            startedAt = now;
            nextClickAt = now;
            lastHoldCheck = now;
            running = true;
            if (settings.Mode == ClickMode.Hold)
            {
                heldKey = settings.ActionKey;
                holding = true;
                Native.Send(heldKey, true);
            }
            if (beep) Beep(1000);
            RaiseStateChanged();
        }

        /// <summary>Остановить. Идемпотентно: повторный вызов ничего не делает. Если держим клавишу — отпускаем.</summary>
        public void Stop(bool beep)
        {
            bool wasRunning = running;
            ReleaseHeld();
            if (!wasRunning) return;
            if (beep) Beep(500);
            RaiseStateChanged();
        }

        /// <summary>Аварийная остановка без событий: отпустить зажатую клавишу.</summary>
        public void ReleaseHeld()
        {
            running = false;
            if (holding)
            {
                holding = false;
                try { Native.Send(heldKey, false); } catch { }
            }
        }

        private void RaiseStateChanged()
        {
            EventHandler h = StateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void Beep(int freq)
        {
            if (!settings.Sound) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Console.Beep(freq, 60); } catch { }
            });
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (disposed) return;

            bool exitDown = Native.IsDown(settings.ExitKey);
            bool toggleDown = Native.IsDown(settings.ToggleKey);
            bool hideDown = Native.IsDown(settings.HideKey);
            bool voiceDown = settings.VoiceKey != 0 && Native.IsDown(settings.VoiceKey);
            bool exitEdge = exitDown && !prevExit;
            bool toggleEdge = toggleDown && !prevToggle;
            bool hideEdge = hideDown && !prevHide;
            bool voiceEdge = voiceDown && !prevVoice;
            prevExit = exitDown;
            prevToggle = toggleDown;
            prevHide = hideDown;
            prevVoice = voiceDown;

            if (hotkeysEnabled)
            {
                if (exitEdge)
                {
                    Stop(false);
                    EventHandler h = ExitRequested;
                    if (h != null) h(this, EventArgs.Empty);
                    return;
                }
                if (toggleEdge) Toggle();
                if (hideEdge)
                {
                    EventHandler h = HideRequested;
                    if (h != null) h(this, EventArgs.Empty);
                }
                if (voiceEdge)
                {
                    EventHandler h = VoiceToggleRequested;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }

            if (running)
            {
                long now = clock.ElapsedMilliseconds;
                if (settings.Mode == ClickMode.Click)
                {
                    if (now >= nextClickAt)
                    {
                        Native.Send(settings.ActionKey, true);
                        Thread.Sleep(10);
                        Native.Send(settings.ActionKey, false);
                        clicks++;
                        nextClickAt = now + random.Next(settings.IntervalMin, settings.IntervalMax + 1);
                    }
                }
                else if (holding && now - lastHoldCheck >= HoldRecheckMs)
                {
                    lastHoldCheck = now;
                    // пользователь сам нажал и отпустил клавишу — зажимаем заново
                    if (!Native.IsDown(heldKey)) Native.Send(heldKey, true);
                }
            }

            EventHandler t = Ticked;
            if (t != null) t(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            if (disposed) return;
            ReleaseHeld();
            disposed = true;
            timer.Stop();
            timer.Dispose();
            if (Current == this) Current = null;
        }
    }
}
