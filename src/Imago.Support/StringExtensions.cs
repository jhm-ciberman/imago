using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Imago.Support;

/// <summary>
/// Provides extension methods for the <see cref="string"/> class.
/// </summary>
public static partial class StringExtensions
{
    /// <summary>
    /// Converts a string from PascalCase or camelCase to snake_case.
    /// </summary>
    /// <param name="value">The string to convert.</param>
    /// <returns>The string converted to snake_case.</returns>
    public static string ToSnakeCase(this string value)
    {
        return GetSnakeCaseRegex().Replace(value, "$1_$2").ToLower();
    }

    /// <summary>
    /// Converts a string from snake_case to PascalCase.
    /// </summary>
    /// <param name="value">The string to convert.</param>
    /// <returns>The string converted to PascalCase.</returns>
    public static string ToPascalCase(this string value)
    {
        // from snake_case to PascalCase
        return GetPascalCaseRegex().Replace(value, m => m.Groups[1].Value.ToUpper());
    }

    /// <summary>
    /// Converts a string from PascalCase or camelCase to kebab-case.
    /// </summary>
    /// <param name="value">The string to convert.</param>
    /// <returns>The string converted to kebab-case.</returns>
    public static string ToKebabCase(this string value)
    {
        var builder = new StringBuilder(value.Length + 4);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsUpper(c))
            {
                if (i > 0)
                {
                    builder.Append('-');
                }

                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }


    [GeneratedRegex("([a-z0-9])([A-Z])", RegexOptions.Compiled)]
    private static partial Regex GetSnakeCaseRegex();

    [GeneratedRegex("(?:^|_)([a-z])")]
    private static partial Regex GetPascalCaseRegex();

    /// <summary>
    /// Gets a deterministic hash code for the string.
    /// </summary>
    /// <remarks>
    /// This method is used to get a deterministic hash code for a string. The default implementation of <see cref="string.GetHashCode()"/>
    /// is not deterministic and can change between different runs of the program. This method is used to get a deterministic hash code.
    /// This means the same string will always return the same hash code.
    /// </remarks>
    /// <param name="str">The string to get the hash code for.</param>
    /// <returns>The deterministic hash code for the string.</returns>
    public static int GetDeterministicHashCode(this string str)
    {
        // https://andrewlock.net/why-is-string-gethashcode-different-each-time-i-run-my-program-in-net-core/
        unchecked
        {
            int hash1 = (5381 << 16) + 5381;
            int hash2 = hash1;

            for (int i = 0; i < str.Length; i += 2)
            {
                hash1 = ((hash1 << 5) + hash1) ^ str[i];
                if (i == str.Length - 1)
                    break;
                hash2 = ((hash2 << 5) + hash2) ^ str[i + 1];
            }

            return hash1 + (hash2 * 1566083941);
        }
    }


    /// <summary>
    /// Calculates the Levenshtein distance between two strings.
    /// </summary>
    /// <remarks>
    /// The Levenshtein distance is the minimum number of single-character edits (insertions, deletions, or substitutions) required to change one string into another.
    /// </remarks>
    /// <param name="source">The source string.</param>
    /// <param name="target">The target string to compare against.</param>
    /// <returns>The Levenshtein distance between the two strings.</returns>
    public static int LevenshteinDistance(this string source, string target)
    {
        if (string.IsNullOrEmpty(source))
        {
            if (string.IsNullOrEmpty(target))
            {
                return 0;
            }

            return target.Length;
        }

        if (string.IsNullOrEmpty(target))
        {
            return source.Length;
        }

        if (source.Length > target.Length)
        {
            (source, target) = (target, source);
        }

        var m = target.Length;
        var n = source.Length;
        var distance = new int[2, m + 1];

        for (var j = 1; j <= m; j++)
        {
            distance[0, j] = j;
        }

        var currentRow = 0;
        for (var i = 1; i <= n; ++i)
        {
            currentRow = i & 1;
            distance[currentRow, 0] = i;
            var previousRow = currentRow ^ 1;
            for (var j = 1; j <= m; j++)
            {
                var cost = (target[j - 1] == source[i - 1] ? 0 : 1);
                distance[currentRow, j] = Math.Min(
                    Math.Min(distance[previousRow, j] + 1, distance[currentRow, j - 1] + 1),
                    distance[previousRow, j - 1] + cost);
            }
        }

        return distance[currentRow, m];
    }

    /// <summary>
    /// Finds the texts that look most like this one, for example to suggest the correct name after a typo.
    /// Upper and lower case are the same.
    /// </summary>
    /// <param name="value">The text to compare.</param>
    /// <param name="candidates">The texts to choose from.</param>
    /// <param name="maxCount">The maximum number of texts to return.</param>
    /// <returns>The similar texts, with the closest one first. Empty if nothing is close enough.</returns>
    public static List<string> FindSimilar(this string value, IEnumerable<string> candidates, int maxCount = 3)
    {
        if (value.Length == 0) return [];

        int maxDistance = int.Min(1 + value.Length / 4, value.Length - 1);
        var matches = candidates
            .Select(candidate => (Text: candidate, Distance: GetDistanceToStart(value, candidate)))
            .Where(match => match.Distance <= maxDistance)
            .OrderBy(match => match.Distance)
            .ThenBy(match => int.Abs(match.Text.Length - value.Length))
            .Take(maxCount)
            .ToList();

        return matches
            .Where(match => match.Distance <= matches[0].Distance + 1)
            .Select(match => match.Text)
            .ToList();
    }

    private static int GetDistanceToStart(string value, string candidate)
    {
        if (candidate.Contains(value, StringComparison.OrdinalIgnoreCase)) return 0;

        value = value.ToLowerInvariant();
        candidate = candidate.ToLowerInvariant();

        int distance = value.LevenshteinDistance(candidate);

        // "carot" must be close to "carrot_seeds" too: compare with the start of a longer candidate.
        for (int length = value.Length; length <= value.Length + 1 && length < candidate.Length; length++)
        {
            distance = int.Min(distance, value.LevenshteinDistance(candidate[..length]));
        }

        return distance;
    }

    /// <summary>
    /// Converts a string into a file-name-safe slug: trimmed, lowercased, with every character that is not a
    /// letter or digit replaced by a hyphen.
    /// </summary>
    /// <param name="value">The string to convert.</param>
    /// <returns>The slugified string.</returns>
    public static string Slug(this string value)
    {
        var chars = value.Trim().ToLowerInvariant().ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (!char.IsLetterOrDigit(chars[i]))
            {
                chars[i] = '-';
            }
        }

        return new string(chars);
    }
}
