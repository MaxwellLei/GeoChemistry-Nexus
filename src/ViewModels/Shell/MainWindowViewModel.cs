using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Messages;
using GeoChemistryNexus.Models;
using GeoChemistryNexus.Views;
using ScottPlot;
using ScottPlot.Colormaps;
using ScottPlot.Grids;
using ScottPlot.Plottables;
using ScottPlot.TickGenerators;
using ScottPlot.WPF;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace GeoChemistryNexus.ViewModels
{
    public partial class MainWindowViewModel : ObservableObject, IRecipient<MainSidebarCollapseModeChangedMessage>
    {
        //初始化
        public MainWindowViewModel()
        {
            IsSideBarVisible = true;
            LoadMainSidebarCollapseMode();
            WeakReferenceMessenger.Default.Register(this);

            if (IsSideBarInIconMode)
            {
                IsSideBarNavCentered = true;
            }
        }

        [ObservableProperty]
        private string _title = "GeoChemistry Nexus";

        [ObservableProperty]
        private bool _isSideBarVisible;

        [ObservableProperty]
        private bool _isWindowMaximized = false;

        [ObservableProperty]
        private bool _useIconOnlySidebarCollapse;

        [ObservableProperty]
        private int _sidebarCollapseModeTransition;

        /// <summary>
        /// 图标模式收缩动画结束后再为 true，用于窄边栏内居中图标，避免动画过程中布局跳动。
        /// </summary>
        [ObservableProperty]
        private bool _isSideBarNavCentered;

        public bool IsSideBarInIconMode => !IsSideBarVisible && UseIconOnlySidebarCollapse;

        public bool HasVisibleSideBarSurface => IsSideBarVisible || UseIconOnlySidebarCollapse;

        private int _sideBarNavCenteredGeneration;

        private const int SidebarIconCollapseAnimationMs = 280;

        partial void OnIsSideBarVisibleChanged(bool value)
        {
            ShellLayoutState.Instance.IsSideBarVisible = value;
            OnPropertyChanged(nameof(IsSideBarInIconMode));
            OnPropertyChanged(nameof(HasVisibleSideBarSurface));
            UpdateSideBarNavCentered();
        }

        partial void OnUseIconOnlySidebarCollapseChanged(bool value)
        {
            ShellLayoutState.Instance.UseIconOnlySidebarCollapse = value;
            OnPropertyChanged(nameof(IsSideBarInIconMode));
            OnPropertyChanged(nameof(HasVisibleSideBarSurface));
            UpdateSideBarNavCentered();
        }

        private void UpdateSideBarNavCentered()
        {
            var generation = ++_sideBarNavCenteredGeneration;

            if (!IsSideBarInIconMode)
            {
                IsSideBarNavCentered = false;
                return;
            }

            IsSideBarNavCentered = false;
            _ = SetSideBarNavCenteredAfterCollapseAsync(generation);
        }

        private async Task SetSideBarNavCenteredAfterCollapseAsync(int generation)
        {
            await Task.Delay(SidebarIconCollapseAnimationMs);

            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                if (generation != _sideBarNavCenteredGeneration || !IsSideBarInIconMode)
                {
                    return;
                }

                IsSideBarNavCentered = true;
            }, DispatcherPriority.Render);
        }

        private void LoadMainSidebarCollapseMode()
        {
            UseIconOnlySidebarCollapse = Helpers.ConfigHelper.GetConfig(ConfigKeys.MainSidebarCollapseMode) == "1";
        }

        public void Receive(MainSidebarCollapseModeChangedMessage message)
        {
            if (UseIconOnlySidebarCollapse == message.Value)
            {
                return;
            }

            if (!IsSideBarVisible)
            {
                SidebarCollapseModeTransition = UseIconOnlySidebarCollapse ? 1 : 2;
            }

            UseIconOnlySidebarCollapse = message.Value;

            if (SidebarCollapseModeTransition != 0)
            {
                _ = ResetSidebarCollapseModeTransitionAsync();
            }

            UpdateSideBarNavCentered();
        }

        private async Task ResetSidebarCollapseModeTransitionAsync()
        {
            await Task.Delay(320);

            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                SidebarCollapseModeTransition = 0;
            }, DispatcherPriority.Render);
        }

        [RelayCommand]
        private void ToggleSideBar()
        {
            IsSideBarVisible = !IsSideBarVisible;
        }

        /// <summary>
        /// 最小化窗口
        /// </summary>
        /// <param name="window">当前窗体</param>
        [RelayCommand]
        private void MinimizeWindow(Window window)
        {
            if (window != null)
                window.WindowState = WindowState.Minimized;
        }

        /// <summary>
        /// 最大化/还原窗口
        /// </summary>
        /// <param name="window">当前窗体</param>
        [RelayCommand]
        private void MaximizeWindow(Window window)
        {
            if (window == null) return;

            if (window.WindowState == WindowState.Normal)
            {
                // 使用系统原生最大化
                window.WindowState = WindowState.Maximized;
                IsWindowMaximized = true;
            }
            else
            {
                // 还原窗口
                window.WindowState = WindowState.Normal;
                IsWindowMaximized = false;
            }
        }

        /// <summary>
        /// 关闭窗口
        /// </summary>
        /// <param name="window">当前窗体</param>
        [RelayCommand]
        private void CloseWindow(Window window)
        {
            window?.Close();
        }

        /// <summary>
        /// 拖动窗口命令
        /// </summary>
        /// <param name="window">当前窗体</param>
        [RelayCommand]
        private void MoveWindow(Window window)
        {
            // 只有当鼠标左键按下时才触发拖动
            if (System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            {
                // 如果窗口是最大化状态，先还原
                if (window.WindowState == WindowState.Maximized)
                {
                    // 计算鼠标在窗口中的相对位置比例
                    var mouseX = System.Windows.Input.Mouse.GetPosition(window).X;
                    var width = window.ActualWidth;
                    var mouseRatio = width > 0 ? mouseX / width : 0;
                    
                    // 还原窗口
                    window.WindowState = WindowState.Normal;
                    
                    // 计算新的窗口位置，使鼠标保持在标题栏的相对位置
                    var screenPoint = window.PointToScreen(System.Windows.Input.Mouse.GetPosition(window));
                    window.Left = screenPoint.X - (window.ActualWidth * mouseRatio);
                    window.Top = screenPoint.Y - 20; // 减去标题栏高度的一半
                    
                    IsWindowMaximized = false;
                }
                
                window.DragMove();
            }
        }

        /// <summary>
        /// 导航并清除历史记录（防止内存堆积）
        /// </summary>
        private void NavigateToPage(Frame nav, object pageContent)
        {
            if (nav == null || ReferenceEquals(nav.Content, pageContent))
                return;

            nav.Navigate(pageContent);
            // 延后到空闲阶段清理后退栈与回收内存，避免阻塞进场过渡动画帧
            nav.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                while (nav.CanGoBack)
                {
                    nav.RemoveBackEntry();
                }

                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
            }));
        }

        /// <summary>
        /// 导航到主页（仪表盘）
        /// </summary>
        /// <param name="nav">导航</param>
        [RelayCommand]
        private void HomePage(Frame nav)
        {
            NavigateToPage(nav, HomePageView.GetPage());
        }

        /// <summary>
        /// 导航到绘图页
        /// </summary>
        /// <param name="nav">导航</param>
        [RelayCommand]
        private async Task PlotPage(Frame nav)
        {
            var page = MainPlotPage.GetPage();
            NavigateToPage(nav, page);
            await page.CheckUpdatesIfNeededAsync();
        }

        /// <summary>
        /// 切换新温压计计算命令（GTM 页面）
        /// </summary>
        /// <param name="nav">导航</param>
        [RelayCommand]
        private async Task GTMNewPage(Frame nav)
        {
            var page = (GeothermometerPageView)GeothermometerPageView.GetPage();
            NavigateToPage(nav, page);
            await page.CheckUpdatesIfNeededAsync();
        }

        /// <summary>
        /// 切换到标准矿物计算页面（CIPW / Niggli 合并后的容器页）
        /// </summary>
        /// <param name="nav">导航</param>
        [RelayCommand]
        private void MineralNormalizationPage(Frame nav)
        {
            NavigateToPage(nav, GeoChemistryNexus.Views.MineralNormalization.MineralNormalizationPageView.GetEntryPage());
        }

        /// <summary>
        /// 切换CIPW标准矿物计算页面（已弃用，改用 MineralNormalizationPage）
        /// </summary>
        /// <param name="nav">导航</param>
        [RelayCommand]
        private void CipwPage(Frame nav)
        {
            MineralNormalizationPage(nav);
        }

        /// <summary>
        /// 切换Niggli标准分子矿物计算页面（已弃用，改用 MineralNormalizationPage）
        /// </summary>
        /// <param name="nav">导航</param>
        [RelayCommand]
        private void NiggliPage(Frame nav)
        {
            MineralNormalizationPage(nav);
        }

        /// <summary>
        /// 切换地球化学页面（闭合效应校正等）
        /// </summary>
        [RelayCommand]
        private void GeochemistryPage(Frame nav)
        {
            NavigateToPage(nav, GeoChemistryNexus.Views.Geochemistry.GeochemistryPageView.GetPage());
        }

        [RelayCommand]
        private async Task EpmaPage(Frame nav)
        {
            var page = EpmaPageView.GetPage();
            NavigateToPage(nav, page);
            await page.CheckUpdatesIfNeededAsync();
        }



        ///切换设置命令
        [RelayCommand]
        private void SettingPage(Frame nav)
        {
            NavigateToPage(nav, SettingPageView.GetPage());
        }

        /// <summary>
        /// 侧边栏「绘图」项是否处于选中状态（与 RadioButton 双向绑定，供其他窗口请求跳转时同步选中态）
        /// </summary>
        [ObservableProperty]
        private bool _isPlotPageSelected;

        /// <summary>
        /// 其他窗口（如官方发布器）请求打开图解页：同步侧边栏选中状态后导航。
        /// </summary>
        /// <param name="nav">导航</param>
        [RelayCommand]
        private async Task OpenPlotPageByRequest(Frame nav)
        {
            if (nav == null)
                return;

            IsPlotPageSelected = true;
            await PlotPage(nav);
        }

        /// <summary>
        /// 侧边栏「设置」项是否处于选中状态（与 RadioButton 双向绑定，供 Ctrl+, 快捷键同步选中态）
        /// </summary>
        [ObservableProperty]
        private bool _isSettingsPageSelected;

        /// <summary>
        /// 快捷键 Ctrl+, ：从任意模块跳转到设置页，并同步侧边栏选中状态。
        /// 侧边栏选中标记可能和当前页不一致，只有内容已经是设置页时才忽略。
        /// </summary>
        /// <param name="nav">导航</param>
        [RelayCommand]
        private void OpenSettingsByShortcut(Frame nav)
        {
            if (nav == null || (IsSettingsPageSelected && nav.Content is SettingPageView))
                return;

            IsSettingsPageSelected = true;
            SettingPage(nav);
        }


        /// <summary>
        /// 托盘菜单显示主窗体
        /// </summary>
        [RelayCommand]
        private void ShowWindow(Window window)
        {
            if (window == null) return;
            // 显示窗口并将其置于屏幕的最顶层
            window.Show();
            window.WindowState = WindowState.Normal;
            window.Topmost = true;
            window.Activate();

            // 将置顶属性重置为 false，避免扰乱系统 Z-Order 链条
            window.Dispatcher.BeginInvoke(new Action(() => { window.Topmost = false; }));
        }

    }
}
