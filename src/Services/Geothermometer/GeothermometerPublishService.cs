using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GeoChemistryNexus.Services
{
    public static class GeothermometerPublishService
    {
        public static async Task<PublishPreview> GetPublishPreviewAsync()
        {
            GeothermometerService.Initialize();

            var preview = new PublishPreview();
            var localOfficial = GeothermometerService.LoadedEntities
                .Where(e => e.IsOfficial
                    && !string.Equals(e.Status, ContentInstallStatus.NotInstalled, StringComparison.Ordinal))
                .ToList();

            Dictionary<string, PluginIndexEntry> remoteMap = new();
            try
            {
                string remoteJson = await OfficialContentMirrorClient.GetStringAsync(
                    $"{OfficialContentEndpoints.GeothermometerFolderName}/{OfficialContentEndpoints.GeoTListFileName}");
                var remoteList = JsonHelper.Deserialize<PluginIndex>(remoteJson);
                if (remoteList?.Plugins != null)
                {
                    foreach (var entry in remoteList.Plugins)
                        remoteMap[entry.Id] = entry;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GeothermometerPublish] Failed to fetch remote list: {ex.Message}");
            }

            var localIds = new HashSet<string>();
            await Task.Run(() =>
            {
                foreach (var local in localOfficial)
                {
                    localIds.Add(local.PluginId);
                    var full = GeothermometerDatabaseService.Instance.GetEntity(local.Id);
                    string localHash = full != null
                        ? GeothermometerDatabaseService.ComputeEntityHash(full)
                        : local.FileHash ?? string.Empty;
                    remoteMap.TryGetValue(local.PluginId, out var remote);
                    PublishAction action = remote == null ? PublishAction.New
                        : string.Equals(localHash, remote.Hash, StringComparison.OrdinalIgnoreCase)
                            ? PublishAction.Skip : PublishAction.Update;
                    var item = new PublishPreviewItem
                    {
                        Id = local.Id,
                        GraphMapPath = local.PluginId,
                        Name = local.FormulaName ?? local.PluginId,
                        LocalHash = localHash,
                        RemoteHash = remote?.Hash ?? string.Empty,
                        Action = action,
                        IsTemplateInstalled = full is { IsInstalled: true },
                        MissingTemplateLanguages = full is { IsInstalled: true } ? GetMissingLanguages(full) : null
                    };

                    if (action == PublishAction.New)
                        preview.NewItems.Add(item);
                    else if (action == PublishAction.Skip)
                        preview.UnchangedItems.Add(item);
                    else
                        preview.UpdatedItems.Add(item);
                }
            });

            foreach (var remote in remoteMap.Values)
            {
                if (localIds.Contains(remote.Id))
                    continue;

                preview.RemovedItems.Add(new PublishPreviewItem
                {
                    Id = Guid.Empty,
                    GraphMapPath = remote.Id,
                    Name = remote.Id,
                    RemoteHash = remote.Hash,
                    Action = PublishAction.Remove
                });
            }

            return preview;
        }

        /// <param name="stagingRoot">Staging root directory.</param>
        /// <param name="remoteBaselineHashes">
        /// 已发布到服务器的温压计哈希（按 PluginId）。作为增量判定的权威基线；
        /// 为 null 时回退到暂存目录里的 GeoT-List.json 快照。
        /// </param>
        public static GeothermometerPublishResult ExportToDirectory(
            string stagingRoot,
            IReadOnlyDictionary<string, string>? remoteBaselineHashes = null)
        {
            if (string.IsNullOrWhiteSpace(stagingRoot))
                throw new ArgumentException("Staging root directory is required.", nameof(stagingRoot));

            GeothermometerService.Initialize();

            string outputDir = Path.Combine(stagingRoot, OfficialContentEndpoints.GeothermometerFolderName);
            // 增量基线以服务器清单为准：服务器记录的哈希才是“线上已发布”的事实。
            // 暂存目录里的清单只是上次导出的快照，用它当基线会把没变的模板误判成 update。
            var baselineHashes = ResolveBaselineHashes(outputDir, remoteBaselineHashes);

            var (exportedZipCount, total) = GeothermometerService.ExportAllOfficialToDirectory(outputDir);

            var manifestEntries = new List<PublishManifestEntry>();
            var newHashes = LoadBaselineHashes(outputDir);

            foreach (var kvp in newHashes)
            {
                string pluginId = kvp.Key;
                string currentHash = kvp.Value;
                baselineHashes.TryGetValue(pluginId, out string? baselineHash);

                PublishAction action;
                if (string.IsNullOrEmpty(baselineHash))
                    action = PublishAction.New;
                else if (!string.Equals(currentHash, baselineHash, StringComparison.OrdinalIgnoreCase))
                    action = PublishAction.Update;
                else
                    action = PublishAction.Skip;

                string zipFileName = $"{pluginId}.zip";
                string zipPath = Path.Combine(outputDir, zipFileName);
                string cosKey = $"{OfficialContentEndpoints.GeothermometerFolderName}/{zipFileName}";

                var local = GeothermometerService.LoadedEntities.FirstOrDefault(e => e.PluginId == pluginId);

                manifestEntries.Add(new PublishManifestEntry
                {
                    Id = local?.Id.ToString() ?? pluginId,
                    GraphMapPath = pluginId,
                    Name = local?.FormulaName ?? pluginId,
                    FileHash = currentHash,
                    Action = action.ToString().ToLowerInvariant(),
                    CosKey = cosKey,
                    LocalPath = action != PublishAction.Skip && File.Exists(zipPath) ? zipPath : null
                });
            }

            int skippedZipCount = manifestEntries.Count(m =>
                m.Action == PublishAction.Skip.ToString().ToLowerInvariant());

            string listPath = Path.Combine(outputDir, OfficialContentEndpoints.GeoTListFileName);
            string indexPath = Path.Combine(outputDir, OfficialContentEndpoints.GeoTIndexFileName);
            string categoriesPath = Path.Combine(outputDir, OfficialContentEndpoints.GeoTMineralCategoriesFileName);
            string listHash = string.Empty;
            string mineralCategoriesHash = string.Empty;
            if (File.Exists(indexPath))
            {
                try
                {
                    string indexJson = File.ReadAllText(indexPath);
                    var index = JsonHelper.Deserialize<GeoTIndex>(indexJson);
                    listHash = index?.ListHash ?? string.Empty;
                    mineralCategoriesHash = index?.MineralCategoriesHash ?? string.Empty;
                }
                catch { /* ignore */ }
            }

            string manifestPath = Path.Combine(outputDir, OfficialContentEndpoints.GeothermometerPublishManifestFileName);
            File.WriteAllText(manifestPath, JsonHelper.Serialize(manifestEntries));

            return new GeothermometerPublishResult
            {
                OutputDirectory = outputDir,
                TotalOfficialCount = total,
                ExportedZipCount = exportedZipCount,
                SkippedZipCount = skippedZipCount,
                ListPath = listPath,
                IndexPath = indexPath,
                CategoriesPath = File.Exists(categoriesPath) ? categoriesPath : string.Empty,
                ManifestPath = manifestPath,
                ListHash = listHash,
                MineralCategoriesHash = mineralCategoriesHash,
                ManifestEntries = manifestEntries
            };
        }

        /// <summary>
        /// 发布成功后的本地写回：把已发布的官方温压计记为“已发布”（写入服务器哈希、清除待发布标记），
        /// 此后目录同步才能正确判断它是否被服务器下架（与 EPMA 的 MarkPublishedAsync、图解的 ClearPendingPublishFlags 对应）。
        /// </summary>
        public static void ApplyPublishedResult(GeothermometerPublishResult? result)
        {
            if (result?.ManifestEntries == null || result.ManifestEntries.Count == 0)
                return;

            var db = GeothermometerDatabaseService.Instance;
            foreach (var published in result.ManifestEntries)
            {
                if (string.IsNullOrWhiteSpace(published.GraphMapPath) || string.IsNullOrEmpty(published.FileHash))
                    continue;

                var entity = db.GetEntity(GeothermometerDatabaseService.GenerateId(published.GraphMapPath));
                if (entity == null || !entity.IsOfficial || string.IsNullOrEmpty(entity.ScriptContent))
                    continue;

                if (string.Equals(entity.ServerHash, published.FileHash, StringComparison.OrdinalIgnoreCase)
                    && !entity.PendingPublish)
                    continue;

                entity.ServerHash = published.FileHash;
                entity.FileHash = published.FileHash;
                entity.PendingPublish = false;
                if (!ContentInstallStatus.IsRequiresAppUpgrade(entity.Status))
                    entity.Status = ContentInstallStatus.UpToDate;

                db.UpsertEntity(entity);
                GeothermometerService.UpsertLoadedPlugin(entity);
            }
        }

        private static Dictionary<string, string> LoadBaselineHashes(string outputDir)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string listPath = Path.Combine(outputDir, OfficialContentEndpoints.GeoTListFileName);
            if (!File.Exists(listPath)) return result;

            try
            {
                string json = File.ReadAllText(listPath);
                var list = JsonHelper.Deserialize<PluginIndex>(json);
                if (list?.Plugins == null) return result;

                foreach (var entry in list.Plugins)
                    result[entry.Id] = entry.Hash;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GeothermometerPublish] Failed to load baseline: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// 取增量判定的基线：优先用服务器清单（线上已发布的真实哈希），
        /// 服务器不可达时才回退到暂存目录里的 GeoT-List.json 快照。
        /// </summary>
        private static Dictionary<string, string> ResolveBaselineHashes(
            string outputDir,
            IReadOnlyDictionary<string, string>? remoteBaselineHashes)
        {
            if (remoteBaselineHashes != null)
                return new Dictionary<string, string>(remoteBaselineHashes, StringComparer.OrdinalIgnoreCase);

            return LoadBaselineHashes(outputDir);
        }

        /// <summary>
        /// 从服务器拉取已发布的温压计清单，作为增量判定的权威基线。
        /// 服务器不可达时返回 null，调用方会回退到暂存目录的快照。
        /// </summary>
        public static async Task<IReadOnlyDictionary<string, string>?> FetchRemoteBaselineHashesAsync()
        {
            try
            {
                string remoteJson = await OfficialContentMirrorClient.GetStringAsync(
                    $"{OfficialContentEndpoints.GeothermometerFolderName}/{OfficialContentEndpoints.GeoTListFileName}");
                var remoteList = JsonHelper.Deserialize<PluginIndex>(remoteJson);
                if (remoteList?.Plugins == null)
                    return null;

                var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in remoteList.Plugins)
                    result[entry.Id] = entry.Hash;

                return result;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GeothermometerPublish] Failed to fetch remote baseline: {ex.Message}");
                return null;
            }
        }

        internal static IReadOnlyList<string> GetMissingLanguages(GeothermometerEntity template)
        {
            var coverage = new TemplateLanguageCoverage();
            var languages = template.Languages ?? [];
            string defaultLanguage = languages.FirstOrDefault() ?? AppCultureRegistry.DefaultContentLanguage;
            var names = GeoTLocalizationHelper.Compact(template.NameLang, languages);
            names.TryAdd(defaultLanguage, template.Name ?? string.Empty);
            coverage.Check(names, required: true);
            foreach (var group in template.Groups ?? [])
                coverage.Check(group);
            coverage.Check(template.HelpDocuments);
            return coverage.MissingLanguages;
        }
    }
}
