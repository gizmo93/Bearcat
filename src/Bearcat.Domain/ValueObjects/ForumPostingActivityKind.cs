namespace Bearcat.Domain.ValueObjects;

public enum ForumPostingActivityKind
{
    Posted = 1,
    Updated = 2,
    PostFailed = 3,
    UpdateFailed = 4,
    ThreadSelectionNeeded = 5,
    LocationAddedManually = 6,
}
