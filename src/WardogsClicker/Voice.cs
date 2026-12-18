using System;
using System.Globalization;
using System.Speech.Synthesis;
using System.Windows.Forms;

namespace WardogsClicker
{
    /// <summary>
    /// Словесный режим: пока включён, раз в 4–9 секунд (от конца предыдущей фразы)
    /// проговаривает сгенерированную фразу русским голосом Windows. От кликера не зависит.
    /// Любая ошибка синтезатора выключает режим и не роняет программу; следующее включение пробует заново.
    /// </summary>
    internal sealed class VoiceSession : IDisposable
    {
        private readonly Control ui;
        private readonly PhraseGenerator generator = new PhraseGenerator();
        private readonly System.Windows.Forms.Timer pause;
        private readonly Random random = new Random();
        private SpeechSynthesizer synth;
        private bool broken;
        private bool active;
        private bool disposed;

        public event EventHandler StateChanged;

        /// <summary>Кому говорим (в дательном падеже).</summary>
        public string Name { get; set; }

        public bool Active { get { return active; } }

        public VoiceSession(Control ui)
        {
            this.ui = ui;
            Name = Settings.DefaultVoiceName;
            pause = new System.Windows.Forms.Timer();
            pause.Tick += delegate
            {
                pause.Stop();
                SpeakNext();
            };
        }

        /// <summary>Включить. false — нет русского голоса/аудио, режим не включён.</summary>
        public bool Start()
        {
            if (disposed) return false;
            if (active) return true;
            // прошлая попытка не удалась (голос ещё не был установлен, звук отваливался) —
            // при каждом ручном включении пробуем заново, без перезапуска кликера
            if (broken) ResetSynth();
            if (!EnsureSynth()) return false;
            generator.Load(); // перечитываем phrases.txt при каждом включении
            active = true;
            RaiseStateChanged();
            SpeakNext();
            return active;
        }

        public void Stop()
        {
            if (!active) return;
            active = false;
            pause.Stop();
            CancelSpeech();
            RaiseStateChanged();
        }

        public void Toggle()
        {
            if (active) Stop();
            else Start();
        }

        private void ResetSynth()
        {
            broken = false;
            if (synth == null) return;
            try
            {
                synth.SpeakCompleted -= OnSpeakCompleted;
                synth.SpeakAsyncCancelAll();
                synth.Dispose();
            }
            catch
            {
            }
            synth = null;
        }

        private bool EnsureSynth()
        {
            if (broken) return false;
            if (synth != null) return true;
            SpeechSynthesizer s = null;
            try
            {
                s = new SpeechSynthesizer();
                string voiceName = null;
                foreach (InstalledVoice v in s.GetInstalledVoices())
                {
                    if (!v.Enabled || v.VoiceInfo == null) continue;
                    CultureInfo c = v.VoiceInfo.Culture;
                    if (c != null && c.Name.StartsWith("ru", StringComparison.OrdinalIgnoreCase))
                    {
                        voiceName = v.VoiceInfo.Name;
                        break;
                    }
                }
                if (voiceName == null)
                {
                    s.Dispose();
                    broken = true;
                    return false;
                }
                s.SelectVoice(voiceName);
                s.SetOutputToDefaultAudioDevice();
                s.Rate = -2; // помедленнее, «томно»
                s.SpeakCompleted += OnSpeakCompleted;
                synth = s;
                return true;
            }
            catch
            {
                broken = true;
                if (s != null)
                {
                    try { s.Dispose(); } catch { }
                }
                return false;
            }
        }

        private void SpeakNext()
        {
            if (!active || synth == null || disposed) return;
            try
            {
                if (synth.State != SynthesizerState.Ready)
                {
                    ScheduleNext();
                    return;
                }
                string phrase = generator.Next(Name);
                if (string.IsNullOrEmpty(phrase))
                {
                    ScheduleNext();
                    return;
                }
                synth.SpeakAsync(phrase);
            }
            catch
            {
                Fail();
            }
        }

        private void OnSpeakCompleted(object sender, SpeakCompletedEventArgs e)
        {
            // фразу оборвали сами (Stop/SpeakAsyncCancelAll) — это не ошибка, даже если Error заполнен
            if (e.Cancelled || e.Error is OperationCanceledException) return;
            bool failed = e.Error != null;
            try
            {
                if (ui.IsHandleCreated && !ui.IsDisposed)
                {
                    ui.BeginInvoke(new Action(delegate
                    {
                        if (failed) Fail();
                        else ScheduleNext();
                    }));
                }
            }
            catch
            {
            }
        }

        private void ScheduleNext()
        {
            if (!active || disposed) return;
            pause.Stop();
            pause.Interval = random.Next(4000, 9001);
            pause.Start();
        }

        private void Fail()
        {
            broken = true;
            bool wasActive = active;
            active = false;
            pause.Stop();
            CancelSpeech();
            if (wasActive) RaiseStateChanged();
        }

        private void CancelSpeech()
        {
            try
            {
                if (synth != null) synth.SpeakAsyncCancelAll();
            }
            catch
            {
            }
        }

        private void RaiseStateChanged()
        {
            EventHandler h = StateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            active = false;
            pause.Stop();
            pause.Dispose();
            CancelSpeech();
            try
            {
                if (synth != null)
                {
                    synth.SpeakCompleted -= OnSpeakCompleted;
                    synth.Dispose();
                }
            }
            catch
            {
            }
            synth = null;
        }
    }
}
