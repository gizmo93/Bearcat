namespace Bearcat.Domain.UseCases.ManageUploads.ReadModels;

public record UploadFileErrorSummary(
    int FailedFileCount,
    IReadOnlyList<ErrorMessageCount> ErrorMessages
)
{
    public static readonly UploadFileErrorSummary Empty = new(0, []);

    public static UploadFileErrorSummary FromFileErrors(
        IReadOnlyList<IReadOnlyList<string>> fileErrorLists
    )
    {
        var failedFileCount = 0;
        var countsByMessage = new Dictionary<
            string,
            (int FileCount, int LastAttemptCount, int Order)
        >(StringComparer.Ordinal);
        var nextOrder = 0;

        foreach (var rawMessages in fileErrorLists)
        {
            var messages = rawMessages
                .Select(message => message.Trim())
                .Where(message => !string.IsNullOrWhiteSpace(message))
                .ToList();

            if (messages.Count == 0)
            {
                continue;
            }

            failedFileCount++;
            var lastMessage = messages.Last();

            foreach (var message in messages.Distinct(StringComparer.Ordinal))
            {
                if (!countsByMessage.TryGetValue(message, out var entry))
                {
                    entry = (0, 0, nextOrder++);
                }

                countsByMessage[message] = (
                    entry.FileCount + 1,
                    entry.LastAttemptCount + (message == lastMessage ? 1 : 0),
                    entry.Order
                );
            }
        }

        if (failedFileCount == 0)
        {
            return Empty;
        }

        var errorMessages = countsByMessage
            .OrderByDescending(pair => pair.Value.FileCount)
            .ThenByDescending(pair => pair.Value.LastAttemptCount)
            .ThenBy(pair => pair.Value.Order)
            .Select(pair => new ErrorMessageCount(pair.Key, pair.Value.FileCount))
            .ToList();

        return new UploadFileErrorSummary(failedFileCount, errorMessages);
    }
}
