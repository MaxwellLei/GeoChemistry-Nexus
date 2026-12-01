using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Messages;
using GeoChemistryNexus.Models;
using GeoChemistryNexus.Services;
using Microsoft.Win32;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GeoChemistryNexus.ViewModels
{
    public partial class OfficialTemplatePublisherViewModel
    {
        [RelayCommand]
        private Task ExportSelectedDiagramTemplates(IList? selection) =>
            ExportSelectedTemplates(OfficialTemplateKind.Diagram, selection);

        [RelayCommand]
        private Task ImportSelectedDiagramTemplates(IList? selection) =>
            ImportSelectedTemplates(OfficialTemplateKind.Diagram, selection);

        [RelayCommand]
        private Task ExportSelectedGeothermometerTemplates(IList? selection) =>
            ExportSelectedTemplates(OfficialTemplateKind.Geothermometer, selection);

        [RelayCommand]
        private Task ImportSelectedGeothermometerTemplates(IList? selection) =>
            ImportSelectedTemplates(OfficialTemplateKind.Geothermometer, selection);

        [RelayCommand]
        private Task ExportSelectedEpmaTemplates(IList? selection) =>
            ExportSelectedTemplates(OfficialTemplateKind.Epma, selection);

        [RelayCommand]
        private Task ImportSelectedEpmaTemplates(IList? selection) =>
            ImportSelectedTemplates(OfficialTemplateKind.Epma, selection);

        private async Task ExportSelectedTemplates(OfficialTemplateKind kind, IList? selection)
        {
            if (!EnsureDeveloperMode() || IsBusy)
                return;

            string templateName = GetTemplateTypeName(kind);
            var ids = GetSelectedLocalTemplates(selection, templateName);
            if (ids.Count == 0)
                return;

            var dialog = new OpenFolderDialog { Title = $"选择{templateName}模板导出目录" };
            if ((OwnerWindow != null ? dialog.ShowDialog(OwnerWindow) : dialog.ShowDialog()) != true)
                return;

            IsBusy = true;
            try
            {
                var result = await OfficialTemplateTransferService.ExportAsync(kind, ids, dialog.FolderName);
                ReportTemplateTransfer($"已导出 {result.Completed} 个{templateName}模板。", result.Errors);
            }
            catch (Exception ex)
            {
                Log($"导出{templateName}模板失败：{ex.Message}");
                ShowError(ex.Message);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task ImportSelectedTemplates(OfficialTemplateKind kind, IList? selection)
        {
            if (!EnsureDeveloperMode() || IsBusy)
                return;

            string templateName = GetTemplateTypeName(kind);
            var ids = GetSelectedLocalTemplates(selection, templateName);
            if (ids.Count == 0)
                return;

            string filter = kind switch
            {
                OfficialTemplateKind.Geothermometer => FileDialogFilterHelper.ImportGeothermometerPackages,
                OfficialTemplateKind.Epma => FileDialogFilterHelper.ImportEpmaPackages,
                _ => FileDialogFilterHelper.DiagramPackageFiles
            };
            string[] paths = FileHelper.GetFilePaths(filter, OwnerWindow);
            if (paths.Length == 0)
                return;

            IsBusy = true;
            TemplateTransferResult result;
            try
            {
                bool confirmed = await ShowConfirmAsync(
                    $"将读取 {paths.Length} 个模板包，按模板标识更新选中的官方{templateName}。包内内容将写入原条目。继续吗？",
                    "取消", "导入");
                if (!confirmed)
                    return;

                result = await OfficialTemplateTransferService.ImportAsync(kind, ids, paths);
            }
            catch (Exception ex)
            {
                Log($"导入{templateName}模板失败：{ex.Message}");
                ShowError(ex.Message);
                return;
            }
            finally
            {
                IsBusy = false;
            }

            ReportTemplateTransfer($"已更新 {result.Completed} 个{templateName}模板，{result.Unchanged} 个内容未变。", result.Errors);
            if (result.Completed > 0)
            {
                if (kind == OfficialTemplateKind.Diagram)
                    WeakReferenceMessenger.Default.Send(new DiagramDatabaseResetMessage());
                await RefreshPreview();
            }
        }

        private static string GetTemplateTypeName(OfficialTemplateKind kind) => kind switch
        {
            OfficialTemplateKind.Geothermometer => "温压计",
            OfficialTemplateKind.Epma => " EPMA ",
            _ => "图解"
        };

        private HashSet<Guid> GetSelectedLocalTemplates(IList? selection, string templateName)
        {
            var rows = selection?.OfType<PublishDiffRow>().ToArray() ?? [];
            var ids = rows.Where(row => row.IsTemplateInstalled).Select(row => row.TemplateId).ToHashSet();
            if (ids.Count == 0)
                ShowWarning($"请选择已下载的官方{templateName}模板。");
            else if (ids.Count < rows.Length)
                Log($"本次操作仅处理选中的 {ids.Count} 个已下载模板。");

            return ids;
        }

        private void ReportTemplateTransfer(string summary, IReadOnlyList<string> errors)
        {
            Log(summary);
            if (errors.Count == 0)
            {
                ShowSuccess(summary);
                return;
            }

            foreach (string error in errors)
                Log(error);
            ShowWarning($"{summary} {errors.Count} 个处理失败。{errors[0]}");
        }
    }
}
