using System.Diagnostics;
using Bearcat.Abstractions.Media;
using Bearcat.Media.BluRay;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Bearcat.Media;

public class MediaInfoMetadataExtractor(
    ILogger<MediaInfoMetadataExtractor> logger,
    IConfiguration configuration,
    SevenZipDiscImageReader discImageReader
) : IMediaMetadataExtractor
{
    private const string DiscImageExtension = ".iso";
    private const string PlaylistFolderPrefix = "BDMV/PLAYLIST/";
    private const string StreamFolderPrefix = "BDMV/STREAM/";
    private const long ExtractedClipStartSizeBytes = 100L * 1024 * 1024;

    public async Task<MediaProbeResult?> ExtractAsync(
        string filePath,
        CancellationToken cancellationToken
    )
    {
        if (!File.Exists(filePath))
        {
            return null;
        }

        var probe = await RunMediaInfoAsync(
            workingDirectoryPath: Path.GetDirectoryName(filePath)!,
            filePathArgument: Path.GetFileName(filePath),
            cancellationToken: cancellationToken
        );

        if (!IsDiscImageFile(filePath) || ContainsVideoStream(probe))
        {
            return probe;
        }

        try
        {
            return await ExtractFromBluRayDiscImageAsync(filePath, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(
                exception,
                "Failed to extract media metadata from disc image {DiscImagePath}",
                filePath
            );
            return null;
        }
    }

    private static bool ContainsVideoStream(MediaProbeResult? probe)
    {
        return probe is not null
            && MediaInfoOutputParser.Parse(probe.Json)?.VideoStream is not null;
    }

    private static bool IsDiscImageFile(string filePath)
    {
        return Path.GetExtension(filePath)
            .Equals(DiscImageExtension, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<MediaProbeResult?> ExtractFromBluRayDiscImageAsync(
        string discImagePath,
        CancellationToken cancellationToken
    )
    {
        var files = await discImageReader.ListFilesAsync(discImagePath, cancellationToken);

        if (files is null)
        {
            return null;
        }

        if (!files.Any(file => IsFileInFolderWithExtension(file, PlaylistFolderPrefix, ".mpls")))
        {
            logger.LogInformation(
                "Disc image {DiscImagePath} contains neither DVD video nor Blu-ray playlists",
                discImagePath
            );
            return null;
        }

        var clipSizesByName = files
            .Where(file => IsFileInFolderWithExtension(file, StreamFolderPrefix, ".m2ts"))
            .ToDictionary(
                file => Path.GetFileNameWithoutExtension(file.Path),
                file => file.SizeBytes,
                StringComparer.OrdinalIgnoreCase
            );

        var temporaryDirectoryPath = Path.Combine(
            Path.GetTempPath(),
            "bearcat-bluray-" + Guid.NewGuid().ToString("N")
        );

        try
        {
            Directory.CreateDirectory(temporaryDirectoryPath);

            var extracted = await discImageReader.ExtractFilesAsync(
                discImagePath: discImagePath,
                targetDirectoryPath: temporaryDirectoryPath,
                entryPathPatterns: ["BDMV/PLAYLIST/*.mpls", "BDMV/CLIPINF/*.clpi"],
                cancellationToken: cancellationToken
            );

            if (!extracted)
            {
                return null;
            }

            var playlists = await ParsePlaylistsAsync(temporaryDirectoryPath, cancellationToken);

            var mainPlaylist = BluRayMainPlaylistSelector.SelectMainPlaylist(
                playlists,
                clipSizesByName
            );

            var clipsExtracted = await ExtractClipStartsWithRealSizeAsync(
                discImagePath: discImagePath,
                temporaryDirectoryPath: temporaryDirectoryPath,
                clipNames: mainPlaylist.ClipNames,
                clipSizesByName: clipSizesByName,
                cancellationToken: cancellationToken
            );

            if (!clipsExtracted)
            {
                return null;
            }

            return await RunMediaInfoAsync(
                workingDirectoryPath: temporaryDirectoryPath,
                filePathArgument: Path.Combine("BDMV", "PLAYLIST", mainPlaylist.FileName),
                cancellationToken: cancellationToken
            );
        }
        finally
        {
            if (Directory.Exists(temporaryDirectoryPath))
            {
                Directory.Delete(temporaryDirectoryPath, recursive: true);
            }
        }
    }

    private static bool IsFileInFolderWithExtension(
        DiscImageEntry file,
        string folderPrefix,
        string extension
    )
    {
        return file.Path.StartsWith(folderPrefix, StringComparison.OrdinalIgnoreCase)
            && file.Path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<List<BluRayPlaylist>> ParsePlaylistsAsync(
        string temporaryDirectoryPath,
        CancellationToken cancellationToken
    )
    {
        var playlists = new List<BluRayPlaylist>();
        var playlistDirectoryPath = Path.Combine(temporaryDirectoryPath, "BDMV", "PLAYLIST");

        foreach (var playlistFilePath in Directory.GetFiles(playlistDirectoryPath, "*.mpls"))
        {
            var content = await File.ReadAllBytesAsync(playlistFilePath, cancellationToken);
            playlists.Add(BluRayPlaylistParser.Parse(Path.GetFileName(playlistFilePath), content));
        }

        return playlists;
    }

    private async Task<bool> ExtractClipStartsWithRealSizeAsync(
        string discImagePath,
        string temporaryDirectoryPath,
        IReadOnlyList<string> clipNames,
        IReadOnlyDictionary<string, long> clipSizesByName,
        CancellationToken cancellationToken
    )
    {
        var streamDirectoryPath = Path.Combine(temporaryDirectoryPath, "BDMV", "STREAM");
        Directory.CreateDirectory(streamDirectoryPath);

        foreach (var clipName in clipNames)
        {
            var clipFileName = clipName + ".m2ts";
            var clipFilePath = Path.Combine(streamDirectoryPath, clipFileName);

            var extracted = await discImageReader.ExtractFileStartAsync(
                discImagePath: discImagePath,
                entryPath: StreamFolderPrefix + clipFileName,
                targetFilePath: clipFilePath,
                maximumSizeBytes: ExtractedClipStartSizeBytes,
                cancellationToken: cancellationToken
            );

            if (!extracted)
            {
                return false;
            }

            await using var clipStream = new FileStream(
                clipFilePath,
                FileMode.Open,
                FileAccess.Write
            );

            if (OperatingSystem.IsWindows())
            {
                WindowsSparseFile.MarkAsSparse(clipStream.SafeFileHandle);
            }

            clipStream.SetLength(clipSizesByName[clipName]);
        }

        return true;
    }

    private async Task<MediaProbeResult?> RunMediaInfoAsync(
        string workingDirectoryPath,
        string filePathArgument,
        CancellationToken cancellationToken
    )
    {
        var json = await RunAsync(
            workingDirectoryPath: workingDirectoryPath,
            filePathArgument: filePathArgument,
            withJsonOutput: true,
            cancellationToken: cancellationToken
        );

        if (json is null)
        {
            return null;
        }

        var text = await RunAsync(
            workingDirectoryPath: workingDirectoryPath,
            filePathArgument: filePathArgument,
            withJsonOutput: false,
            cancellationToken: cancellationToken
        );

        if (text is null)
        {
            return null;
        }

        return new MediaProbeResult(Json: json, Text: text);
    }

    private async Task<string?> RunAsync(
        string workingDirectoryPath,
        string filePathArgument,
        bool withJsonOutput,
        CancellationToken cancellationToken
    )
    {
        var filePath = Path.Combine(workingDirectoryPath, filePathArgument);

        var processStartInfo = new ProcessStartInfo
        {
            FileName = GetExecutablePath(),
            WorkingDirectory = workingDirectoryPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        if (withJsonOutput)
        {
            processStartInfo.ArgumentList.Add("--Output=JSON");
        }

        processStartInfo.ArgumentList.Add(filePathArgument);

        try
        {
            using var process = new Process();
            process.StartInfo = processStartInfo;
            process.Start();

            var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);

            await process.WaitForExitAsync(cancellationToken);
            var output = await outputTask;
            var error = await errorTask;

            if (process.ExitCode != 0)
            {
                logger.LogWarning(
                    "mediainfo failed for {FilePath} with exit code {ExitCode}: {Error}",
                    filePath,
                    process.ExitCode,
                    error
                );
                return null;
            }

            return output;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Failed to extract media metadata for {FilePath}", filePath);
            return null;
        }
    }

    private string GetExecutablePath()
    {
        return MediaInfoBinary.Resolve(configuration["Media:MediaInfoPath"]);
    }
}
