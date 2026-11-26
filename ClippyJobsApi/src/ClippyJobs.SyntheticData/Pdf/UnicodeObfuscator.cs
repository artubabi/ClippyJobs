using System.Text;

namespace ClippyJobs.SyntheticData.Pdf;

public static class UnicodeObfuscator
{
    private const char ZeroWidthSpace = '\u200B';
    private const char ZeroWidthNonJoiner = '\u200C';
    private const char WordJoiner = '\u2060';
    private const char ByteOrderMark = '\uFEFF';
    private const char ZeroWidthJoiner = '\u200D';
    private const char RightToLeftOverride = '\u202E';
    private const char PopDirectionalFormatting = '\u202C';
    private const char LeftToRightIsolate = '\u2066';
    private const char PopDirectionalIsolate = '\u2069';

    private static readonly HashSet<char> InvisibleCharacters =
    [
        ZeroWidthSpace,
        ZeroWidthNonJoiner,
        WordJoiner,
        ByteOrderMark,
        ZeroWidthJoiner,
        '\u200E',
        '\u200F',
        '\u202A',
        '\u202B',
        PopDirectionalFormatting,
        '\u202D',
        RightToLeftOverride,
        LeftToRightIsolate,
        '\u2067',
        '\u2068',
        PopDirectionalIsolate,
    ];

    public static bool IsInvisible(char character) => InvisibleCharacters.Contains(character);

    public static string Obfuscate(string text)
    {
        var result = new StringBuilder();
        var wordIndex = 0;
        foreach (var word in text.Split(' '))
        {
            if (wordIndex > 0)
            {
                result.Append(' ');
            }

            result.Append(ObfuscateWord(word, wordIndex));
            wordIndex++;
        }

        return result.ToString();
    }

    private static string ObfuscateWord(string word, int wordIndex)
    {
        if (word.Length < 3)
        {
            return word;
        }

        var result = new StringBuilder();
        for (var index = 0; index < word.Length; index++)
        {
            result.Append(word[index]);
            if (index == word.Length - 1)
            {
                continue;
            }

            if (index % 3 == 2)
            {
                result.Append(WordJoiner);
            }
            else if (index == 1 && wordIndex % 2 == 0)
            {
                result.Append(RightToLeftOverride).Append(PopDirectionalFormatting);
            }
            else if (index == 1)
            {
                result.Append(LeftToRightIsolate).Append(PopDirectionalIsolate).Append(ZeroWidthJoiner);
            }
        }

        return result.ToString();
    }
}
