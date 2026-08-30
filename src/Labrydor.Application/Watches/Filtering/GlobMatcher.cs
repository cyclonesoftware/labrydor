namespace Labrydor.Application.Watches.Filtering;

/// <summary>
/// A bounded, allocation-light glob matcher for <c>*</c> (any run of characters) and <c>?</c> (any
/// single character). Matching is done directly rather than by translating to a regular expression, so
/// a hostile pattern cannot cause catastrophic backtracking. Comparison is case-insensitive to match
/// Windows path semantics.
/// </summary>
public static class GlobMatcher
{
    public static bool IsMatch(string pattern, string input)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(input);

        int patternIndex = 0;
        int inputIndex = 0;
        int starPatternIndex = -1;
        int starInputIndex = 0;

        while (inputIndex < input.Length)
        {
            if (patternIndex < pattern.Length
                && (pattern[patternIndex] == '?' || EqualsIgnoreCase(pattern[patternIndex], input[inputIndex])))
            {
                patternIndex++;
                inputIndex++;
            }
            else if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
            {
                // Record the star position and try to match zero characters first, backtracking to
                // consume more input only when the rest of the pattern fails.
                starPatternIndex = patternIndex;
                starInputIndex = inputIndex;
                patternIndex++;
            }
            else if (starPatternIndex >= 0)
            {
                patternIndex = starPatternIndex + 1;
                starInputIndex++;
                inputIndex = starInputIndex;
            }
            else
            {
                return false;
            }
        }

        while (patternIndex < pattern.Length && pattern[patternIndex] == '*')
        {
            patternIndex++;
        }

        return patternIndex == pattern.Length;
    }

    private static bool EqualsIgnoreCase(char left, char right)
        => left == right || char.ToUpperInvariant(left) == char.ToUpperInvariant(right);
}
