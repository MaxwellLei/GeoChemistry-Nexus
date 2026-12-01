using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace GeoChemistryNexus.Services
{
    internal static class OfficialDiagramTemplateTransferService
    {
        private const string IdentityEntryName = "template-id.txt";
        private const string TemplateEntryName = "template.json";

        private static readonly JsonSerializerOptions ExportJsonOptions =
            new(GraphMapTemplateService.CreateTemplateJsonOptions()) { WriteIndented = true };

        public static TemplateTransferResult Export(IReadOnlyCollection<Guid> templateIds, string directory)
        {
            var errors = new List<string>();
            int exported = 0;
            foreach (Guid id in templateIds)
            {
                string name = id.ToString();
                try
                {
                    var entity = GraphMapDatabaseService.Instance.GetTemplate(id);
                    if (entity is not { IsCustom: false, Content: { } template })
                        throw new InvalidDataException("找不到已下载的官方模板。");

                    if (!string.IsNullOrWhiteSpace(entity.Name))
                        name = entity.Name;
                    string safeName = string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim();
                    if (safeName.Length > 64)
                        safeName = safeName[..64];
                    string destination = Path.Combine(directory, $"图解-{safeName}--{id:N}{TemplatePackageFileExtensions.DiagramPrimary}");
                    if (File.Exists(destination))
                        throw new IOException("目标目录已有同名模板包。");

                    string temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
                    try
                    {
                        using (var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Create))
                        {
                            string json = JsonSerializer.Serialize(template, ExportJsonOptions);
                            GraphMapTemplatePublishService.WriteTemplatePackage(archive, entity, TemplateEntryName, json);
                            using var writer = new StreamWriter(archive.CreateEntry(IdentityEntryName).Open());
                            writer.Write(id.ToString("D"));
                        }

                        File.Move(temporaryPath, destination);
                        exported++;
                    }
                    finally
                    {
                        File.Delete(temporaryPath);
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"{name}：{ex.Message}");
                }
            }

            return new TemplateTransferResult(exported, 0, errors);
        }

        public static TemplateTransferResult Import(IReadOnlySet<Guid> selectedIds, IEnumerable<string> paths)
        {
            var errors = new List<string>();
            var importedIds = new HashSet<Guid>();
            int updated = 0;
            int unchanged = 0;
            foreach (string path in paths)
            {
                try
                {
                    if (!TemplatePackageFileExtensions.IsDiagramPackagePath(path))
                        throw new InvalidDataException("请选择官方发布器导出的图解模板包。");

                    using var archive = ZipFile.OpenRead(path);
                    var identityEntry = archive.GetEntry(IdentityEntryName);
                    if (identityEntry == null || !Guid.TryParse(ReadText(identityEntry), out Guid id))
                        throw new InvalidDataException($"缺少有效的 {IdentityEntryName}，请使用官方发布器导出的模板包。");
                    if (!selectedIds.Contains(id))
                        throw new InvalidDataException("该模板包对应的图解未选中。");
                    if (importedIds.Contains(id))
                        throw new InvalidDataException("本批次已处理过此图解。");

                    if (ImportTemplate(id, archive))
                        updated++;
                    else
                        unchanged++;

                    importedIds.Add(id);
                }
                catch (Exception ex)
                {
                    errors.Add($"{Path.GetFileName(path)}：{ex.Message}");
                }
            }

            return new TemplateTransferResult(updated, unchanged, errors);
        }

        private static bool ImportTemplate(Guid id, ZipArchive archive)
        {
            var jsonEntry = archive.GetEntry(TemplateEntryName);
            if (jsonEntry == null || !GraphMapTemplateService.TryParseDiagramTemplate(ReadText(jsonEntry), out var template))
                throw new InvalidDataException($"缺少有效的 {TemplateEntryName}。");
            if (!GraphMapTemplateService.IsVersionCompatible(template))
                throw new InvalidDataException("模板版本高于软件支持的版本。");

            var db = GraphMapDatabaseService.Instance;
            var entity = db.GetTemplate(id);
            if (entity is not { IsCustom: false, Content: { } current })
                throw new InvalidDataException("找不到已下载的官方模板。");

            entity.HelpDocuments ??= new Dictionary<string, string>();
            var helpDocuments = new Dictionary<string, string>(entity.HelpDocuments, StringComparer.OrdinalIgnoreCase);
            bool helpChanged = false;
            foreach (var entry in archive.Entries)
            {
                if (entry.FullName != entry.Name || !entry.Name.EndsWith(".rtf", StringComparison.OrdinalIgnoreCase))
                    continue;

                string language = Path.GetFileNameWithoutExtension(entry.Name);
                string rtf = ReadText(entry).Trim();
                if (string.IsNullOrWhiteSpace(language) || string.IsNullOrWhiteSpace(rtf))
                    continue;

                if (!helpDocuments.TryGetValue(language, out string? existing) || existing != rtf)
                {
                    helpDocuments[language] = rtf;
                    helpChanged = true;
                }
            }

            bool incomingVersionIsNewer = ContentVersionHelper.Compare(template.Version, current.Version) > 0;
            if (!incomingVersionIsNewer)
                template.Version = current.Version;

            // LiteDB 会改变空字符串等值的表示。按实际入库后的内容比对，避免回导时重复增加版本号。
            var storedContent = GraphMapDatabaseService.NormalizeContentForStorage(template);
            if (!helpChanged)
            {
                string currentJson = GraphMapTemplateService.SerializeTemplateContent(current);
                if (GraphMapTemplateService.SerializeTemplateContent(template) == currentJson ||
                    GraphMapTemplateService.SerializeTemplateContent(storedContent) == currentJson)
                    return false;
            }

            // 发布清单以 JSON 哈希为准。帮助文档单独修改时也需要一个新的内容修订号。
            if (!incomingVersionIsNewer)
                template.Version = ContentVersionHelper.IncrementPatch(current.Version);
            storedContent.Version = template.Version;

            if (GraphMapTemplatePublishService.HasPathChanged(storedContent.NodeList, current.NodeList))
                entity.NodeList = template.NodeList ?? new LocalizedString();

            entity.Content = template;
            entity.TemplateType = template.TemplateType;
            entity.Version = template.Version;
            entity.FileHash = GraphMapTemplateService.ComputeTemplateContentHash(storedContent);
            entity.HelpDocuments = helpDocuments;
            entity.LastModified = DateTime.Now;
            entity.PendingPublish = true;
            entity.ForceOutdated = true;

            if (!db.UpdateExistingTemplate(entity))
                throw new InvalidDataException("图解已从本地移除，请刷新预览。");

            return true;
        }

        private static string ReadText(ZipArchiveEntry entry)
        {
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        }
    }
}
