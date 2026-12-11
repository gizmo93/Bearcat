using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Bearcat.Media.BluRay;

public class SevenZipDiscImageReader(
    IConfiguration configuration,
    ILogger<SevenZipDiscImageReader> logger
)
{
    private const string EntryListStartLine = "----------";
    private const int CopyBufferSizeBytes = 1024 * 1024;

    public async Task<List<DiscImageEntry>?> ListFilesAsync(
        string discImagePath,
        CancellationToken cancellationToken
    )
    {
        var output = await RunAsync(
            discImagePath: discImagePath,
            arguments: ["l", "-slt", discImagePath],
            cancellationToken: cancellationToken
        );

        return output is null ? null : ParseFileListing(output);
    }

    public async Task<bool> ExtractFilesAsync(
        string discImagePath,
        string targetDirectoryPath,
        IReadOnlyList<string> entryPathPatterns,
        CancellationToken cancellationToken
    )
    {
        var arguments = new List<string> { "x", "-y", "-o" + targetDirectoryPath, discImagePath }
            .Concat(entryPathPatterns)
            .ToList();

        var output = await RunAsync(
            discImagePath: discImagePath,
            arguments: arguments,
            cancellationToken: cancellationToken
        );

        return output is not null;
    }

    public async Task<bool> ExtractFileStartAsync(
        string discImagePath,
        string entryPath,
        string targetFilePath,
        long maximumSizeBytes,
        CancellationToken cancellationToken
    )
    {
        try
        {
            using var process = new Process();
            process.StartInfo = CreateProcessStartInfo(["x", "-so", discImagePath, entryPath]);
            process.Start();

            var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
            long copiedBytes;

            try
            {
                await using var targetStream = File.Create(targetFilePath);

                copiedBytes = await CopyStartAsync(
                    sourceStream: process.StandardOutput.BaseStream,
                    targetStream: targetStream,
                    maximumSizeBytes: maximumSizeBytes,
                    cancellationToken: cancellationToken
                );
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }

            await process.WaitForExitAsync(cancellationToken);
            var error = await errorTask;

            if (copiedBytes < maximumSizeBytes && process.ExitCode != 0)
            {
                LogSevenZipFailure(discImagePath, process.ExitCode, error);
                return false;
            }

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(
                exception,
                "Failed to extract {EntryPath} from disc image {DiscImagePath}",
                entryPath,
                discImagePath
            );
            return false;
        }
    }

    public static List<DiscImageEntry> ParseFileListing(string listingOutput)
    {
        var entryLines = listingOutput
            .ReplaceLineEndings("\n")
            .Split('\n')
            .SkipWhile(line => line != EntryListStartLine)
            .Skip(1)
            .Append(string.Empty);

        var files = new List<DiscImageEntry>();
        var properties = new Dictionary<string, string>();

        foreach (var line in entryLines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (properties.Count > 0 && properties["Folder"] != "+")
                {
                    files.Add(
                        new DiscImageEntry(
                            Path: properties["Path"].Replace('\\', '/'),
                            SizeBytes: long.Parse(properties["Size"], CultureInfo.InvariantCulture)
                        )
                    );
                }

                properties.Clear();
                continue;
            }

            var separatorIndex = line.IndexOf('=');

            if (separatorIndex >= 0)
            {
                properties[line[..separatorIndex].Trim()] = line[(separatorIndex + 1)..].Trim();
            }
        }

        return files;
    }

    private static async Task<long> CopyStartAsync(
        Stream sourceStream,
        Stream targetStream,
        long maximumSizeBytes,
        CancellationToken cancellationToken
    )
    {
        var buffer = new byte[CopyBufferSizeBytes];
        long copiedBytes = 0;

        while (copiedBytes < maximumSizeBytes)
        {
            var bytesToRead = (int)Math.Min(buffer.Length, maximumSizeBytes - copiedBytes);

            var bytesRead = await sourceStream.ReadAsync(
                buffer.AsMemory(0, bytesToRead),
                cancellationToken
            );

            if (bytesRead == 0)
            {
                break;
            }

            await targetStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
            copiedBytes += bytesRead;
        }

        return copiedBytes;
    }

    private async Task<string?> RunAsync(
        string discImagePath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken
    )
    {
        try
        {
            using var process = new Process();
            process.StartInfo = CreateProcessStartInfo(arguments);
            process.Start();

            var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);

            await process.WaitForExitAsync(cancellationToken);
            var output = await outputTask;
            var error = await errorTask;

            if (process.ExitCode != 0)
            {
                LogSevenZipFailure(discImagePath, process.ExitCode, error);
                return null;
            }

            return output;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Failed to read disc image {DiscImagePath}", discImagePath);
            return null;
        }
    }

    private void LogSevenZipFailure(string discImagePath, int exitCode, string error)
    {
        logger.LogWarning(
            "7-Zip failed to read disc image {DiscImagePath} with exit code {ExitCode}. The 7-Zip version may be too old to read Blu-ray UDF images: {Error}",
            discImagePath,
            exitCode,
            error
        );
    }

    private ProcessStartInfo CreateProcessStartInfo(IReadOnlyList<string> arguments)
    {
        var processStartInfo = new ProcessStartInfo
        {
            FileName = GetExecutablePath(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (var argument in arguments)
        {
            processStartInfo.ArgumentList.Add(argument);
        }

        return processStartInfo;
    }

    private string GetExecutablePath()
    {
        var configuredPath = configuration["Archivers:SevenZipPath"];
        return string.IsNullOrWhiteSpace(configuredPath) ? "7z" : configuredPath;
    }
}
