using System.Windows;

namespace GeoChemistryNexus.Controls
{
    public enum PlotLoadingLayout { Workspace, Library, Canvas, HarkerSettings }

    public partial class PlotLoadingOverlay : LoadingSkeletonOverlay
    {
        public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(
            nameof(Layout), typeof(PlotLoadingLayout), typeof(PlotLoadingOverlay), new PropertyMetadata(PlotLoadingLayout.Workspace));

        public PlotLoadingOverlay() => InitializeComponent();

        public PlotLoadingLayout Layout
        {
            get => (PlotLoadingLayout)GetValue(LayoutProperty);
            set => SetValue(LayoutProperty, value);
        }
    }
}
