using System.Windows;
using System.Windows.Controls;
using GeoChemistryNexus.Helpers;

namespace GeoChemistryNexus.Controls
{
    /// <summary>
    /// 数据表格工具栏的共用控件：插入行（上/下）、删除行、三个点菜单（导出 CSV / 清空数据）。
    /// 所有操作由 <see cref="Actions"/> 提供，本控件不含业务逻辑。
    /// 用法：<c>&lt;ctrl:ReoGridDataToolbar Actions="{Binding DataActions}"/&gt;</c>，放在 <c>ReoGridTableHost.ToolbarActions</c> 中。
    /// </summary>
    public partial class ReoGridDataToolbar : UserControl
    {
        public static readonly DependencyProperty ActionsProperty =
            DependencyProperty.Register(nameof(Actions), typeof(ReoGridDataActions), typeof(ReoGridDataToolbar));

        public ReoGridDataActions? Actions
        {
            get => (ReoGridDataActions?)GetValue(ActionsProperty);
            set => SetValue(ActionsProperty, value);
        }

        public ReoGridDataToolbar()
        {
            InitializeComponent();
        }
    }
}
