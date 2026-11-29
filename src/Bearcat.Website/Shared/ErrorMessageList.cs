namespace Bearcat.Website.Shared;

public static class ErrorMessageList
{
    public static IReadOnlyList<GroupedErrorMessage> GroupConsecutive(
        IReadOnlyList<string>? messages
    )
    {
        if (messages is null || messages.Count == 0)
        {
            return [];
        }

        var groups = new List<GroupedErrorMessage>();
        var attemptNumber = 0;

        foreach (var rawMessage in messages)
        {
            var message = rawMessage?.Trim();

            if (string.IsNullOrWhiteSpace(message))
            {
                continue;
            }

            attemptNumber++;

            if (groups.Count > 0 && groups.Last().Message == message)
            {
                var previous = groups.Last();
                groups[groups.Count - 1] = previous with
                {
                    LastAttempt = attemptNumber,
                    Count = previous.Count + 1,
                };
            }
            else
            {
                groups.Add(new GroupedErrorMessage(message, attemptNumber, attemptNumber, 1));
            }
        }

        return groups;
    }

    public static string FormatAsText(IReadOnlyList<string>? messages)
    {
        var groups = GroupConsecutive(messages);

        if (groups.Count == 0)
        {
            return string.Empty;
        }

        if (groups.Count == 1)
        {
            return groups[0].Count > 1
                ? $"{groups[0].Message} ({groups[0].Count}x)"
                : groups[0].Message;
        }

        return string.Join(
            Environment.NewLine,
            groups.Select(group => $"{group.AttemptLabel}: {group.Message}")
        );
    }
}
