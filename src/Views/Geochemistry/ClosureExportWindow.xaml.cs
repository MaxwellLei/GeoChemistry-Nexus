using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.ViewModels.Geochemistry;
using Microsoft.Win32;
using System.Windows;

namespace GeoChemistryNexus.Views.Geochemistry
{
    /// <summary>
    /// 结果导出窗口：选择要导出的内容、保存位置和文件名前缀。
    /// 业务逻辑全部在 <see cref="ClosureExportViewModel"/> 中，这里只负责窗口外壳和文件夹选择对话框。
    /// </summary>
    public partial class ClosureExportWindow : Window
    {
        private readonly ClosureExportViewModel _viewModel;

        public ClosureExportWindow(ClosureWorkbenchViewModel workbench)
        {
            _viewModel = new ClosureExportViewModel(workbench);
            DataContext = _viewModel;
            InitializeComponent();
            NativeWindowShadowHelper.Attach(this);
            UiScaleHelper.Attach(this);
            ChildWindowPlacementHelper.Attach(this);

            _viewModel.BrowseFolder = initial =>
            {
                var dialog = new OpenFolderDialog { InitialDirectory = initial };
                return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
            };
            _viewModel.CloseRequested += Close;
            Closed += (_, _) => _viewModel.CloseRequested -= Close;
        }
    }
}
