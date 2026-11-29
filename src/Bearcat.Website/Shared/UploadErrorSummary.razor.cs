using Bearcat.Domain.UseCases.ManageUploads.ReadModels;
using Microsoft.AspNetCore.Components;

namespace Bearcat.Website.Shared;

public partial class UploadErrorSummary
{
    private const int LongMessageLength = 80;

    [Parameter]
    public IReadOnlyList<string>? UploadErrorMessages { get; set; }

    [Parameter, EditorRequired]
    public UploadFileErrorSummary FileErrors { get; set; } = UploadFileErrorSummary.Empty;

    [Parameter]
    public EventCallback OnShowLinks { get; set; }

    [Parameter]
    public bool CanRetry { get; set; }

    [Parameter]
    public EventCallback OnRetry { get; set; }

    [Parameter]
    public string? Class { get; set; }

    private IReadOnlyList<GroupedErrorMessage> UploadGroups =>
        ErrorMessageList.GroupConsecutive(UploadErrorMessages);

    private int FailedFileCount => FileErrors.FailedFileCount;

    private IReadOnlyList<ErrorMessageCount> FileErrorMessages => FileErrors.ErrorMessages;

    private bool HasErrors => UploadGroups.Count > 0 || FailedFileCount > 0;

    private string PrimaryMessage =>
        UploadGroups.Count > 0 ? UploadGroups.Last().Message
        : FileErrorMessages.Count > 0 ? FileErrorMessages[0].Message
        : string.Empty;

    private bool IsPrimaryMessageFromFileErrors => UploadGroups.Count == 0 && FailedFileCount > 0;

    private string? FailedFileCountLabel =>
        FailedFileCount switch
        {
            0 => null,
            1 => L["FailedFileCountOne"].Value,
            _ => L["FailedFileCount", FailedFileCount].Value,
        };

    private int AdditionalErrorCount
    {
        get
        {
            var totalDistinctErrors = UploadGroups.Count + FileErrorMessages.Count;
            return Math.Max(0, totalDistinctErrors - 1);
        }
    }

    private bool ShowDetailsPopover =>
        AdditionalErrorCount > 0
        || PrimaryMessage.Length > LongMessageLength
        || PrimaryMessage.Contains('\n');

    private string PopoverButtonLabel =>
        AdditionalErrorCount > 0 ? L["MoreErrorsCount", AdditionalErrorCount] : L["ShowDetails"];

    private string CopyText
    {
        get
        {
            var lines = new List<string>();

            var uploadText = ErrorMessageList.FormatAsText(UploadErrorMessages);
            if (!string.IsNullOrWhiteSpace(uploadText))
            {
                lines.Add(uploadText);
            }

            foreach (var fileError in FileErrorMessages)
            {
                lines.Add(
                    FailedFileCount > 1
                        ? $"{fileError.Message} ({FormatAffectedFileCount(fileError.FileCount)})"
                        : fileError.Message
                );
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    private string FormatAffectedFileCount(int fileCount) =>
        fileCount == 1 ? L["AffectedFileCountOne"] : L["AffectedFileCount", fileCount];
}
