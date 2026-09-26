using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ChroMapper_CameraMovement.Controller
{
    internal static class PackageExportWriter
    {
        internal static string WriteDirectory(PackageExportPlan item, string rootDirectoryPath, Action<string, string> writeText = null)
        {
            string outputDirectoryPath = CreateTimestampedOutputDirectory(rootDirectoryPath);
            string targetDirectory = string.IsNullOrWhiteSpace(item.FolderName)
                ? outputDirectoryPath
                : Path.Combine(outputDirectoryPath, item.FolderName);
            Directory.CreateDirectory(targetDirectory);
            string targetPath = Path.Combine(targetDirectory, item.FileName);
            if (writeText == null)
                File.WriteAllText(targetPath, item.JsonContent, Encoding.UTF8);
            else
                writeText(targetPath, item.JsonContent);
            return outputDirectoryPath;
        }

        internal static void WriteZip(PackageExportPlan item, string zipFilePath, Action<Stream> writeArchive = null)
        {
            using (var zipStream = File.Create(zipFilePath))
            {
                if (writeArchive == null)
                    WriteArchive(item, zipStream);
                else
                    writeArchive(zipStream);
            }
        }

        private static void WriteArchive(PackageExportPlan item, Stream zipStream)
        {
            using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create))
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

        private static string CreateTimestampedOutputDirectory(string rootDirectoryPath)
        {
            string baseName = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_OUTPUT";
            string candidatePath = Path.Combine(rootDirectoryPath, baseName);
            int suffix = 1;

            while (Directory.Exists(candidatePath))
            {
                candidatePath = Path.Combine(rootDirectoryPath, $"{baseName}_{suffix}");
                suffix++;
            }

            Directory.CreateDirectory(candidatePath);
            return candidatePath;
        }

    }
}
