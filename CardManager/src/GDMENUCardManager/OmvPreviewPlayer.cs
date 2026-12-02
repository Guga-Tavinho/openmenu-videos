using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GDMENUCardManager.Core.Video;

namespace GDMENUCardManager
{
    /// <summary>
    /// Plays a converted clip (.OMV) inside a WPF window: frames decoded on the
    /// fly into a WriteableBitmap, sound from a temporary WAV through MediaPlayer.
    /// Loops like openMenu does.
    /// </summary>
    public sealed class OmvPreviewPlayer : IDisposable
    {
        private readonly OmvReader _clip;
        private readonly int[] _pixels;
        private readonly DispatcherTimer _timer;
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly MediaPlayer _audio;
        private readonly string _wavPath;
        private int _shown = -1;

        public WriteableBitmap Frame { get; }
        /// <summary>Display aspect (e.g. 4:3) the picture should be drawn at.</summary>
        public double Aspect => (double)_clip.DisplayWidth / _clip.DisplayHeight;
        public bool IsPlaying => _clock.IsRunning;
        public TimeSpan Duration => _clip.Duration;
        public TimeSpan Position => TimeSpan.FromTicks(_clock.Elapsed.Ticks % Math.Max(1, _clip.Duration.Ticks));

        public event EventHandler StateChanged;

        public OmvPreviewPlayer(string omvPath)
        {
            _clip = new OmvReader(omvPath);
            _pixels = new int[_clip.Size * _clip.Size];
            Frame = new WriteableBitmap(_clip.Size, _clip.Size, 96, 96, PixelFormats.Bgra32, null);

            var wav = _clip.BuildWav();
            if (wav != null)
            {
                _wavPath = Path.Combine(Path.GetTempPath(), "GDMENUCardManager_preview_" + Guid.NewGuid().ToString("N") + ".wav");
                File.WriteAllBytes(_wavPath, wav);
                _audio = new MediaPlayer();
                _audio.Open(new Uri(_wavPath));
            }

            _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
            _timer.Tick += (_, _) => Tick();
            ShowFrame(0);
        }

        public void Play()
        {
            if (IsPlaying || _clip.FrameCount == 0)
                return;
            if (_audio != null)
            {
                _audio.Position = Position;
                _audio.Play();
            }
            _clock.Start();
            _timer.Start();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        public void Pause()
        {
            if (!IsPlaying)
                return;
            _clock.Stop();
            _timer.Stop();
            _audio?.Pause();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        public void Toggle()
        {
            if (IsPlaying) Pause(); else Play();
        }

        private void Tick()
        {
            var elapsed = _clock.Elapsed;
            if (elapsed >= _clip.Duration)
            {
                // loop: restart picture and sound together
                _clock.Restart();
                if (_audio != null)
                {
                    _audio.Position = TimeSpan.Zero;
                    _audio.Play();
                }
                elapsed = TimeSpan.Zero;
            }
            int frame = Math.Min(_clip.FrameCount - 1, (int)(elapsed.TotalSeconds * _clip.Fps));
            ShowFrame(frame);
        }

        private void ShowFrame(int index)
        {
            if (index == _shown || _clip.FrameCount == 0)
                return;
            _clip.DecodeFrame(index, _pixels);
            Frame.WritePixels(new Int32Rect(0, 0, _clip.Size, _clip.Size), _pixels, _clip.Size * 4, 0);
            _shown = index;
        }

        public void Dispose()
        {
            _timer.Stop();
            _clock.Stop();
            if (_audio != null)
            {
                _audio.Stop();
                _audio.Close();
            }
            if (_wavPath != null)
            {
                try { File.Delete(_wavPath); } catch { /* still open, the temp folder gets it later */ }
            }
        }
    }
}
