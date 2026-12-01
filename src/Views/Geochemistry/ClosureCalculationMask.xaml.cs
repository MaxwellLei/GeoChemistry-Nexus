using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace GeoChemistryNexus.Views.Geochemistry
{
    public partial class ClosureCalculationMask : UserControl
    {
        public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
            nameof(IsActive), typeof(bool), typeof(ClosureCalculationMask),
            new PropertyMetadata(false, (target, args) => ((ClosureCalculationMask)target).UpdateVisibility((bool)args.NewValue)));

        private readonly TranslateTransform _trackOffset = new();

        public ClosureCalculationMask()
        {
            InitializeComponent();
            ProgressTrack.Fill.RelativeTransform = _trackOffset;
            IsVisibleChanged += (_, _) => UpdateTrackAnimation();
        }

        public bool IsActive
        {
            get => (bool)GetValue(IsActiveProperty);
            set => SetValue(IsActiveProperty, value);
        }

        private void UpdateVisibility(bool active)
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

        private void UpdateTrackAnimation()
        {
            if (!IsVisible || !SystemParameters.ClientAreaAnimation)
            {
                _trackOffset.BeginAnimation(TranslateTransform.XProperty, null);
                return;
            }

            var sweep = new DoubleAnimation(-0.52, 0.676, TimeSpan.FromSeconds(1.6))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
            };
            _trackOffset.BeginAnimation(TranslateTransform.XProperty, sweep);
        }
    }
}
