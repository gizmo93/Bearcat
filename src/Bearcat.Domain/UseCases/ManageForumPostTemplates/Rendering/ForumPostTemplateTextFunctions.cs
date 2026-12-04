namespace Bearcat.Domain.UseCases.ManageForumPostTemplates.Rendering;

public static class ForumPostTemplateTextFunctions
{
    public static string PadRight(string value, int width, string character)
    {
        if (character.Length != 1)
        {
            throw new InvalidOperationException(
                "text.pad_right expects a single padding character."
            );
        }

        return value.PadRight(width, character[0]);
    }
}
