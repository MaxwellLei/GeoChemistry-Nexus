using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace GeoChemistryNexus.Controls
{
    public class LoadingSkeletonOverlay : UserControl
    {
        public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
            nameof(IsActive), typeof(bool), typeof(LoadingSkeletonOverlay),
            new PropertyMetadata(false, (target, args) => ((LoadingSkeletonOverlay)target).SetActive((bool)args.NewValue)));

        private readonly TranslateTransform _progressOffset = new();

        public LoadingSkeletonOverlay()
        {
            IsVisibleChanged += (_, _) => UpdateProgressAnimation();
        }

        public bool IsActive
        {
            get => (bool)GetValue(IsActiveProperty);
            set => SetValue(IsActiveProperty, value);
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            if (GetTemplateChild("PART_ProgressTrack") is Rectangle { Fill: LinearGradientBrush fill } track)
            {
                var brush = fill.IsFrozen ? fill.Clone() : fill;
                brush.RelativeTransform = _progressOffset;
                track.Fill = brush;
            }
        }

        private void SetActive(bool active)
        {
            BeginAnimation(OpacityProperty, null);
            IsHitTestVisible = active;
            if (active)
            {
                Visibility = Visibility.Visible;
                return;
            }

            if (!IsVisible || !SystemParameters.ClientAreaAnimation)
            {
                Visibility = Visibility.Collapsed;
                return;
            }

            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
            fade.Completed += (_, _) =>
            {
                if (IsActive) return;
                Visibility = Visibility.Collapsed;
                BeginAnimation(OpacityProperty, null);
            };
            BeginAnimation(OpacityProperty, fade);
        }

        private void UpdateProgressAnimation()
        {
            _progressOffset.BeginAnimation(TranslateTransform.XProperty,
                IsVisible && SystemParameters.ClientAreaAnimation
                    ? new DoubleAnimation(-0.52, 0.676, TimeSpan.FromSeconds(1.6))
                    {
                        RepeatBehavior = RepeatBehavior.Forever,
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
                    }
                    : null);
        }
    }
}
