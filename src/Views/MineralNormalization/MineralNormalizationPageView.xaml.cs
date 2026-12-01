using GeoChemistryNexus.Views;
using GeoChemistryNexus.ViewModels.MineralNormalization;
using System.Windows.Controls;

namespace GeoChemistryNexus.Views.MineralNormalization
{
    public partial class MineralNormalizationPageView : Page
    {
        private static MineralNormalizationPageView? _instance;

        public MineralNormalizationPageView()
        {
            InitializeComponent();
            var vm = new MineralNormalizationPageViewModel();
            DataContext = vm;

            // 订阅进入计算请求事件
            vm.EnterCalculationRequested += OnEnterCalculationRequested;
        }

        /// <summary>
        /// 获取页面单例，遵循项目的单例模式（见 CipwPageView、NiggliPageView、GeochemistryPageView）
        /// </summary>
        public static MineralNormalizationPageView GetPage()
        {
            _instance ??= new MineralNormalizationPageView();
            return _instance;
        }

        /// <summary>
        /// 当前处于计算界面（CIPW / Niggli）中的页面；为空表示停留在选择列表。
        /// 与 EPMA 模块一致：切换模块再回来时恢复到离开时的计算界面，而不是初始列表。
        /// </summary>
        private static Page? _activeCalculationPage;

        /// <summary>侧边栏入口使用：有正在进行的计算界面则返回该界面，否则返回选择列表。</summary>
        public static Page GetEntryPage() => _activeCalculationPage ?? GetPage();

        /// <summary>从计算界面点击“返回”时调用，清除记录，下次进入回到选择列表。</summary>
        public static void ClearActiveCalculation() => _activeCalculationPage = null;

        /// <summary>
        /// 进入计算请求：导航到对应的计算页面
        /// </summary>
        private void OnEnterCalculationRequested(MineralNormalizationType type)
        {
            // 向上查找 Frame 元素
            var navFrame = NavigationService;
            if (navFrame == null) return;

            Page target = type switch
            {
                MineralNormalizationType.Niggli => NiggliPageView.GetPage(),
                _ => CipwPageView.GetPage(),
            };

            _activeCalculationPage = target;
            navFrame.Navigate(target);
        }
    }
}
