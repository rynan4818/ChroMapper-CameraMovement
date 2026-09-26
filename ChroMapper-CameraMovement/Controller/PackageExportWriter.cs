using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace ChroMapper_CameraMovement.Controller
{
    internal static class PackageExportWriter
    {
        internal static string WriteDirectory(PackageExportPlan item, string rootDirectoryPath, Action<string, string> writeText = null)
        {
            ValidateNames(item);
            string root = Path.GetFullPath(rootDirectoryPath);
            Directory.CreateDirectory(root);
            string temporary = Path.Combine(root, TemporaryName());
            Directory.CreateDirectory(temporary);
            try
            {
                string targetDirectory = string.IsNullOrWhiteSpace(item.FolderName)
                    ? temporary
                    : Path.Combine(temporary, item.FolderName);
                Directory.CreateDirectory(targetDirectory);
                string targetPath = Path.Combine(targetDirectory, item.FileName);
                if (writeText == null)
                    File.WriteAllText(targetPath, item.JsonContent, Encoding.UTF8);
                else
                    writeText(targetPath, item.JsonContent);
                string committed = CommitDirectory(temporary, root);
                return Path.Combine(rootDirectoryPath, Path.GetFileName(committed));
            }
            finally
            {
                DeleteTemporary(temporary, true);
            }
        }

        internal static void WriteZip(PackageExportPlan item, string zipFilePath, Action<Stream> writeArchive = null)
        {
            ValidateNames(item);
            string destination = Path.GetFullPath(zipFilePath);
            string temporary = Path.Combine(Path.GetDirectoryName(destination), ".cm-" + TemporaryName() + ".tmp");
            try
            {
                using (var zipStream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    if (writeArchive == null)
                        WriteArchive(item, zipStream);
                    else
                        writeArchive(zipStream);
                    zipStream.Flush(true);
                }
                if (File.Exists(destination))
                    File.Replace(temporary, destination, null);
                else
                    File.Move(temporary, destination);
            }
            finally
            {
                DeleteTemporary(temporary, false);
            }
        }

        private static void WriteArchive(PackageExportPlan item, Stream zipStream)
        {
            using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, true))
            {
                string entryPath = string.IsNullOrWhiteSpace(item.FolderName)
                    ? item.FileName
                    : $"{item.FolderName}/{item.FileName}";
                var entry = archive.CreateEntry(entryPath);
                using (var entryStream = entry.Open())
                using (var writer = new StreamWriter(entryStream, Encoding.UTF8))
                {
                    writer.Write(item.JsonContent);
                }
            }
        }

        private static string CommitDirectory(string temporary, string root)
        {
            string baseName = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_OUTPUT";
            for (int suffix = 0; ; suffix++)
            {
                string candidate = Path.Combine(root, suffix == 0 ? baseName : $"{baseName}_{suffix}");
                if (Directory.Exists(candidate) || File.Exists(candidate))
                    continue;
                try
                {
                    Directory.Move(temporary, candidate);
                    return candidate;
                }
                catch (IOException) when (Directory.Exists(candidate) || File.Exists(candidate))
                {
                    // Another export may have claimed this name after the existence check.
                }
            }
        }

        private static string TemporaryName()
        {
            // A 22-character GUID keeps staging folders no longer than the final timestamp name.
            return Convert.ToBase64String(Guid.NewGuid().ToByteArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static void ValidateNames(PackageExportPlan item)
        {
            if (item == null)
                throw new ArgumentNullException(nameof(item));
            if (!string.IsNullOrEmpty(item.FolderName))
                ValidateName(item.FolderName);
            ValidateName(item.FileName);
        }

        private static void ValidateName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name == "." || name == ".." ||
                name != name.TrimEnd(' ', '.') || Path.IsPathRooted(name) ||
                Path.GetFileName(name) != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Package file name is not valid.");
        }

        private static void DeleteTemporary(string path, bool directory)
        {
            try
            {
                if (directory)
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, true);
                }
                else if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"PackageExport: Could not remove temporary output {path}: {error.Message}");
            }
        }
    }
}
