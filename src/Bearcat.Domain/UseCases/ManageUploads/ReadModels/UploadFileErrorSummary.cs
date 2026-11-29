namespace Bearcat.Domain.UseCases.ManageUploads.ReadModels;

public record UploadFileErrorSummary(
    int FailedFileCount,
    IReadOnlyList<ErrorMessageCount> ErrorMessages
)
{
    public static readonly UploadFileErrorSummary Empty = new(0, []);

    public static Dictionary<int, UploadFileErrorSummary> BuildByUploadId(
        IReadOnlyList<UploadedFileErrorGroup> fileErrorGroups
    )
    {
        return fileErrorGroups
            .GroupBy(group => group.UploadId)
            .ToDictionary(
                uploadGroups => uploadGroups.Key,
                uploadGroups => Build(uploadGroups.ToList())
            );
    }

    private static UploadFileErrorSummary Build(IReadOnlyList<UploadedFileErrorGroup> uploadGroups)
    {
        var errorMessages = uploadGroups
            .SelectMany(group =>
                group
                    .ErrorMessages.Distinct()
                    .Select(message => new
                    {
                        Message = message,
                        group.FileCount,
                        LastAttemptFileCount = message == group.ErrorMessages.Last()
                            ? group.FileCount
                            : 0,
                    })
            )
            .GroupBy(messageRow => messageRow.Message)
            .Select(messageRows => new
            {
                Message = messageRows.Key,
                FileCount = messageRows.Sum(messageRow => messageRow.FileCount),
                LastAttemptFileCount = messageRows.Sum(messageRow =>
                    messageRow.LastAttemptFileCount
                ),
            })
            .OrderByDescending(messageCount => messageCount.FileCount)
            .ThenByDescending(messageCount => messageCount.LastAttemptFileCount)
            .ThenBy(messageCount => messageCount.Message, StringComparer.Ordinal)
            .Select(messageCount => new ErrorMessageCount(
                messageCount.Message,
                messageCount.FileCount
            ))
            .ToList();

        return new UploadFileErrorSummary(
            uploadGroups.Sum(group => group.FileCount),
            errorMessages
        );
    }
}
