using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using static ChroMapper_CameraMovement.Controller.PackageExportController;

namespace ChroMapper_CameraMovement.Controller
{
    internal static class PackageExportNaming
    {
        private static readonly Regex HexIdPattern = new Regex(@"^([0-9a-fA-F]{1,6})[\s\(]", RegexOptions.Compiled);
        private static readonly Regex HexIdFallbackPattern = new Regex(@"(?:[\s_\-\]])([0-9a-fA-F]{1,6})[\s\(]", RegexOptions.Compiled);
        private static readonly Regex RawHexPattern = new Regex(@"[0-9a-fA-F]+", RegexOptions.Compiled);

        internal static string NormalizeNamingMode(string namingMode)
        {
            return string.Equals(namingMode, NamingModeCustom, StringComparison.OrdinalIgnoreCase)
                ? NamingModeCustom
                : NamingModeDefault;
        }

        internal static string NormalizePackagingMode(string packagingMode)
        {
            if (string.Equals(packagingMode, PackagingFlatRenameJson, StringComparison.OrdinalIgnoreCase))
                return PackagingFlatRenameJson;
            if (string.Equals(packagingMode, PackagingFolderSongScriptJson, StringComparison.OrdinalIgnoreCase))
                return PackagingFolderSongScriptJson;
            return PackagingFolderKeepOriginalJson;
        }

        internal static string GetConfiguredName(PackageExportFormData form)
        {
            string bpm = form.Bpm;
            if (double.TryParse(bpm, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                bpm = value.ToString(CultureInfo.InvariantCulture);
            return GetConfiguredName(form.NamingMode, form.CustomFormat, NormalizeMapId(form.MapId),
                (form.SongName ?? "").Trim(), (form.SongSubName ?? "").Trim(),
                (form.SongAuthorName ?? "").Trim(), (form.LevelAuthorName ?? "").Trim(),
                (form.CameraScriptAuthorName ?? "").Trim(), form.OriginalFileName, bpm);
        }

        internal static string GetConfiguredName(
            string namingMode,
            string customFormat,
            string mapId,
            string songName,
            string songSubName,
            string songAuthorName,
            string levelAuthorName,
            string cameraScriptAuthorName,
            string originalFileName,
            string bpmText)
        {
            if (NormalizeNamingMode(namingMode) == NamingModeCustom)
            {
                string format = string.IsNullOrWhiteSpace(customFormat) ? DefaultCustomFormat : customFormat;
                var tags = new Dictionary<string, string>
                {
                    { "MapId", mapId ?? "" },
                    { "SongName", songName ?? "" },
                    { "SongSubName", songSubName ?? "" },
                    { "SongAuthorName", songAuthorName ?? "" },
                    { "LevelAuthorName", levelAuthorName ?? "" },
                    { "CameraScriptAuthorName", cameraScriptAuthorName ?? "" },
                    { "FileName", Path.GetFileName(originalFileName ?? "") ?? "" },
                    { "Bpm", bpmText ?? "" }
                };

                return ReplaceTags(format, tags);
            }

            var defaultParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(mapId))
                defaultParts.Add(mapId.Trim());
            if (!string.IsNullOrWhiteSpace(songName))
                defaultParts.Add(songName.Trim());
            if (!string.IsNullOrWhiteSpace(levelAuthorName))
                defaultParts.Add(levelAuthorName.Trim());

            if (defaultParts.Count == 0)
                defaultParts.Add(Path.GetFileNameWithoutExtension(originalFileName ?? "SongScript") ?? "SongScript");

            return SanitizeFileName(string.Join("_", defaultParts));
        }

        private static string ReplaceTags(string format, Dictionary<string, string> tags)
        {
            string result = format ?? "";
            foreach (var tag in tags)
            {
                result = result.Replace($"{{{tag.Key}}}", tag.Value ?? "");
            }
            return SanitizeFileName(result);
        }

        internal static string EnsureJsonFileName(string name)
        {
            string sanitized = SanitizeFileName(name);
            return sanitized.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? sanitized
                : sanitized + ".json";
        }

        internal static string EnsureZipFileName(string name)
        {
            string sanitized = SanitizeFileName(name);
            return sanitized.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                ? sanitized
                : sanitized + ".zip";
        }

        internal static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "unnamed";

            string sanitized = name;
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                sanitized = sanitized.Replace(c, '_');
            }

            sanitized = sanitized.Trim().TrimEnd(' ', '.');
            if (string.IsNullOrWhiteSpace(sanitized))
                return "unnamed";
            string deviceName = sanitized.Split('.')[0].TrimEnd();
            if (Regex.IsMatch(deviceName, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                sanitized = "_" + sanitized;
            return sanitized;
        }

        internal static string NormalizeMapId(string mapId)
        {
            return string.IsNullOrWhiteSpace(mapId) ? "" : mapId.Trim().ToLowerInvariant();
        }

        internal static string ExtractHexId(string nameOrPath)
        {
            if (string.IsNullOrWhiteSpace(nameOrPath))
                return "";

            Match match = HexIdPattern.Match(nameOrPath);
            if (match.Success)
                return match.Groups[1].Value.ToLowerInvariant();

            Match fallback = HexIdFallbackPattern.Match(nameOrPath);
            if (fallback.Success)
                return fallback.Groups[1].Value.ToLowerInvariant();

            Match bestMatch = FindBestHexMatch(nameOrPath);
            return bestMatch == null ? "" : bestMatch.Value.ToLowerInvariant();
        }

        private static Match FindBestHexMatch(string input)
        {
            MatchCollection matches = RawHexPattern.Matches(input);
            Match bestMatch = null;
            int bestScore = int.MaxValue;

            foreach (Match match in matches)
            {
                int length = match.Value.Length;
                if (length < 2)
                    continue;

                int score;
                if (length >= 4 && length <= 6)
                    score = 0;
                else if (length < 4)
                    score = 4 - length;
                else
                    score = length - 6;

                bool hasHexChar = match.Value.Any(c => (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));
                if (!hasHexChar)
                    score += 100;

                if (score < bestScore)
                {
                    bestScore = score;
                    bestMatch = match;
                }
            }

            return bestMatch;
        }
    }
}
