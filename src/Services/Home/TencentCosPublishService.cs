using COSXML;
using COSXML.Auth;
using COSXML.Model;
using COSXML.Model.Object;
using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
namespace GeoChemistryNexus.Services
{
    public static class TencentCosPublishService
    {
        private const string ProbeKey = ".publish_probe";

        private sealed class UploadProgressTracker
        {
            private readonly IProgress<(int current, int total)>? _progress;

            public int Total { get; }
            public int Current { get; private set; }

            public UploadProgressTracker(IProgress<(int current, int total)>? progress, int total)
            {
                _progress = progress;
                Total = total;
            }

            public void Advance()
            {
                Current++;
                _progress?.Report((Current, Total));
            }
        }

        public static async Task<CosUploadResult> UploadPublishResultAsync(
            string outputDir,
            PublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log = null)
        {
            return await UploadPublishResultCoreAsync(outputDir, publishResult, settings, log, null);
        }

        private static async Task<CosUploadResult> UploadPublishResultCoreAsync(
            string outputDir,
            PublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log,
            UploadProgressTracker? uploadTracker)
        {
            if (settings == null || !settings.IsConfigured)
                throw new InvalidOperationException("COS publish settings are not configured.");

            string secretKey = CosPublishSettingsService.UnprotectSecretKey(settings);
            if (string.IsNullOrEmpty(secretKey))
                throw new InvalidOperationException("Failed to decrypt COS SecretKey.");

            var cosXml = CreateCosClient(settings, secretKey);
            var uploadedKeys = new List<string>();

            void Log(string message)
            {
                log?.Report(message);
            }

            var manifestFiles = new[]
            {
                (Local: publishResult.GraphMapListPath, Key: OfficialContentEndpoints.GraphMapListFileName),
                (Local: publishResult.HomeLinksCatalogPath, Key: OfficialContentEndpoints.HomeLinksCatalogFileName),
                (Local: publishResult.ServerInfoPath, Key: OfficialContentEndpoints.ServerInfoFileName)
            };

            foreach (var file in manifestFiles)
            {
                if (string.IsNullOrEmpty(file.Local) || !File.Exists(file.Local))
                    continue;

                await UploadFileAsync(cosXml, settings.Bucket, file.Key, file.Local);
                uploadedKeys.Add(file.Key);
                uploadTracker?.Advance();
                Log($"Uploaded: {file.Key}");
            }

            foreach (var entry in publishResult.ManifestEntries)
            {
                if (entry.Action == PublishAction.Skip.ToString().ToLowerInvariant())
                    continue;

                if (string.IsNullOrEmpty(entry.LocalPath) || !File.Exists(entry.LocalPath))
                    continue;

                await UploadFileAsync(cosXml, settings.Bucket, entry.CosKey, entry.LocalPath);
                uploadedKeys.Add(entry.CosKey);
                uploadTracker?.Advance();
                Log($"Uploaded: {entry.CosKey}");
            }

            bool verified = await VerifyServerInfoAsync(
                settings,
                publishResult.ListHash,
                publishResult.HomeLinksHash,
                publishResult.MinimumSupportedVersion,
                publishResult.LatestAppVersion);
            Log(verified
                ? "server_info.json verification passed."
                : "Warning: server_info.json verification failed or CDN not yet refreshed.");

            return new CosUploadResult
            {
                Success = true,
                UploadedFileCount = uploadedKeys.Count,
                ServerInfoVerified = verified,
                Message = verified ? "Publish completed successfully." : "Publish completed with verification warning.",
                UploadedKeys = uploadedKeys
            };
        }

        public static async Task<CosUploadResult> UploadHomeLinksPublishResultAsync(
            HomeLinksPublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log = null)
        {
            return await UploadHomeLinksPublishResultCoreAsync(publishResult, settings, log, null);
        }

        private static async Task<CosUploadResult> UploadHomeLinksPublishResultCoreAsync(
            HomeLinksPublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log,
            UploadProgressTracker? uploadTracker)
        {
            if (settings == null || !settings.IsConfigured)
                throw new InvalidOperationException("COS publish settings are not configured.");

            string secretKey = CosPublishSettingsService.UnprotectSecretKey(settings);
            if (string.IsNullOrEmpty(secretKey))
                throw new InvalidOperationException("Failed to decrypt COS SecretKey.");

            var cosXml = CreateCosClient(settings, secretKey);
            var uploadedKeys = new List<string>();

            void Log(string message) => log?.Report(message);

            var manifestFiles = new[]
            {
                (Local: publishResult.HomeLinksCatalogPath, Key: OfficialContentEndpoints.HomeLinksCatalogFileName),
                (Local: publishResult.ServerInfoPath, Key: OfficialContentEndpoints.ServerInfoFileName)
            };

            foreach (var file in manifestFiles)
            {
                if (string.IsNullOrEmpty(file.Local) || !File.Exists(file.Local))
                    continue;

                await UploadFileAsync(cosXml, settings.Bucket, file.Key, file.Local);
                uploadedKeys.Add(file.Key);
                uploadTracker?.Advance();
                Log($"Uploaded: {file.Key}");
            }

            bool verified = await VerifyHomeLinksHashAsync(
                settings,
                publishResult.HomeLinksHash,
                publishResult.Announcement,
                publishResult.MinimumSupportedVersion,
                publishResult.LatestAppVersion);
            Log(verified
                ? "server_info.json home_links_hash verification passed."
                : "Warning: home_links_hash verification failed or CDN not yet refreshed.");

            return new CosUploadResult
            {
                Success = true,
                UploadedFileCount = uploadedKeys.Count,
                ServerInfoVerified = verified,
                Message = verified ? "Home links publish completed successfully." : "Home links publish completed with verification warning.",
                UploadedKeys = uploadedKeys
            };
        }

        public static async Task<CosUploadResult> UploadGeothermometerPublishResultAsync(
            GeothermometerPublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log = null)
        {
            return await UploadGeothermometerPublishResultCoreAsync(publishResult, settings, log, null);
        }

        private static async Task<CosUploadResult> UploadGeothermometerPublishResultCoreAsync(
            GeothermometerPublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log,
            UploadProgressTracker? uploadTracker)
        {
            if (settings == null || !settings.IsConfigured)
                throw new InvalidOperationException("COS publish settings are not configured.");

            string secretKey = CosPublishSettingsService.UnprotectSecretKey(settings);
            if (string.IsNullOrEmpty(secretKey))
                throw new InvalidOperationException("Failed to decrypt COS SecretKey.");

            var cosXml = CreateCosClient(settings, secretKey);
            var uploadedKeys = new List<string>();

            void Log(string message) => log?.Report(message);

            var manifestFiles = new[]
            {
                (Local: publishResult.ListPath, Key: $"{OfficialContentEndpoints.GeothermometerFolderName}/{OfficialContentEndpoints.GeoTListFileName}"),
                (Local: publishResult.IndexPath, Key: $"{OfficialContentEndpoints.GeothermometerFolderName}/{OfficialContentEndpoints.GeoTIndexFileName}"),
                (Local: publishResult.CategoriesPath, Key: $"{OfficialContentEndpoints.GeothermometerFolderName}/{OfficialContentEndpoints.GeoTMineralCategoriesFileName}")
            };

            foreach (var file in manifestFiles)
            {
                if (string.IsNullOrEmpty(file.Local) || !File.Exists(file.Local))
                    continue;

                await UploadFileAsync(cosXml, settings.Bucket, file.Key, file.Local);
                uploadedKeys.Add(file.Key);
                uploadTracker?.Advance();
                Log($"Uploaded: {file.Key}");
            }

            foreach (var entry in publishResult.ManifestEntries)
            {
                if (entry.Action == PublishAction.Skip.ToString().ToLowerInvariant())
                    continue;

                if (string.IsNullOrEmpty(entry.LocalPath) || !File.Exists(entry.LocalPath))
                    continue;

                await UploadFileAsync(cosXml, settings.Bucket, entry.CosKey, entry.LocalPath);
                uploadedKeys.Add(entry.CosKey);
                uploadTracker?.Advance();
                Log($"Uploaded: {entry.CosKey}");
            }

            bool verified = await VerifyGeoTIndexAsync(settings, publishResult.ListHash, publishResult.MineralCategoriesHash);
            Log(verified
                ? "GeoT-index.json verification passed."
                : "Warning: GeoT-index.json verification failed or CDN not yet refreshed.");

            return new CosUploadResult
            {
                Success = true,
                UploadedFileCount = uploadedKeys.Count,
                ServerInfoVerified = verified,
                Message = verified ? "Geothermometer publish completed successfully." : "Geothermometer publish completed with verification warning.",
                UploadedKeys = uploadedKeys
            };
        }

        public static async Task<CosUploadResult> UploadEpmaPublishResultAsync(
            EpmaPublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log = null)
        {
            return await UploadEpmaPublishResultCoreAsync(publishResult, settings, log, null);
        }

        /// <summary>
        /// Uploads changed packages first, then EPMA-List.json, and EPMA-index.json last:
        /// clients only trust the index hash, so they never see a catalog that points to missing packages.
        /// </summary>
        private static async Task<CosUploadResult> UploadEpmaPublishResultCoreAsync(
            EpmaPublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log,
            UploadProgressTracker? uploadTracker)
        {
            if (settings == null || !settings.IsConfigured)
                throw new InvalidOperationException("COS publish settings are not configured.");

            string secretKey = CosPublishSettingsService.UnprotectSecretKey(settings);
            if (string.IsNullOrEmpty(secretKey))
                throw new InvalidOperationException("Failed to decrypt COS SecretKey.");

            var cosXml = CreateCosClient(settings, secretKey);
            var uploadedKeys = new List<string>();

            void Log(string message) => log?.Report(message);

            foreach (var entry in publishResult.ManifestEntries)
            {
                if (entry.Action == PublishAction.Skip.ToString().ToLowerInvariant())
                    continue;

                if (string.IsNullOrEmpty(entry.LocalPath) || !File.Exists(entry.LocalPath))
                    continue;

                await UploadFileAsync(cosXml, settings.Bucket, entry.CosKey, entry.LocalPath);
                uploadedKeys.Add(entry.CosKey);
                uploadTracker?.Advance();
                Log($"Uploaded: {entry.CosKey}");
            }

            var catalogFiles = new[]
            {
                (Local: publishResult.ListPath, Key: $"{OfficialContentEndpoints.EpmaFolderName}/{OfficialContentEndpoints.EpmaListFileName}"),
                (Local: publishResult.IndexPath, Key: $"{OfficialContentEndpoints.EpmaFolderName}/{OfficialContentEndpoints.EpmaIndexFileName}")
            };

            foreach (var file in catalogFiles)
            {
                if (string.IsNullOrEmpty(file.Local) || !File.Exists(file.Local))
                    continue;

                await UploadFileAsync(cosXml, settings.Bucket, file.Key, file.Local);
                uploadedKeys.Add(file.Key);
                uploadTracker?.Advance();
                Log($"Uploaded: {file.Key}");
            }

            bool verified = await VerifyEpmaIndexAsync(settings, publishResult.ListHash);
            Log(verified
                ? "EPMA-index.json verification passed."
                : "Warning: EPMA-index.json verification failed or CDN not yet refreshed.");

            return new CosUploadResult
            {
                Success = true,
                UploadedFileCount = uploadedKeys.Count,
                ServerInfoVerified = verified,
                Message = verified ? "EPMA publish completed successfully." : "EPMA publish completed with verification warning.",
                UploadedKeys = uploadedKeys
            };
        }

        public static async Task<CosUploadResult> UploadAnnouncementPublishResultAsync(
            AnnouncementPublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log = null)
        {
            return await UploadAnnouncementPublishResultCoreAsync(publishResult, settings, log, null);
        }

        private static async Task<CosUploadResult> UploadAnnouncementPublishResultCoreAsync(
            AnnouncementPublishResult publishResult,
            CosPublishTarget settings,
            IProgress<string>? log,
            UploadProgressTracker? uploadTracker)
        {
            if (settings == null || !settings.IsConfigured)
                throw new InvalidOperationException("COS publish settings are not configured.");

            string secretKey = CosPublishSettingsService.UnprotectSecretKey(settings);
            if (string.IsNullOrEmpty(secretKey))
                throw new InvalidOperationException("Failed to decrypt COS SecretKey.");

            var cosXml = CreateCosClient(settings, secretKey);
            var uploadedKeys = new List<string>();

            void Log(string message) => log?.Report(message);

            if (string.IsNullOrEmpty(publishResult?.ServerInfoPath) || !File.Exists(publishResult.ServerInfoPath))
                throw new InvalidOperationException("server_info.json was not generated.");

            // 多语言公告目录先于 server_info 上传，避免客户端读到新 hash 却拉不到新文件
            if (!string.IsNullOrEmpty(publishResult.AnnouncementsCatalogPath) && File.Exists(publishResult.AnnouncementsCatalogPath))
            {
                await UploadFileAsync(cosXml, settings.Bucket, OfficialContentEndpoints.AnnouncementsFileName, publishResult.AnnouncementsCatalogPath);
                uploadedKeys.Add(OfficialContentEndpoints.AnnouncementsFileName);
                uploadTracker?.Advance();
                Log($"Uploaded: {OfficialContentEndpoints.AnnouncementsFileName}");
            }

            await UploadFileAsync(cosXml, settings.Bucket, OfficialContentEndpoints.ServerInfoFileName, publishResult.ServerInfoPath);
            uploadedKeys.Add(OfficialContentEndpoints.ServerInfoFileName);
            uploadTracker?.Advance();
            Log($"Uploaded: {OfficialContentEndpoints.ServerInfoFileName}");

            bool verified = await VerifyAnnouncementAsync(
                settings,
                publishResult.Announcement,
                publishResult.MinimumSupportedVersion,
                publishResult.LatestAppVersion,
                publishResult.AnnouncementsHash);
            Log(verified
                ? "server_info.json announcement verification passed."
                : "Warning: announcement verification failed or CDN not yet refreshed.");

            return new CosUploadResult
            {
                Success = true,
                UploadedFileCount = uploadedKeys.Count,
                ServerInfoVerified = verified,
                Message = verified ? "Announcement publish completed successfully." : "Announcement publish completed with verification warning.",
                UploadedKeys = uploadedKeys
            };
        }

        public static async Task<CosUploadResult> UploadCombinedPublishAsync(
            string stagingRoot,
            PublishResult? diagramResult,
            GeothermometerPublishResult? geothermometerResult,
            HomeLinksPublishResult? homeLinksResult,
            AnnouncementPublishResult? announcementResult,
            CosPublishTarget settings,
            bool uploadDiagrams,
            bool uploadGeothermometers,
            bool uploadHomeLinks,
            bool uploadAnnouncement,
            IProgress<string>? log = null,
            IProgress<(int current, int total)>? uploadProgress = null,
            EpmaPublishResult? epmaResult = null,
            bool uploadEpma = false)
        {
            var allKeys = new List<string>();
            bool diagramVerified = true;
            bool geoVerified = true;
            bool epmaVerified = true;
            bool homeLinksVerified = true;
            bool announcementVerified = !uploadAnnouncement;

            int totalFiles = CountCombinedUploadFiles(
                diagramResult,
                geothermometerResult,
                homeLinksResult,
                announcementResult,
                uploadDiagrams,
                uploadGeothermometers,
                uploadHomeLinks,
                uploadAnnouncement,
                epmaResult,
                uploadEpma);
            var uploadTracker = uploadProgress != null ? new UploadProgressTracker(uploadProgress, totalFiles) : null;

            string? announcementsCatalogPath = announcementResult?.AnnouncementsCatalogPath;
            bool uploadAnnouncementsWithOtherContent = uploadAnnouncement
                && (uploadDiagrams || uploadHomeLinks)
                && !string.IsNullOrEmpty(announcementsCatalogPath)
                && File.Exists(announcementsCatalogPath);

            // 组合发布时先上传公告目录，再上传带有 announcements_hash 的 server_info，
            // 避免客户端先读到新 hash、Announcements.json 还没到。
            if (uploadAnnouncementsWithOtherContent)
            {
                await UploadAnnouncementsCatalogFile(settings, announcementsCatalogPath!, allKeys, uploadTracker, log);
            }

            if (uploadDiagrams && diagramResult != null)
            {
                var diagramUpload = await UploadPublishResultCoreAsync(stagingRoot, diagramResult, settings, log, uploadTracker);
                allKeys.AddRange(diagramUpload.UploadedKeys);
                diagramVerified = diagramUpload.ServerInfoVerified;
            }
            else if (uploadHomeLinks && homeLinksResult != null)
            {
                var homeUpload = await UploadHomeLinksPublishResultCoreAsync(homeLinksResult, settings, log, uploadTracker);
                allKeys.AddRange(homeUpload.UploadedKeys);
                homeLinksVerified = homeUpload.ServerInfoVerified;
            }
            else if (uploadAnnouncement && announcementResult != null)
            {
                var announcementUpload = await UploadAnnouncementPublishResultCoreAsync(announcementResult, settings, log, uploadTracker);
                allKeys.AddRange(announcementUpload.UploadedKeys);
                announcementVerified = announcementUpload.ServerInfoVerified;
            }

            if (uploadAnnouncementsWithOtherContent)
            {
                announcementVerified = await VerifyAnnouncementAsync(
                    settings,
                    announcementResult!.Announcement,
                    announcementResult.MinimumSupportedVersion,
                    announcementResult.LatestAppVersion,
                    announcementResult.AnnouncementsHash);
                log?.Report(announcementVerified
                    ? "server_info.json announcements_hash verification passed."
                    : "Warning: announcements_hash verification failed or CDN not yet refreshed.");
            }

            if (uploadGeothermometers && geothermometerResult != null)
            {
                var geoUpload = await UploadGeothermometerPublishResultCoreAsync(geothermometerResult, settings, log, uploadTracker);
                allKeys.AddRange(geoUpload.UploadedKeys);
                geoVerified = geoUpload.ServerInfoVerified;
            }

            if (uploadEpma && epmaResult != null)
            {
                var epmaUpload = await UploadEpmaPublishResultCoreAsync(epmaResult, settings, log, uploadTracker);
                allKeys.AddRange(epmaUpload.UploadedKeys);
                epmaVerified = epmaUpload.ServerInfoVerified;
            }

            bool allVerified = (!uploadDiagrams || diagramVerified)
                && (!uploadGeothermometers || geoVerified)
                && (!uploadEpma || epmaVerified)
                && (!uploadHomeLinks || uploadDiagrams || homeLinksVerified)
                && (!uploadAnnouncement || announcementVerified);

            return new CosUploadResult
            {
                Success = true,
                UploadedFileCount = allKeys.Count,
                ServerInfoVerified = allVerified,
                Message = allVerified ? "Publish completed successfully." : "Publish completed with verification warning.",
                UploadedKeys = allKeys
            };
        }

        public static async Task<bool> TestConnectionAsync(CosPublishTarget settings, string? plainSecretKey = null)
        {
            if (settings == null || string.IsNullOrWhiteSpace(settings.SecretId))
                return false;

            string secretKey = plainSecretKey ?? CosPublishSettingsService.UnprotectSecretKey(settings);
            if (string.IsNullOrEmpty(secretKey))
                return false;

            var cosXml = CreateCosClient(settings, secretKey);
            string probePath = Path.Combine(Path.GetTempPath(), $"gcn_publish_probe_{Guid.NewGuid():N}.txt");
            string probeContent = $"probe-{DateTime.UtcNow:O}";

            try
            {
                await File.WriteAllTextAsync(probePath, probeContent);
                await UploadFileAsync(cosXml, settings.Bucket, ProbeKey, probePath);

                try
                {
                    var deleteRequest = new DeleteObjectRequest(settings.Bucket, ProbeKey);
                    cosXml.DeleteObject(deleteRequest);
                }
                catch
                {
                    // probe cleanup is best-effort
                }

                return true;
            }
            finally
            {
                if (File.Exists(probePath))
                    File.Delete(probePath);
            }
        }

        private static int CountCombinedUploadFiles(
            PublishResult? diagramResult,
            GeothermometerPublishResult? geothermometerResult,
            HomeLinksPublishResult? homeLinksResult,
            AnnouncementPublishResult? announcementResult,
            bool uploadDiagrams,
            bool uploadGeothermometers,
            bool uploadHomeLinks,
            bool uploadAnnouncement,
            EpmaPublishResult? epmaResult = null,
            bool uploadEpma = false)
        {
            int total = 0;

            if (uploadDiagrams && diagramResult != null)
                total += CountPublishResultFiles(diagramResult);
            else if (uploadHomeLinks && homeLinksResult != null)
                total += CountHomeLinksPublishFiles(homeLinksResult);
            else if (uploadAnnouncement && announcementResult != null)
                total += CountAnnouncementPublishFiles(announcementResult);

            // 组合发布补传的多语言公告目录
            if (uploadAnnouncement
                && (uploadDiagrams || uploadHomeLinks)
                && !string.IsNullOrEmpty(announcementResult?.AnnouncementsCatalogPath)
                && File.Exists(announcementResult.AnnouncementsCatalogPath))
                total += 1;

            if (uploadGeothermometers && geothermometerResult != null)
                total += CountGeothermometerPublishFiles(geothermometerResult);

            if (uploadEpma && epmaResult != null)
                total += CountEpmaPublishFiles(epmaResult);

            return total;
        }

        private static int CountEpmaPublishFiles(EpmaPublishResult? publishResult)
        {
            if (publishResult == null)
                return 0;

            int count = new[] { publishResult.ListPath, publishResult.IndexPath }
                .Count(path => !string.IsNullOrEmpty(path) && File.Exists(path));
            count += publishResult.ManifestEntries?.Count(entry =>
                entry.Action != PublishAction.Skip.ToString().ToLowerInvariant()
                && !string.IsNullOrEmpty(entry.LocalPath)
                && File.Exists(entry.LocalPath)) ?? 0;

            return count;
        }

        private static int CountPublishResultFiles(PublishResult? publishResult)
        {
            if (publishResult == null)
                return 0;

            int count = 0;
            var manifestFiles = new[]
            {
                publishResult.GraphMapListPath,
                publishResult.HomeLinksCatalogPath,
                publishResult.ServerInfoPath
            };

            count += manifestFiles.Count(path => !string.IsNullOrEmpty(path) && File.Exists(path));
            count += publishResult.ManifestEntries?.Count(entry =>
                entry.Action != PublishAction.Skip.ToString().ToLowerInvariant()
                && !string.IsNullOrEmpty(entry.LocalPath)
                && File.Exists(entry.LocalPath)) ?? 0;

            return count;
        }

        private static int CountHomeLinksPublishFiles(HomeLinksPublishResult? publishResult)
        {
            if (publishResult == null)
                return 0;

            var manifestFiles = new[]
            {
                publishResult.HomeLinksCatalogPath,
                publishResult.ServerInfoPath
            };

            return manifestFiles.Count(path => !string.IsNullOrEmpty(path) && File.Exists(path));
        }

        private static int CountGeothermometerPublishFiles(GeothermometerPublishResult? publishResult)
        {
            if (publishResult == null)
                return 0;

            int count = 0;
            var manifestFiles = new[]
            {
                publishResult.ListPath,
                publishResult.IndexPath,
                publishResult.CategoriesPath
            };

            count += manifestFiles.Count(path => !string.IsNullOrEmpty(path) && File.Exists(path));
            count += publishResult.ManifestEntries?.Count(entry =>
                entry.Action != PublishAction.Skip.ToString().ToLowerInvariant()
                && !string.IsNullOrEmpty(entry.LocalPath)
                && File.Exists(entry.LocalPath)) ?? 0;

            return count;
        }

        private static int CountAnnouncementPublishFiles(AnnouncementPublishResult? publishResult)
        {
            if (publishResult == null)
                return 0;

            int count = !string.IsNullOrEmpty(publishResult.ServerInfoPath) && File.Exists(publishResult.ServerInfoPath) ? 1 : 0;
            if (!string.IsNullOrEmpty(publishResult.AnnouncementsCatalogPath) && File.Exists(publishResult.AnnouncementsCatalogPath))
                count++;
            return count;
        }

        private static CosXml CreateCosClient(CosPublishTarget settings, string secretKey)
        {
            var config = new CosXmlConfig.Builder()
                .IsHttps(true)
                .SetRegion(settings.Region)
                .SetDebugLog(false)
                .Build();

            var credentialProvider = new DefaultQCloudCredentialProvider(
                settings.SecretId,
                secretKey,
                600);

            return new CosXmlServer(config, credentialProvider);
        }

        /// <summary>
        /// 异步上传本地文件到 COS。
        /// COS SDK 的同步 PutObject 会阻塞调用线程；这里改用回调式接口 + TaskCompletionSource 包装成 Task，
        /// 让发布过程中的网络等待不占用 UI 线程，界面不会因为上传而冻住。
        /// </summary>
        private static async Task UploadFileAsync(CosXml cosXml, string bucket, string key, string localPath)
        {
            var request = new PutObjectRequest(bucket, key, localPath);
            var tcs = new TaskCompletionSource<CosResult>(TaskCreationOptions.RunContinuationsAsynchronously);

            cosXml.PutObject(
                request,
                result => tcs.TrySetResult(result),
                (clientException, serverException) =>
                {
                    Exception error = serverException
                        ?? (Exception?)clientException
                        ?? new InvalidOperationException($"COS upload failed: {key}");
                    tcs.TrySetException(error);
                });

            await tcs.Task.ConfigureAwait(false);
        }

        private static async Task<string> ReadPublicJsonAsync(CosPublishTarget target, string relativePath)
        {
            string url = OfficialContentEndpoints.Combine(target.PublicBaseUrl, relativePath);
            return await UpdateHelper.GetUrlContentAsync(url);
        }

        private static async Task<bool> VerifyServerInfoAsync(
            CosPublishTarget target,
            string expectedListHash,
            string? expectedHomeLinksHash = null,
            string? expectedMinimumSupportedVersion = null,
            string? expectedLatestAppVersion = null)
        {
            if (string.IsNullOrEmpty(expectedListHash) || string.IsNullOrWhiteSpace(target?.PublicBaseUrl))
                return false;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (attempt > 0)
                        await Task.Delay(2000);

                    string json = await ReadPublicJsonAsync(target, OfficialContentEndpoints.ServerInfoFileName);
                    var serverInfo = JsonHelper.Deserialize<ServerInfo>(json);
                    if (serverInfo != null
                        && string.Equals(serverInfo.ListHash, expectedListHash, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(expectedHomeLinksHash)
                            && !string.Equals(serverInfo.HomeLinksHash, expectedHomeLinksHash, StringComparison.OrdinalIgnoreCase))
                            return false;

                        return IsMinimumSupportedVersionVerified(serverInfo, expectedMinimumSupportedVersion)
                            && IsLatestAppVersionVerified(serverInfo, expectedLatestAppVersion);
                    }
                }
                catch
                {
                    // retry
                }
            }

            return false;
        }

        private static async Task<bool> VerifyHomeLinksHashAsync(
            CosPublishTarget target,
            string expectedHomeLinksHash,
            string? expectedAnnouncement = null,
            string? expectedMinimumSupportedVersion = null,
            string? expectedLatestAppVersion = null)
        {
            if (string.IsNullOrEmpty(expectedHomeLinksHash) || string.IsNullOrWhiteSpace(target?.PublicBaseUrl))
                return false;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (attempt > 0)
                        await Task.Delay(2000);

                    string json = await ReadPublicJsonAsync(target, OfficialContentEndpoints.ServerInfoFileName);
                    var serverInfo = JsonHelper.Deserialize<ServerInfo>(json);
                    if (serverInfo != null
                        && string.Equals(serverInfo.HomeLinksHash, expectedHomeLinksHash, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!IsAnnouncementVerified(serverInfo, expectedAnnouncement))
                            return false;

                        return IsMinimumSupportedVersionVerified(serverInfo, expectedMinimumSupportedVersion)
                            && IsLatestAppVersionVerified(serverInfo, expectedLatestAppVersion);
                    }
                }
                catch
                {
                    // retry
                }
            }

            return false;
        }

        private static async Task UploadAnnouncementsCatalogFile(
            CosPublishTarget settings,
            string localPath,
            List<string> uploadedKeys,
            UploadProgressTracker? uploadTracker,
            IProgress<string>? log)
        {
            if (settings == null || !settings.IsConfigured)
                throw new InvalidOperationException("COS publish settings are not configured.");

            string secretKey = CosPublishSettingsService.UnprotectSecretKey(settings);
            if (string.IsNullOrEmpty(secretKey))
                throw new InvalidOperationException("Failed to decrypt COS SecretKey.");

            var cosXml = CreateCosClient(settings, secretKey);
            await UploadFileAsync(cosXml, settings.Bucket, OfficialContentEndpoints.AnnouncementsFileName, localPath);
            uploadedKeys.Add(OfficialContentEndpoints.AnnouncementsFileName);
            uploadTracker?.Advance();
            log?.Report($"Uploaded: {OfficialContentEndpoints.AnnouncementsFileName}");
        }

        private static async Task<bool> VerifyAnnouncementAsync(
            CosPublishTarget target,
            string expectedAnnouncement,
            string? expectedMinimumSupportedVersion = null,
            string? expectedLatestAppVersion = null,
            string? expectedAnnouncementsHash = null)
        {
            if (string.IsNullOrWhiteSpace(target?.PublicBaseUrl))
                return false;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (attempt > 0)
                        await Task.Delay(2000);

                    string json = await ReadPublicJsonAsync(target, OfficialContentEndpoints.ServerInfoFileName);
                    var serverInfo = JsonHelper.Deserialize<ServerInfo>(json);
                    if (serverInfo != null
                        && string.Equals(serverInfo.Announcement?.Trim(), expectedAnnouncement?.Trim(), StringComparison.Ordinal)
                        && IsAnnouncementsHashVerified(serverInfo, expectedAnnouncementsHash))
                    {
                        return IsMinimumSupportedVersionVerified(serverInfo, expectedMinimumSupportedVersion)
                            && IsLatestAppVersionVerified(serverInfo, expectedLatestAppVersion);
                    }
                }
                catch
                {
                    // retry
                }
            }

            return false;
        }

        private static bool IsAnnouncementsHashVerified(ServerInfo serverInfo, string? expectedAnnouncementsHash)
        {
            if (string.IsNullOrEmpty(expectedAnnouncementsHash))
                return true;

            return string.Equals(
                serverInfo.AnnouncementsHash?.Trim(),
                expectedAnnouncementsHash.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsMinimumSupportedVersionVerified(
            ServerInfo serverInfo,
            string? expectedMinimumSupportedVersion)
        {
            if (string.IsNullOrEmpty(expectedMinimumSupportedVersion))
                return true;

            return string.Equals(
                serverInfo.MinimumSupportedVersion?.Trim(),
                expectedMinimumSupportedVersion.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsLatestAppVersionVerified(
            ServerInfo serverInfo,
            string? expectedLatestAppVersion)
        {
            if (string.IsNullOrEmpty(expectedLatestAppVersion))
                return true;

            return string.Equals(
                serverInfo.LatestAppVersion?.Trim(),
                expectedLatestAppVersion.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAnnouncementVerified(ServerInfo serverInfo, string? expectedAnnouncement)
        {
            if (expectedAnnouncement == null)
                return true;

            return string.Equals(
                serverInfo.Announcement?.Trim(),
                expectedAnnouncement.Trim(),
                StringComparison.Ordinal);
        }

        private static async Task<bool> VerifyEpmaIndexAsync(CosPublishTarget target, string expectedListHash)
        {
            if (string.IsNullOrEmpty(expectedListHash) || string.IsNullOrWhiteSpace(target?.PublicBaseUrl))
                return false;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (attempt > 0)
                        await Task.Delay(2000);

                    string json = await ReadPublicJsonAsync(
                        target,
                        $"{OfficialContentEndpoints.EpmaFolderName}/{OfficialContentEndpoints.EpmaIndexFileName}");
                    var index = JsonHelper.Deserialize<EpmaListIndex>(json);
                    if (index != null
                        && string.Equals(index.ListHash, expectedListHash, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch
                {
                    // retry
                }
            }

            return false;
        }

        private static async Task<bool> VerifyGeoTIndexAsync(
            CosPublishTarget target,
            string expectedListHash,
            string? expectedMineralCategoriesHash = null)
        {
            if (string.IsNullOrEmpty(expectedListHash) || string.IsNullOrWhiteSpace(target?.PublicBaseUrl))
                return false;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (attempt > 0)
                        await Task.Delay(2000);

                    string json = await ReadPublicJsonAsync(
                        target,
                        $"{OfficialContentEndpoints.GeothermometerFolderName}/{OfficialContentEndpoints.GeoTIndexFileName}");
                    var index = JsonHelper.Deserialize<GeoTIndex>(json);
                    if (index != null
                        && string.Equals(index.ListHash, expectedListHash, StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.IsNullOrEmpty(expectedMineralCategoriesHash))
                            return true;

                        return string.Equals(
                            index.MineralCategoriesHash,
                            expectedMineralCategoriesHash,
                            StringComparison.OrdinalIgnoreCase);
                    }
                }
                catch
                {
                    // retry
                }
            }

            return false;
        }
    }
}
