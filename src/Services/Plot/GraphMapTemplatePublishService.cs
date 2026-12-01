using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Models;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;

namespace GeoChemistryNexus.Services
{
    public static class GraphMapTemplatePublishService
    {
        private static readonly JsonSerializerOptions PublishJsonOptions =
            JsonHelper.CreateRelaxedIndentedOptions();

        private static readonly JsonSerializerOptions AlternateEmptyUnitsJsonOptions =
            new(GraphMapTemplateService.CreateTemplateJsonOptions())
            {
                TypeInfoResolver = new DefaultJsonTypeInfoResolver
                {
                    Modifiers = { UseAlternateEmptyUnitsValue }
                }
            };

        /// <summary>
        /// 对比线上清单与本地 DB，返回发布预览
        /// </summary>
        public static async Task<PublishPreview> GetPublishPreviewAsync()
        {
            var preview = new PublishPreview();
            var dbService = GraphMapDatabaseService.Instance;
            var localOfficial = dbService.GetSummaries().Where(x => !x.IsCustom).ToList();

            Dictionary<Guid, GraphMapTemplateService.JsonTemplateItem> remoteMap = new();
            try
            {
                string remoteJson = await OfficialContentMirrorClient.GetStringAsync(OfficialContentEndpoints.GraphMapListFileName, bypassCache: true);
                var remoteList = JsonHelper.Deserialize<List<GraphMapTemplateService.JsonTemplateItem>>(remoteJson);
                if (remoteList != null)
                {
                    foreach (var item in remoteList)
                    {
                        if (Guid.TryParse(item.ID, out Guid id))
                            remoteMap[id] = item;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PublishService] Failed to fetch remote list: {ex.Message}");
            }

            var localIds = new HashSet<Guid>();
            await Task.Run(() =>
            {
                foreach (var local in localOfficial)
                {
                    localIds.Add(local.Id);
                    remoteMap.TryGetValue(local.Id, out var remote);
                    var full = dbService.GetTemplate(local.Id);
                    // 已下载的模板按发布口径重算，未下载的占位记录沿用清单哈希。
                    string localHash = full?.Content is { } content
                        ? GetPublishContent(content, remote?.FileHash).Hash
                        : local.FileHash ?? string.Empty;
                    var action = remote == null ? PublishAction.New
                        : string.Equals(localHash, remote.FileHash, StringComparison.OrdinalIgnoreCase)
                            ? PublishAction.Skip
                            : PublishAction.Update;
                    var item = CreatePreviewItem(local, localHash, remote?.FileHash, action);
                    if (full?.Content is { } template)
                    {
                        item.IsTemplateInstalled = true;
                        item.MissingTemplateLanguages = GraphMapTemplateService.GetMissingLanguages(template, full.HelpDocuments);
                    }

                    if (remote == null)
                    {
                        preview.NewItems.Add(item);
                        continue;
                    }

                    item.RemoteNodeList = remote.NodeList;
                    item.PathChanged = HasPathChanged(local.NodeList, remote.NodeList);
                    if (action == PublishAction.Skip)
                        preview.UnchangedItems.Add(item);
                    else
                        preview.UpdatedItems.Add(item);
                }
            });

            foreach (var remote in remoteMap.Values)
            {
                if (!Guid.TryParse(remote.ID, out Guid remoteId) || localIds.Contains(remoteId))
                    continue;

                preview.RemovedItems.Add(new PublishPreviewItem
                {
                    Id = remoteId,
                    GraphMapPath = remote.GraphMapPath,
                    Name = ResolvePathName(remote.NodeList) ?? remote.GraphMapPath,
                    RemoteHash = remote.FileHash,
                    Action = PublishAction.Remove,
                    RemoteNodeList = remote.NodeList
                });
            }

            return preview;
        }

        /// <summary>
        /// 本地与线上的 NodeList 是否一致。逐语言比较，忽略分隔符两侧的空白。
        /// </summary>
        public static bool HasPathChanged(LocalizedString? local, LocalizedString? remote)
        {
            var localPaths = NormalizePaths(local);
            var remotePaths = NormalizePaths(remote);

            if (localPaths.Count != remotePaths.Count)
                return true;

            foreach (var (language, path) in localPaths)
            {
                if (!remotePaths.TryGetValue(language, out string? remotePath)
                    || !string.Equals(path, remotePath, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        private static Dictionary<string, string> NormalizePaths(LocalizedString? nodeList)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (nodeList?.Translations == null)
                return result;

            foreach (var (language, path) in nodeList.Translations)
            {
                string normalized = string.Join(">", TemplateFolderService.SplitPath(path));
                if (!string.IsNullOrEmpty(normalized))
                    result[language] = normalized;
            }

            return result;
        }

        /// <summary>路径的最后一段（模板名），按当前界面语言解析。</summary>
        private static string? ResolvePathName(LocalizedString? nodeList)
        {
            var segments = TemplateFolderService.GetDisplaySegments(nodeList);
            return segments.Length == 0 ? null : segments[^1];
        }

        /// <summary>
        /// 本地尚未下载内容的官方图解（只有目录占位）。发布会以本地已安装的官方图解重建线上清单，
        /// 这些占位项会因此被从清单中撤掉，所以发布前必须先下载（或移除）。
        /// </summary>
        public static List<string> GetNotDownloadedOfficialTemplates()
        {
            return GraphMapDatabaseService.Instance.GetSummaries()
                .Where(x => !x.IsCustom && !x.IsInstalled)
                .Select(x => string.IsNullOrWhiteSpace(x.Name) ? x.GraphMapPath : x.Name!)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// 生成“存在未下载官方图解，禁止发布”的提示文案；没有未下载项时返回 null。
        /// </summary>
        public static string? BuildNotDownloadedPublishBlockMessage()
        {
            var missing = GetNotDownloadedOfficialTemplates();
            if (missing.Count == 0)
                return null;

            string names = string.Join(", ", missing.Take(5)) + (missing.Count > 5 ? ", ..." : string.Empty);
            return string.Format(
                LanguageService.GetString(
                    "official_publisher_diagrams_not_downloaded",
                    "{0} official diagram(s) have not been downloaded, so publishing is blocked: {1}. Download them first."),
                missing.Count,
                names);
        }

        /// <summary>
        /// 增量导出官方模板发布包到指定目录
        /// </summary>
        public static PublishResult ExportToDirectory(string outputDir, PublishOptions? options = null)
        {
            options ??= new PublishOptions();
            if (string.IsNullOrWhiteSpace(outputDir))
                throw new ArgumentException("Output directory is required.", nameof(outputDir));

            // 兜底：界面已在发布前拦截，这里保证命令行发布等其他入口同样不会撤掉未下载的官方图解
            string? notDownloadedMessage = BuildNotDownloadedPublishBlockMessage();
            if (notDownloadedMessage != null)
                throw new InvalidOperationException(notDownloadedMessage);

            if (!Directory.Exists(outputDir))
                Directory.CreateDirectory(outputDir);

            var dbService = GraphMapDatabaseService.Instance;
            var officialSummaries = dbService.GetSummaries().Where(x => !x.IsCustom).ToList();

            var stagedHashes = LoadBaselineHashes(outputDir);
            var baselineHashes = options.RemoteBaselineHashes ?? stagedHashes;
            string templatesDir = Path.Combine(outputDir, OfficialContentEndpoints.TemplatesFolderName);
            if (!Directory.Exists(templatesDir))
                Directory.CreateDirectory(templatesDir);

            var manifestEntries = new List<PublishManifestEntry>();
            int exportedZipCount = 0;
            int skippedZipCount = 0;

            foreach (var summary in officialSummaries)
            {
                var fullTemplate = dbService.GetTemplate(summary.Id);
                if (fullTemplate?.Content == null)
                    continue;

                string zipFileName = $"{summary.GraphMapPath}.zip";
                string zipPath = Path.Combine(templatesDir, zipFileName);
                string cosKey = $"{OfficialContentEndpoints.TemplatesFolderName}/{zipFileName}";

                baselineHashes.TryGetValue(summary.Id, out string? baselineHash);
                var (templateJson, currentHash) = GetPublishContent(fullTemplate.Content, baselineHash);
                bool isNew = string.IsNullOrEmpty(baselineHash);
                bool contentChanged = !string.Equals(currentHash, baselineHash, StringComparison.OrdinalIgnoreCase);
                stagedHashes.TryGetValue(summary.Id, out string? stagedHash);
                bool reuseStagedZip = File.Exists(zipPath)
                    && string.Equals(currentHash, stagedHash, StringComparison.OrdinalIgnoreCase);

                // 只有内容相对服务器真的变了才需要上传；暂存目录里缺包只影响本地完整性，
                // 不该把内容未变的模板重新推上服务器。
                bool needsUpload = options.ForceExportAll || isNew || contentChanged;

                PublishAction action;
                if (isNew)
                    action = PublishAction.New;
                else if (needsUpload)
                    action = PublishAction.Update;
                else
                    action = PublishAction.Skip;

                // 暂存 ZIP 需要与新清单中的哈希一致，是否上传仍由发布基线决定。
                if (needsUpload || !reuseStagedZip)
                {
                    ExportTemplateZip(fullTemplate, zipPath, templateJson);
                    exportedZipCount++;
                }
                else
                {
                    skippedZipCount++;
                }

                manifestEntries.Add(new PublishManifestEntry
                {
                    Id = summary.Id.ToString(),
                    GraphMapPath = summary.GraphMapPath,
                    Name = summary.Name ?? summary.GraphMapPath,
                    FileHash = currentHash,
                    Action = action.ToString().ToLowerInvariant(),
                    CosKey = cosKey,
                    LocalPath = needsUpload ? zipPath : null
                });

                if (fullTemplate.FileHash != currentHash)
                {
                    fullTemplate.FileHash = currentHash;
                    dbService.UpsertTemplate(fullTemplate);
                }
            }

            var exportList = officialSummaries
                .Where(s => manifestEntries.Any(m => m.Id == s.Id.ToString()))
                .Select(s =>
                {
                    var hash = manifestEntries.First(m => m.Id == s.Id.ToString()).FileHash;
                    var templateEntity = dbService.GetTemplate(s.Id);
                    return new GraphMapTemplateService.JsonTemplateItem
                    {
                        ID = s.Id.ToString(),
                        NodeList = s.NodeList,
                        GraphMapPath = s.GraphMapPath,
                        FileHash = hash,
                        Version = ContentVersionHelper.Normalize(
                            templateEntity?.Content?.Version ?? s.Version)
                    };
                })
                .ToList();

            string graphMapListPath = Path.Combine(outputDir, OfficialContentEndpoints.GraphMapListFileName);
            File.WriteAllText(graphMapListPath, JsonSerializer.Serialize(exportList, PublishJsonOptions));

            string listHash = UpdateHelper.ComputeFileMd5(graphMapListPath);

            // 主页链接目录只在本次发布单勾选了“导航链接”时才导出并更新 home_links_hash；
            // 否则保持 server_info 中的 home_links_hash 与服务器一致，
            // 避免图解发布顺带覆盖服务器上的主页链接。
            string homeLinksCatalogPath = string.Empty;
            string homeLinksHash;
            if (options.IncludeHomeLinks)
            {
                homeLinksCatalogPath = ExportHomeLinksCatalog(outputDir);
                homeLinksHash = !string.IsNullOrEmpty(homeLinksCatalogPath) && File.Exists(homeLinksCatalogPath)
                    ? UpdateHelper.ComputeFileMd5(homeLinksCatalogPath)
                    : LoadExistingHomeLinksHash(outputDir);
            }
            else if (!string.IsNullOrEmpty(options.PreserveHomeLinksHash))
            {
                homeLinksHash = options.PreserveHomeLinksHash;
            }
            else
            {
                homeLinksHash = LoadExistingHomeLinksHash(outputDir);
            }

            var serverInfo = UpdateHelper.LoadMergedServerInfo(outputDir);
            serverInfo.ListHash = listHash;
            serverInfo.HomeLinksHash = homeLinksHash;
            if (options.PreserveAnnouncement != null)
                serverInfo.Announcement = options.PreserveAnnouncement;
            if (options.PreserveMinimumSupportedVersion != null)
                serverInfo.MinimumSupportedVersion = options.PreserveMinimumSupportedVersion;
            if (options.PreserveLatestAppVersion != null)
                serverInfo.LatestAppVersion = options.PreserveLatestAppVersion;

            string serverInfoPath = Path.Combine(outputDir, OfficialContentEndpoints.ServerInfoFileName);
            File.WriteAllText(serverInfoPath, JsonSerializer.Serialize(serverInfo, PublishJsonOptions));

            string manifestPath = Path.Combine(outputDir, OfficialContentEndpoints.PublishManifestFileName);
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifestEntries, PublishJsonOptions));

            return new PublishResult
            {
                OutputDirectory = outputDir,
                TotalOfficialCount = officialSummaries.Count,
                ExportedZipCount = exportedZipCount,
                SkippedZipCount = skippedZipCount,
                GraphMapListPath = graphMapListPath,
                HomeLinksCatalogPath = homeLinksCatalogPath,
                HomeLinksHash = homeLinksHash,
                ServerInfoPath = serverInfoPath,
                ManifestPath = manifestPath,
                ListHash = listHash,
                MinimumSupportedVersion = serverInfo.MinimumSupportedVersion ?? string.Empty,
                LatestAppVersion = serverInfo.LatestAppVersion ?? string.Empty,
                ManifestEntries = manifestEntries
            };
        }

        /// <summary>
        /// 发布成功后清除所有官方模板的 PendingPublish 标记，以及已推送的 IsNewTemplate 标记
        /// </summary>
        public static void ClearPendingPublishFlags()
        {
            var dbService = GraphMapDatabaseService.Instance;
            foreach (var summary in dbService.GetSummaries().Where(x => !x.IsCustom && (x.PendingPublish || x.IsNewTemplate)))
            {
                var entity = dbService.GetTemplate(summary.Id);
                if (entity == null) continue;
                entity.PendingPublish = false;
                entity.ForceOutdated = false;
                entity.IsNewTemplate = false;
                dbService.UpsertTemplate(entity);
            }
        }

        private static Dictionary<Guid, string> LoadBaselineHashes(string outputDir)
        {
            var result = new Dictionary<Guid, string>();
            string listPath = Path.Combine(outputDir, OfficialContentEndpoints.GraphMapListFileName);
            if (!File.Exists(listPath))
                return result;

            try
            {
                string json = File.ReadAllText(listPath);
                var items = JsonHelper.Deserialize<List<GraphMapTemplateService.JsonTemplateItem>>(json);
                if (items == null) return result;

                foreach (var item in items)
                {
                    if (Guid.TryParse(item.ID, out Guid id))
                        result[id] = item.FileHash;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PublishService] Failed to load baseline: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// 从服务器拉取已发布的图解清单，作为增量判定的权威基线。
        /// 服务器不可达时返回 null，调用方会回退到暂存目录的快照。
        /// </summary>
        public static async Task<IReadOnlyDictionary<Guid, string>?> FetchRemoteBaselineHashesAsync()
        {
            try
            {
                string remoteJson = await OfficialContentMirrorClient
                    .GetStringAsync(OfficialContentEndpoints.GraphMapListFileName, bypassCache: true)
                    .ConfigureAwait(false);
                var remoteList = JsonHelper.Deserialize<List<GraphMapTemplateService.JsonTemplateItem>>(remoteJson);
                if (remoteList == null)
                    return null;

                var result = new Dictionary<Guid, string>();
                foreach (var item in remoteList)
                {
                    if (Guid.TryParse(item.ID, out Guid id))
                        result[id] = item.FileHash ?? string.Empty;
                }

                return result;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PublishService] Failed to fetch remote baseline: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 从服务器读取当前的主页链接目录哈希。读取失败时返回空串，表示不改动该值。
        /// </summary>
        public static async Task<string> FetchRemoteHomeLinksHashAsync()
        {
            try
            {
                string json = await OfficialContentMirrorClient
                    .GetStringAsync(OfficialContentEndpoints.ServerInfoFileName)
                    .ConfigureAwait(false);
                var info = JsonHelper.Deserialize<ServerInfo>(json);
                return info?.HomeLinksHash ?? string.Empty;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PublishService] Failed to fetch remote home links hash: {ex.Message}");
                return string.Empty;
            }
        }

        private static string ExportHomeLinksCatalog(string outputDir)
        {
            string srcPath = HomeLinksPublishService.ResolveExportCatalogPath();
            if (!File.Exists(srcPath))
                return string.Empty;

            string dstPath = Path.Combine(outputDir, OfficialContentEndpoints.HomeLinksCatalogFileName);
            File.Copy(srcPath, dstPath, true);
            return dstPath;
        }

        private static string LoadExistingHomeLinksHash(string outputDir)
        {
            return UpdateHelper.LoadMergedServerInfo(outputDir).HomeLinksHash ?? string.Empty;
        }

        private static (string Json, string Hash) GetPublishContent(GraphMapTemplate template, string? baselineHash)
        {
            string json = GraphMapTemplateService.SerializeTemplateContent(template);
            string hash = GraphMapTemplateService.ComputeTemplateJsonHash(json);
            if (string.IsNullOrEmpty(baselineHash)
                || string.Equals(hash, baselineHash, StringComparison.OrdinalIgnoreCase)
                || template.Script is not { DataSeriesUnits: null or "" })
                return (json, hash);

            // LiteDB 往返可能把未填写的单位在 null 与空字符串之间转换。仅当整份 JSON 的
            // 哈希匹配时，沿用清单里的表示，保证旧清单以及新补写的 ZIP 仍可相互校验。
            string alternateJson = JsonSerializer.Serialize(template, AlternateEmptyUnitsJsonOptions);
            string alternateHash = GraphMapTemplateService.ComputeTemplateJsonHash(alternateJson);
            return string.Equals(alternateHash, baselineHash, StringComparison.OrdinalIgnoreCase)
                ? (alternateJson, alternateHash)
                : (json, hash);
        }

        private static void UseAlternateEmptyUnitsValue(JsonTypeInfo typeInfo)
        {
            if (typeInfo.Type != typeof(ScriptDefinition))
                return;

            var property = typeInfo.Properties.First(property => property.Name == nameof(ScriptDefinition.DataSeriesUnits));
            property.Get = script => ((ScriptDefinition)script).DataSeriesUnits switch
            {
                null => string.Empty,
                "" => null,
                var units => units
            };
        }

        private static PublishPreviewItem CreatePreviewItem(
            GraphMapTemplateEntity local, string localHash, string? remoteHash, PublishAction action)
        {
            return new PublishPreviewItem
            {
                Id = local.Id,
                GraphMapPath = local.GraphMapPath,
                Name = local.Name ?? local.GraphMapPath,
                LocalHash = localHash,
                RemoteHash = remoteHash ?? string.Empty,
                Action = action,
                LocalNodeList = local.NodeList
            };
        }

        private static void ExportTemplateZip(GraphMapTemplateEntity entity, string zipPath, string templateJson)
        {
            if (File.Exists(zipPath))
                File.Delete(zipPath);

            using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            WriteTemplatePackage(archive, entity, $"{entity.GraphMapPath}.json", templateJson);
        }

        internal static void WriteTemplatePackage(
            ZipArchive archive, GraphMapTemplateEntity entity, string jsonEntryName, string templateJson)
        {
            var jsonEntry = archive.CreateEntry(jsonEntryName);
            using (var entryStream = jsonEntry.Open())
            using (var streamWriter = new StreamWriter(entryStream))
            {
                streamWriter.Write(templateJson);
            }

            using (var thumbStream = GraphMapDatabaseService.Instance.GetThumbnail(entity.Id))
            {
                if (thumbStream != null)
                {
                    try
                    {
                        using var skBitmap = SKBitmap.Decode(thumbStream);
                        if (skBitmap != null)
                        {
                            var thumbEntry = archive.CreateEntry("thumbnail.jpg");
                            using var thumbEntryStream = thumbEntry.Open();
                            using var wStream = new SKManagedWStream(thumbEntryStream);
                            skBitmap.Encode(wStream, SKEncodedImageFormat.Jpeg, 85);
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[PublishService] Thumbnail export error: {ex.Message}");
                    }
                }
            }

            if (entity.HelpDocuments != null)
            {
                foreach (var kvp in entity.HelpDocuments)
                {
                    if (string.IsNullOrWhiteSpace(kvp.Value)) continue;
                    var helpEntry = archive.CreateEntry($"{kvp.Key}.rtf");
                    using var helpEntryStream = helpEntry.Open();
                    using var streamWriter = new StreamWriter(helpEntryStream);
                    streamWriter.Write(kvp.Value);
                }
            }
        }
    }
}
