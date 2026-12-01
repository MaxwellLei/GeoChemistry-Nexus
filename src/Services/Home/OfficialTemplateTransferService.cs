using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Models;
using GeoChemistryNexus.Services.Epma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GeoChemistryNexus.Services;

internal static class OfficialTemplateTransferService
{
    public static Task<TemplateTransferResult> ExportAsync(OfficialTemplateKind kind, IReadOnlySet<Guid> ids, string directory)
        => Task.Run(() => kind == OfficialTemplateKind.Diagram
            ? OfficialDiagramTemplateTransferService.Export(ids, directory)
            : ExportCalculationTemplates(kind, ids, directory));

    public static Task<TemplateTransferResult> ImportAsync(OfficialTemplateKind kind, IReadOnlySet<Guid> ids, IEnumerable<string> paths)
        => kind == OfficialTemplateKind.Diagram
            ? Task.Run(() => OfficialDiagramTemplateTransferService.Import(ids, paths))
            : ImportCalculationTemplatesAsync(kind, ids, paths);

    private static TemplateTransferResult ExportCalculationTemplates(OfficialTemplateKind kind, IReadOnlySet<Guid> ids, string directory)
    {
        int exported = 0;
        var errors = new List<string>();
        foreach (Guid id in ids)
        {
            string name = id.ToString();
            try
            {
                if (kind == OfficialTemplateKind.Geothermometer)
                {
                    var entity = GeothermometerDatabaseService.Instance.GetEntity(id);
                    if (entity is not { IsOfficial: true, IsInstalled: true })
                        throw new InvalidDataException("找不到已下载的官方温压计模板。");

                    name = entity.PluginId;
                    WriteExport(directory, name, id, TemplatePackageFileExtensions.GeothermometerPrimary,
                        path => GeothermometerService.ExportToZip(entity.Id, path));
                }
                else
                {
                    var entity = EpmaCompositionRoot.Templates.Database.GetEntity(id);
                    if (entity is not { IsOfficial: true, HasPackage: true })
                        throw new InvalidDataException("找不到已下载的官方 EPMA 模板。");

                    name = entity.PackageId;
                    WriteExport(directory, name, id, TemplatePackageFileExtensions.EpmaPrimary,
                        path => File.WriteAllBytes(path, entity.PackageBytes));
                }
                exported++;
            }
            catch (Exception ex)
            {
                errors.Add($"{name}：{ex.Message}");
            }
        }
        return new TemplateTransferResult(exported, 0, errors);
    }

    private static void WriteExport(string directory, string name, Guid id, string suffix, Action<string> write)
    {
        string safeName = string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim();
        if (safeName.Length > 80)
            safeName = safeName[..80];
        string destination = Path.Combine(directory, $"模板-{safeName}--{id:N}{suffix}");
        string temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        if (File.Exists(destination))
            throw new IOException("目标目录已有同名模板包。");

        try
        {
            write(temporaryPath);
            File.Move(temporaryPath, destination);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static async Task<TemplateTransferResult> ImportCalculationTemplatesAsync(
        OfficialTemplateKind kind, IReadOnlySet<Guid> selectedIds, IEnumerable<string> paths)
    {
        int updated = 0;
        int unchanged = 0;
        var errors = new List<string>();
        var importedIds = new HashSet<Guid>();
        foreach (string path in paths)
        {
            try
            {
                bool changed = kind == OfficialTemplateKind.Geothermometer
                    ? await Task.Run(() => ImportGeothermometer(path)).ConfigureAwait(false)
                    : await ImportEpmaAsync(path).ConfigureAwait(false);
                if (changed)
                    updated++;
                else
                    unchanged++;
            }
            catch (GeothermometerImportException ex)
            {
                string message = ex.Reason == GeothermometerImportFailureReason.VersionIncompatible
                    ? "模板版本高于软件支持的版本。" : "模板包损坏或缺少有效的元数据和脚本。";
                errors.Add($"{Path.GetFileName(path)}：{message}");
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(path)}：{ex.Message}");
            }
        }
        return new TemplateTransferResult(updated, unchanged, errors);

        bool ImportGeothermometer(string path)
        {
            if (!TemplatePackageFileExtensions.IsGeothermometerPackagePath(path))
                throw new InvalidDataException("请选择温压计模板包。");
            var imported = GeothermometerService.ImportFromZip(path, persist: false, keepPluginIdentity: true);
            EnsureSelected(imported.Id);
            bool changed = GeothermometerService.UpdateSelectedOfficialTemplate(imported);
            importedIds.Add(imported.Id);
            return changed;
        }

        async Task<bool> ImportEpmaAsync(string path)
        {
            if (!TemplatePackageFileExtensions.IsEpmaPackagePath(path))
                throw new InvalidDataException("请选择 EPMA 模板包。");
            var package = await Task.Run(() => EpmaScriptPackage.Read(path)).ConfigureAwait(false);
            Guid id = EpmaTemplateDatabaseService.GenerateId(package.Manifest.PackageId, isOfficial: true);
            EnsureSelected(id);

            var catalog = EpmaCompositionRoot.Templates;
            var original = await Task.Run(() =>
            {
                var existing = catalog.Database.GetSummary(id);
                if (existing is not { IsOfficial: true, IsInstalled: true })
                    throw new InvalidDataException("找不到已下载的官方 EPMA 模板。");
                return catalog.LoadInstalled(existing);
            }).ConfigureAwait(false);
            bool changed = !original.Package.HasSameContents(package);
            if (changed)
                await catalog.UpdateAsync(original, package, allowOfficial: true).ConfigureAwait(false);
            importedIds.Add(id);
            return changed;
        }

        void EnsureSelected(Guid id)
        {
            if (!selectedIds.Contains(id))
                throw new InvalidDataException("该模板包对应的官方模板未选中。");
            if (importedIds.Contains(id))
                throw new InvalidDataException("本批次已处理过此模板。");
        }
    }
}
