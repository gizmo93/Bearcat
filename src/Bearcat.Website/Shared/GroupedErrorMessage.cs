namespace Bearcat.Website.Shared;

public record GroupedErrorMessage(string Message, int FirstAttempt, int LastAttempt, int Count)
{
    public string AttemptLabel =>
        FirstAttempt == LastAttempt ? $"#{FirstAttempt}" : $"#{FirstAttempt}-{LastAttempt}";
}
