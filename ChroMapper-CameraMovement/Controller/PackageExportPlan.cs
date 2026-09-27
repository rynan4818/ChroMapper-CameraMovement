using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static ChroMapper_CameraMovement.Controller.PackageExportController;
using static ChroMapper_CameraMovement.Controller.PackageExportNaming;

namespace ChroMapper_CameraMovement.Controller
{
    internal sealed class PackageExportPlan
    {
        internal string FolderName { get; private set; } = "";
        internal string FileName { get; private set; } = "SongScript.json";
        internal string JsonContent { get; private set; } = "";

        internal static PackageExportPlan Create(PackageExportRequest request, string originalJson)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            if (!IsFinite(request.Bpm) || !IsFinite(request.Duration) || (request.AvatarHeight.HasValue && !IsFinite(request.AvatarHeight.Value)))
                throw new ArgumentException("BPM, Duration and Avatar Height must be finite numbers.", nameof(request));
            string outputJson = PrepareJsonWithMetadata(originalJson, request);
            string configuredName = GetConfiguredName(
                request.NamingMode,
                request.CustomFormat,
                request.MapId,
                request.SongName,
                request.SongSubName,
                request.SongAuthorName,
                request.LevelAuthorName,
                request.CameraScriptAuthorName,
                request.OriginalFileName,
                request.Bpm.ToString(CultureInfo.InvariantCulture));
            string originalFileName = Path.GetFileName(request.OriginalFileName);
            if (string.IsNullOrWhiteSpace(originalFileName))
                originalFileName = "SongScript.json";

            switch (NormalizePackagingMode(request.PackagingMode))
            {
                case PackagingFlatRenameJson:
                    return new PackageExportPlan
                    {
                        FolderName = "",
                        FileName = EnsureJsonFileName(configuredName),
                        JsonContent = outputJson
                    };
                case PackagingFolderSongScriptJson:
                    return new PackageExportPlan
                    {
                        FolderName = configuredName,
                        FileName = "SongScript.json",
                        JsonContent = outputJson
                    };
                default:
                    return new PackageExportPlan
                    {
                        FolderName = configuredName,
                        FileName = SanitizeFileName(originalFileName),
                        JsonContent = outputJson
                    };
            }
        }

        internal static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string PrepareJsonWithMetadata(string originalJson, PackageExportRequest request)
        {
            var root = JObject.Parse(originalJson);
            if (!(root["Movements"] is JArray))
                throw new InvalidDataException("The source is not a CameraMovement script.");
            var result = new JObject();
            result["metadata"] = BuildMetadataObject(request);

            foreach (var property in root.Properties())
            {
                if (property.Name == "metadata" ||
                    property.Name == "mapId" ||
                    property.Name == "hash" ||
                    property.Name == "songScriptAuthor" ||
                    property.Name == "cameraScriptAuthor" ||
                    property.Name == "cameraScriptAuthorName")
                {
                    continue;
                }

                result[property.Name] = property.Value.DeepClone();
            }

            return result.ToString(Formatting.Indented);
        }

        private static JObject BuildMetadataObject(PackageExportRequest request)
        {
            var metadata = new JObject
            {
                ["mapId"] = request.MapId,
                ["hash"] = request.Hash,
                ["cameraScriptAuthorName"] = request.CameraScriptAuthorName,
                ["bpm"] = request.Bpm,
                ["duration"] = request.Duration,
                ["songName"] = request.SongName,
                ["songSubName"] = request.SongSubName,
                ["songAuthorName"] = request.SongAuthorName,
                ["levelAuthorName"] = request.LevelAuthorName,
                ["description"] = request.Description
            };

            if (request.AvatarHeight.HasValue)
                metadata["avatarHeight"] = request.AvatarHeight.Value;

            return metadata;
        }

    }
}
