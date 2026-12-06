namespace PawCare.Extensions;


// Small string helpers. Kept in Extensions so controllers stay short,the same way Request.IsAjax() lives here.

public static class StringExt
{
    //True when the text contains at least one of the given words
    public static bool ContainsAny(this string text, params string[] words)
        => words.Any(w => text.Contains(w));
}
