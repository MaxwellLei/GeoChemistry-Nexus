using GeoChemistryNexus.ViewModels.Geochemistry;
using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;

namespace GeoChemistryNexus.Views.Geochemistry
{
    /// <summary>“地球化学”页：工具列表与说明文档，双击 / “打开”进入工作台（工作台界面首次进入时才创建）。</summary>
    public partial class GeochemistryPageView : Page
    {
        private static GeochemistryPageView? _instance;
        private readonly GeochemistryPageViewModel _viewModel;
        private ClosureWorkbenchView? _closureView;

        public GeochemistryPageView()
        {
            _viewModel = new GeochemistryPageViewModel();
            DataContext = _viewModel;
            InitializeComponent();
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(GeochemistryPageViewModel.IsWorkbenchOpen) || !_viewModel.IsWorkbenchOpen) return;
            _closureView ??= new ClosureWorkbenchView(_viewModel.Workbench);
            WorkbenchHost.Content = _closureView;
        }

        private void OnToolDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is Button { DataContext: GeochemistryToolItem item })
            {
                _viewModel.OpenWorkbenchCommand.Execute(item);
                e.Handled = true;
            }
        }

        public static Page GetPage() => _instance ??= new GeochemistryPageView();
    }
}
