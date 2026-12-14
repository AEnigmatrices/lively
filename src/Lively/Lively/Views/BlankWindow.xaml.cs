using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Threading.Tasks;
using System.Windows.Media.Animation;

namespace Lively.Views
{
    /// <summary>
    /// Blank window
    /// </summary>
    public partial class BlankWindow : Window
    {
        public event EventHandler FadeInAnimationCompleted;
        private readonly double fadeInDuration = 0f;
        private readonly double fadeOutDuration = 0f;

        public BlankWindow()
        {
            InitializeComponent();
        }

        public BlankWindow(double fadeInDuration, double fadeOutDuration) : this(fadeInDuration, fadeOutDuration, false) { }

        internal BlankWindow(double fadeInDuration, double fadeOutDuration, bool ownerControlsClose) : this()
        {
            this.Opacity = 0;
            this.AllowsTransparency = true;
            this.WindowStyle = WindowStyle.None;
            this.fadeInDuration = fadeInDuration;
            this.fadeOutDuration = fadeOutDuration;
            this.Loaded += Window_Loaded;
            if (!ownerControlsClose)
                this.Closing += Window_Closing;
        }

        // The screensaver owns this window until Closed, not just until
        // WPF accepts an animation request. Emergency rollback uses Close().
        internal async Task CloseWithFadeAsync()
        {
            Dispatcher.VerifyAccess();
            if (!IsVisible || fadeOutDuration <= 0)
            {
                Close();
                return;
            }

            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            bool closed = false;
            void OnClosed(object sender, EventArgs args)
            {
                closed = true;
                completion.TrySetResult();
            }
            Closed += OnClosed;
            try
            {
                var animation = new DoubleAnimation(0, (Duration)TimeSpan.FromMilliseconds(fadeOutDuration))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
                };
                animation.Completed += (sender, args) => completion.TrySetResult();
                BeginAnimation(UIElement.OpacityProperty, animation);
                // Do not let a missing animation completion hold admission forever.
                // A timeout propagates to the owner, which can close directly.
                await completion.Task.WaitAsync(TimeSpan.FromMilliseconds(fadeOutDuration + 5000));
                if (!closed)
                    Close();
            }
            finally
            {
                Closed -= OnClosed;
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            this.Closing -= Window_Closing;
            e.Cancel = true;
            var anim = new DoubleAnimation(0, (Duration)TimeSpan.FromMilliseconds(fadeOutDuration)) {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
            };
            anim.Completed += (s, _) => this.Close();
            this.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            var anim = new DoubleAnimation(0, 1, (Duration)TimeSpan.FromMilliseconds(fadeInDuration)) {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseIn }
            };
            anim.Completed += (s, e) => FadeInAnimationCompleted?.Invoke(this, EventArgs.Empty);
            this.BeginAnimation(UIElement.OpacityProperty, anim);
        }
    }
}
