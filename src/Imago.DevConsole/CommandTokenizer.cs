using System.Collections.Generic;
using System.Text;

namespace Imago.DevConsole;

/// <summary>
/// Represents a word of a command line.
/// </summary>
/// <param name="Text">The word, without quotes.</param>
/// <param name="Start">The index of the first character of the word in the command line.</param>
/// <param name="End">The index after the last character of the word in the command line.</param>
internal readonly record struct CommandToken(string Text, int Start, int End);

/// <summary>
/// Splits a command line into words. Quotes keep the spaces inside a word.
/// </summary>
internal static class CommandTokenizer
{
    /// <summary>
    /// Splits the given command line into words.
    /// </summary>
    /// <param name="input">The command line.</param>
    /// <returns>The words, in order.</returns>
    public static List<CommandToken> Tokenize(string input)
    {
        var tokens = new List<CommandToken>();
        var current = new StringBuilder();
        bool isInQuotes = false;
        int start = 0;

        for (int i = 0; i <= input.Length; i++)
        {
            bool isEndOfWord = i == input.Length || (input[i] == ' ' && !isInQuotes);
            if (isEndOfWord)
            {
                if (current.Length > 0)
                {
                    tokens.Add(new CommandToken(current.ToString(), start, i));
                    current.Clear();
                }

                start = i + 1;
            }
            else if (input[i] == '"')
            {
                isInQuotes = !isInQuotes;
            }
            else
            {
                current.Append(input[i]);
            }
        }

        return tokens;
    }
}
