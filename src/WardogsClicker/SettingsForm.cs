using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace WardogsClicker
{
    /// <summary>Окно настроек: переназначение клавиш, режим, интервал, звук, обновления, словесный режим.</summary>
    internal sealed class SettingsForm : Form
    {
        private static readonly string[] KeyTitles =
        {
            "Запуск и стоп кликера",
            "Скрыть / показать окошко",
            "Закрыть программу",
            "Кликер нажимает за тебя",
            "Клавиша словесного режима"
        };

        private const int ActionIndex = 3;
        private const int VoiceIndex = 4; // необязательный хоткей словесного режима (0 = не назначен)
        private const string CapturePrompt = "Нажми клавишу… (Esc — отмена)";
        private const string NotAssigned = "не назначено";

        private readonly Settings original;
        private readonly float scale;
        private readonly int[] keys = new int[5];
        private readonly Button[] keyButtons = new Button[5];

        private readonly RadioButton rbClick;
        private readonly RadioButton rbHold;
        private readonly NumericUpDown nudMin;
        private readonly NumericUpDown nudMax;
        private readonly Label lblFrom;
        private readonly Label lblTo;
        private readonly Label lblMs;
        private readonly CheckBox cbSound;
        private readonly CheckBox cbUpdates;
        private readonly TextBox tbVoiceName;
        private readonly Button btnClearVoiceKey;
        private readonly LinkLabel lnkPhrases;
        private readonly Label lblError;
        private readonly Button btnSave;
        private readonly Button btnCancel;
        private readonly Button btnReset;
        private readonly Font fontHeader;
        private readonly Font fontHint;

        // захват клавиши
        private readonly System.Windows.Forms.Timer captureTimer;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly bool[] heldAtStart = new bool[256];
        private int captureIndex = -1;
        private int swallowVk;
        private long swallowUntil;

        public Settings Result { get; private set; }

        public SettingsForm(Settings current, Icon icon)
        {
            original = current.Clone();
            scale = DeviceDpi / 96f;
            if (scale <= 0.1f) scale = 1f;

            SuspendLayout();

            AutoScaleMode = AutoScaleMode.None;
            Font = new Font(Theme.FontName, 9f, FontStyle.Regular);
            fontHeader = new Font(Theme.FontNameSemibold, 10f, FontStyle.Regular);
            fontHint = new Font(Theme.FontName, 8f, FontStyle.Regular);
            Text = "WARDOGS autoclicker — настройки";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = true;
            KeyPreview = true;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            if (icon != null) Icon = icon;
            ClientSize = new Size(S(440), S(648));

            // ---- клавиши ----
            AddHeader("Горячие клавиши", 14);
            Label lblVersion = new Label();
            lblVersion.AutoSize = false;
            lblVersion.TextAlign = ContentAlignment.MiddleRight;
            lblVersion.Font = fontHint;
            lblVersion.ForeColor = Theme.Grey;
            lblVersion.Text = Updater.CurrentVersionText;
            lblVersion.Bounds = new Rectangle(S(300), S(16), S(120), S(20));
            Controls.Add(lblVersion);

            for (int i = 0; i < 4; i++)
            {
                AddKeyRow(i, 44 + i * 38, 190);
            }

            Label hint = new Label();
            hint.AutoSize = false;
            hint.Font = fontHint;
            hint.ForeColor = Theme.Grey;
            hint.Text = "Первые три клавиши управляют кликером.\r\n"
                + "Четвёртая — что кликер нажимает за тебя: ЛКМ, ПКМ или любая клавиша.\r\n"
                + "Esc отменяет выбор, назначить его нельзя.";
            hint.Bounds = new Rectangle(S(20), S(194), S(400), S(42));
            Controls.Add(hint);

            // ---- режим ----
            AddHeader("Режим", 238);
            rbClick = new RadioButton();
            rbClick.AutoSize = true;
            rbClick.Text = "Кликать";
            rbClick.Location = new Point(S(20), S(264));
            rbClick.CheckedChanged += delegate { UpdateEnabled(); };
            Controls.Add(rbClick);

            lblFrom = AddLabel("интервал от", 40, 293);
            nudMin = AddNumber(128, 290, 80, Settings.MinInterval, Settings.MaxInterval, 10);
            lblTo = AddLabel("до", 216, 293);
            nudMax = AddNumber(242, 290, 80, Settings.MinInterval, Settings.MaxInterval, 10);
            lblMs = AddLabel("мс", 330, 293);

            rbHold = new RadioButton();
            rbHold.AutoSize = true;
            rbHold.Text = "Зажать и держать (до повторного нажатия)";
            rbHold.Location = new Point(S(20), S(322));
            rbHold.CheckedChanged += delegate { UpdateEnabled(); };
            Controls.Add(rbHold);

            // ---- прочее ----
            AddHeader("Прочее", 356);
            cbSound = AddCheck("Звук при включении", 382);
            cbUpdates = AddCheck("Проверять обновления при запуске", 408);

            // ---- словесный режим ----
            AddHeader("Словесный режим", 442);
            AddLabel("Кому (в дательном падеже)", 20, 473);
            tbVoiceName = new TextBox();
            tbVoiceName.BorderStyle = BorderStyle.FixedSingle;
            tbVoiceName.BackColor = Theme.Chip;
            tbVoiceName.ForeColor = Theme.Text;
            tbVoiceName.MaxLength = Settings.MaxVoiceNameLength;
            tbVoiceName.Bounds = new Rectangle(S(230), S(470), S(190), S(24));
            Controls.Add(tbVoiceName);

            AddKeyRow(VoiceIndex, 506, 154);
            btnClearVoiceKey = new Button();
            Theme.StyleButton(btnClearVoiceKey, false);
            btnClearVoiceKey.Text = "✕";
            btnClearVoiceKey.Bounds = new Rectangle(S(390), S(506), S(30), S(30));
            btnClearVoiceKey.Click += delegate
            {
                if (Swallowing) return;
                keys[VoiceIndex] = 0;
                keyButtons[VoiceIndex].Text = KeyText(VoiceIndex);
            };
            Controls.Add(btnClearVoiceKey);

            lnkPhrases = new LinkLabel();
            lnkPhrases.AutoSize = true;
            lnkPhrases.Text = "Открыть файл с фразами";
            lnkPhrases.LinkColor = Theme.Green;
            lnkPhrases.ActiveLinkColor = Theme.Text;
            lnkPhrases.VisitedLinkColor = Theme.Green;
            lnkPhrases.Location = new Point(S(20), S(546));
            lnkPhrases.LinkClicked += delegate { OpenPhrasesFile(); };
            Controls.Add(lnkPhrases);

            lblError = new Label();
            lblError.AutoSize = false;
            lblError.ForeColor = Theme.Red;
            lblError.Bounds = new Rectangle(S(20), S(572), S(400), S(22));
            Controls.Add(lblError);

            // ---- кнопки ----
            btnReset = new Button();
            Theme.StyleButton(btnReset, false);
            btnReset.Text = "Сбросить";
            btnReset.Bounds = new Rectangle(S(20), S(600), S(100), S(32));
            btnReset.Click += delegate
            {
                if (Swallowing) return;
                Settings d = new Settings();
                d.CheckUpdates = cbUpdates.Checked; // сброс касается клавиш/режима, а не обновлений
                FillFrom(d);
                lblError.Text = "";
            };
            Controls.Add(btnReset);

            btnCancel = new Button();
            Theme.StyleButton(btnCancel, false);
            btnCancel.Text = "Отмена";
            btnCancel.Bounds = new Rectangle(S(214), S(600), S(100), S(32));
            btnCancel.Click += delegate
            {
                if (Swallowing) return;
                DialogResult = DialogResult.Cancel;
            };
            Controls.Add(btnCancel);

            btnSave = new Button();
            Theme.StyleButton(btnSave, true);
            btnSave.Text = "Сохранить";
            btnSave.Bounds = new Rectangle(S(320), S(600), S(100), S(32));
            btnSave.Click += delegate
            {
                if (captureIndex < 0 && Swallowing) return;
                SaveAndClose();
            };
            Controls.Add(btnSave);

            captureTimer = new System.Windows.Forms.Timer();
            captureTimer.Interval = 15;
            captureTimer.Tick += CaptureTimer_Tick;

            FillFrom(original);

            ResumeLayout(false);
            PerformLayout();
        }

        private int S(float v)
        {
            return (int)Math.Round(v * scale);
        }

        private void AddKeyRow(int index, int y, int buttonWidth)
        {
            Label l = new Label();
            l.AutoSize = true;
            l.Text = KeyTitles[index];
            l.Location = new Point(S(20), S(y + 6));
            Controls.Add(l);

            Button b = new Button();
            Theme.StyleButton(b, false);
            b.Bounds = new Rectangle(S(230), S(y), S(buttonWidth), S(30));
            b.Tag = index;
            b.Click += KeyButton_Click;
            keyButtons[index] = b;
            Controls.Add(b);
        }

        private void AddHeader(string text, int y)
        {
            Label l = new Label();
            l.AutoSize = true;
            l.Font = fontHeader;
            l.ForeColor = Theme.Green;
            l.Text = text;
            l.Location = new Point(S(18), S(y));
            Controls.Add(l);
        }

        private Label AddLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.AutoSize = true;
            l.Text = text;
            l.Location = new Point(S(x), S(y));
            Controls.Add(l);
            return l;
        }

        private NumericUpDown AddNumber(int x, int y, int w, int min, int max, int step)
        {
            NumericUpDown n = new NumericUpDown();
            n.Minimum = min;
            n.Maximum = max;
            n.Increment = step;
            n.Value = min;
            n.BackColor = Theme.Chip;
            n.ForeColor = Theme.Text;
            n.BorderStyle = BorderStyle.FixedSingle;
            n.Location = new Point(S(x), S(y));
            n.Width = S(w);
            Controls.Add(n);
            return n;
        }

        private CheckBox AddCheck(string text, int y)
        {
            CheckBox c = new CheckBox();
            c.AutoSize = true;
            c.Text = text;
            c.Location = new Point(S(20), S(y));
            Controls.Add(c);
            return c;
        }

        private static decimal Clamp(NumericUpDown n, int value)
        {
            decimal v = value;
            if (v < n.Minimum) v = n.Minimum;
            if (v > n.Maximum) v = n.Maximum;
            return v;
        }

        private string KeyText(int index)
        {
            if (index == VoiceIndex && keys[index] == 0) return NotAssigned;
            return KeyNames.Name(keys[index]);
        }

        private void FillFrom(Settings s)
        {
            CancelCapture();
            keys[0] = s.ToggleKey;
            keys[1] = s.HideKey;
            keys[2] = s.ExitKey;
            keys[3] = s.ActionKey;
            keys[4] = s.VoiceKey;
            for (int i = 0; i < keys.Length; i++) keyButtons[i].Text = KeyText(i);

            rbClick.Checked = s.Mode == ClickMode.Click;
            rbHold.Checked = s.Mode == ClickMode.Hold;
            nudMin.Value = Clamp(nudMin, s.IntervalMin);
            nudMax.Value = Clamp(nudMax, s.IntervalMax);
            cbSound.Checked = s.Sound;
            cbUpdates.Checked = s.CheckUpdates;
            tbVoiceName.Text = s.VoiceName;
            UpdateEnabled();
        }

        private void UpdateEnabled()
        {
            bool click = rbClick.Checked;
            nudMin.Enabled = click;
            nudMax.Enabled = click;
            lblFrom.ForeColor = click ? Theme.Text : Theme.Idle;
            lblTo.ForeColor = click ? Theme.Text : Theme.Idle;
            lblMs.ForeColor = click ? Theme.Text : Theme.Idle;
        }

        private void OpenPhrasesFile()
        {
            try
            {
                string path = PhraseGenerator.EnsureFile();
                if (path == null)
                {
                    lblError.Text = "Не удалось создать файл с фразами";
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
                lblError.Text = "Не удалось открыть файл с фразами";
            }
        }

        // ---------------- захват клавиши ----------------

        /// <summary>Идёт захват или только что закончился — клавиатура и кнопки формы не должны срабатывать.</summary>
        private bool Swallowing
        {
            get { return captureIndex >= 0 || swallowVk != 0 || clock.ElapsedMilliseconds < swallowUntil; }
        }

        private void KeyButton_Click(object sender, EventArgs e)
        {
            // клик, которым только что выбрали ЛКМ, не должен запускать захват заново
            if (captureIndex < 0 && Swallowing) return;
            int index = (int)((Button)sender).Tag;
            StartCapture(index);
        }

        private void StartCapture(int index)
        {
            CancelCapture();
            swallowVk = 0;
            captureIndex = index;
            for (int vk = 1; vk <= 0xFE; vk++) heldAtStart[vk] = Native.IsDown(vk);
            Button b = keyButtons[index];
            b.Text = CapturePrompt;
            b.BackColor = Theme.UpdateBg;
            b.FlatAppearance.BorderColor = Theme.Green;
            lblError.Text = "";
            captureTimer.Start();
        }

        private void EndCapture(int acceptedVk)
        {
            int index = captureIndex;
            captureIndex = -1;
            if (index >= 0)
            {
                if (acceptedVk > 0) keys[index] = acceptedVk;
                Button b = keyButtons[index];
                Theme.StyleButton(b, false);
                b.Text = KeyText(index);
            }
            // ждём, пока нажатую клавишу отпустят, чтобы она не нажала кнопку формы
            swallowVk = acceptedVk > 0 ? acceptedVk : 0;
            swallowUntil = clock.ElapsedMilliseconds + 150;
            captureTimer.Start();
        }

        private void CancelCapture()
        {
            if (captureIndex >= 0) EndCapture(0);
        }

        private void CaptureTimer_Tick(object sender, EventArgs e)
        {
            long now = clock.ElapsedMilliseconds;

            if (captureIndex < 0)
            {
                if (swallowVk != 0 && Native.IsDown(swallowVk))
                {
                    swallowUntil = now + 150;
                    return;
                }
                swallowVk = 0;
                if (now >= swallowUntil) captureTimer.Stop();
                return;
            }

            for (int vk = 1; vk <= 0xFE; vk++)
            {
                // обобщённые Shift/Ctrl/Alt пропускаем — ловим левые/правые (0xA0–0xA5)
                if (vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0x03) continue;
                bool down = Native.IsDown(vk);
                if (heldAtStart[vk])
                {
                    if (!down) heldAtStart[vk] = false;
                    continue;
                }
                if (!down) continue;

                if (vk == 0x1B)
                {
                    EndCapture(0);
                    swallowVk = 0x1B; // Esc не должен закрыть окно
                    return;
                }
                if (captureIndex != ActionIndex && Native.IsMouseButton(vk)) continue;

                EndCapture(vk);
                return;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Swallowing)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (Swallowing)
            {
                e.Handled = true;
                return;
            }
            base.OnKeyUp(e);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (Swallowing)
            {
                e.Handled = true;
                return;
            }
            base.OnKeyPress(e);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (Swallowing) return true;
            if (keyData == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                return true;
            }
            return base.ProcessDialogKey(keyData);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (Swallowing) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------------- сохранение ----------------

        private void SaveAndClose()
        {
            CancelCapture();
            lblError.Text = "";

            for (int i = 0; i < keys.Length; i++)
            {
                if (keys[i] == 0) continue; // только необязательный хоткей словесного режима
                for (int j = i + 1; j < keys.Length; j++)
                {
                    if (keys[i] == keys[j])
                    {
                        lblError.Text = "Клавиша " + KeyNames.Name(keys[i]) + " назначена дважды";
                        return;
                    }
                }
            }
            for (int i = 0; i < keys.Length; i++)
            {
                if (i == VoiceIndex && keys[i] == 0) continue;
                bool ok = i == ActionIndex ? Settings.IsValidActionKey(keys[i]) : Settings.IsValidHotkey(keys[i]);
                if (!ok)
                {
                    lblError.Text = "«" + KeyTitles[i] + "»: на " + KeyNames.Name(keys[i]) + " назначить нельзя";
                    return;
                }
            }
            if (nudMin.Value > nudMax.Value)
            {
                lblError.Text = "Интервал: «от» не может быть больше «до»";
                return;
            }

            Settings s = original.Clone();
            s.ToggleKey = keys[0];
            s.HideKey = keys[1];
            s.ExitKey = keys[2];
            s.ActionKey = keys[3];
            s.VoiceKey = keys[4];
            s.Mode = rbHold.Checked ? ClickMode.Hold : ClickMode.Click;
            s.IntervalMin = (int)nudMin.Value;
            s.IntervalMax = (int)nudMax.Value;
            s.Sound = cbSound.Checked;
            s.CheckUpdates = cbUpdates.Checked;
            s.VoiceName = Settings.CleanVoiceName(tbVoiceName.Text);
            s.Normalize();
            Result = s;
            DialogResult = DialogResult.OK;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            captureTimer.Stop();
            captureIndex = -1;
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                captureTimer.Dispose();
                fontHeader.Dispose();
                fontHint.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
