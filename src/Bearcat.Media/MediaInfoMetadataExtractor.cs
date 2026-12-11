using System.Diagnostics;
using Bearcat.Abstractions.Media;
using Bearcat.Media.BluRay;
using DiscUtils.Udf;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Bearcat.Media;

public class MediaInfoMetadataExtractor(
    ILogger<MediaInfoMetadataExtractor> logger,
    IConfiguration configuration
) : IMediaMetadataExtractor
{
    private const string DiscImageExtension = ".iso";
    private const string PlaylistDirectoryPath = @"BDMV\PLAYLIST";
    private const string ClipInfoDirectoryPath = @"BDMV\CLIPINF";
    private const string StreamDirectoryPath = @"BDMV\STREAM";
    private const long ClipHeadSizeBytes = 100L * 1024 * 1024;
    private const long ClipTailSizeBytes = 100L * 1024 * 1024;
    private const int CopyBufferSizeBytes = 1024 * 1024;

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
        await using var discImageStream = new FileStream(
            discImagePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read
        );

        if (!UdfReader.Detect(discImageStream))
        {
            LogMissingDiscVideoContent(discImagePath);
            return null;
        }

        using var discReader = new UdfReader(discImageStream);

        if (!discReader.DirectoryExists(PlaylistDirectoryPath))
        {
            LogMissingDiscVideoContent(discImagePath);
            return null;
        }

        var clipSizesByName = discReader
            .GetFiles(StreamDirectoryPath, "*.m2ts")
            .ToDictionary(
                clipPath => Path.GetFileNameWithoutExtension(clipPath),
                clipPath => discReader.GetFileLength(clipPath),
                StringComparer.OrdinalIgnoreCase
            );

        var playlists = await ParsePlaylistsAsync(discReader, cancellationToken);

        var mainPlaylist = BluRayMainPlaylistSelector.SelectMainPlaylist(
            playlists,
            clipSizesByName
        );

        var temporaryDirectoryPath = Path.Combine(
            Path.GetTempPath(),
            "bearcat-bluray-" + Guid.NewGuid().ToString("N")
        );

        try
        {
            await CopyDiscFilesAsync(
                discReader: discReader,
                discDirectoryPath: PlaylistDirectoryPath,
                searchPattern: "*.mpls",
                targetDirectoryPath: Path.Combine(temporaryDirectoryPath, "BDMV", "PLAYLIST"),
                cancellationToken: cancellationToken
            );

            await CopyDiscFilesAsync(
                discReader: discReader,
                discDirectoryPath: ClipInfoDirectoryPath,
                searchPattern: "*.clpi",
                targetDirectoryPath: Path.Combine(temporaryDirectoryPath, "BDMV", "CLIPINF"),
                cancellationToken: cancellationToken
            );

            var streamDirectoryPath = Path.Combine(temporaryDirectoryPath, "BDMV", "STREAM");
            Directory.CreateDirectory(streamDirectoryPath);

            var clipNames = mainPlaylist
                .ClipNames.Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var clipName in clipNames)
            {
                await CopyClipHeadAndTailIntoSparseFileAsync(
                    discReader: discReader,
                    discClipPath: StreamDirectoryPath + @"\" + clipName + ".m2ts",
                    targetFilePath: Path.Combine(streamDirectoryPath, clipName + ".m2ts"),
                    cancellationToken: cancellationToken
                );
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

    private void LogMissingDiscVideoContent(string discImagePath)
    {
        logger.LogInformation(
            "Disc image {DiscImagePath} contains neither DVD video nor Blu-ray playlists",
            discImagePath
        );
    }

    private static async Task<List<BluRayPlaylist>> ParsePlaylistsAsync(
        UdfReader discReader,
        CancellationToken cancellationToken
    )
    {
        var playlists = new List<BluRayPlaylist>();

        foreach (var playlistPath in discReader.GetFiles(PlaylistDirectoryPath, "*.mpls"))
        {
            await using var playlistStream = discReader.OpenFile(
                playlistPath,
                FileMode.Open,
                FileAccess.Read
            );

            var content = new byte[playlistStream.Length];
            await playlistStream.ReadExactlyAsync(content, cancellationToken);
            playlists.Add(BluRayPlaylistParser.Parse(Path.GetFileName(playlistPath), content));
        }

        return playlists;
    }

    private static async Task CopyDiscFilesAsync(
        UdfReader discReader,
        string discDirectoryPath,
        string searchPattern,
        string targetDirectoryPath,
        CancellationToken cancellationToken
    )
    {
        Directory.CreateDirectory(targetDirectoryPath);

        foreach (var discFilePath in discReader.GetFiles(discDirectoryPath, searchPattern))
        {
            await using var sourceStream = discReader.OpenFile(
                discFilePath,
                FileMode.Open,
                FileAccess.Read
            );

            await using var targetStream = File.Create(
                Path.Combine(targetDirectoryPath, Path.GetFileName(discFilePath))
            );

            await sourceStream.CopyToAsync(targetStream, cancellationToken);
        }
    }

    private static async Task CopyClipHeadAndTailIntoSparseFileAsync(
        UdfReader discReader,
        string discClipPath,
        string targetFilePath,
        CancellationToken cancellationToken
    )
    {
        await using var sourceStream = discReader.OpenFile(
            discClipPath,
            FileMode.Open,
            FileAccess.Read
        );

        await using var targetStream = new FileStream(
            targetFilePath,
            FileMode.CreateNew,
            FileAccess.Write
        );

        if (OperatingSystem.IsWindows())
        {
            WindowsSparseFile.MarkAsSparse(targetStream.SafeFileHandle);
        }

        var clipSizeBytes = sourceStream.Length;
        targetStream.SetLength(clipSizeBytes);

        await CopyByteRangeAsync(
            sourceStream: sourceStream,
            targetStream: targetStream,
            offsetBytes: 0,
            lengthBytes: Math.Min(ClipHeadSizeBytes, clipSizeBytes),
            cancellationToken: cancellationToken
        );

        if (clipSizeBytes > ClipHeadSizeBytes)
        {
            var tailOffsetBytes = Math.Max(ClipHeadSizeBytes, clipSizeBytes - ClipTailSizeBytes);

            await CopyByteRangeAsync(
                sourceStream: sourceStream,
                targetStream: targetStream,
                offsetBytes: tailOffsetBytes,
                lengthBytes: clipSizeBytes - tailOffsetBytes,
                cancellationToken: cancellationToken
            );
        }
    }

    private static async Task CopyByteRangeAsync(
        Stream sourceStream,
        Stream targetStream,
        long offsetBytes,
        long lengthBytes,
        CancellationToken cancellationToken
    )
    {
        var buffer = new byte[CopyBufferSizeBytes];
        sourceStream.Position = offsetBytes;
        targetStream.Position = offsetBytes;
        var remainingBytes = lengthBytes;

        while (remainingBytes > 0)
        {
            var chunk = buffer.AsMemory(0, (int)Math.Min(buffer.Length, remainingBytes));
            await sourceStream.ReadExactlyAsync(chunk, cancellationToken);
            await targetStream.WriteAsync(chunk, cancellationToken);
            remainingBytes -= chunk.Length;
        }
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
