using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using CommunityToolkit.Diagnostics;

namespace Imago.Support.Assets;

/// <summary>
/// The address of an asset, like <c>models/fox.gltf?scale=2,2,2#Run</c>. A URI with no scheme is a file.
/// </summary>
public readonly partial struct AssetUri : IParsable<AssetUri>, IEquatable<AssetUri>
{
    /// <summary>
    /// Gets the scheme of files on disk.
    /// </summary>
    public static string FileScheme { get; } = "file";

    private static readonly IReadOnlyDictionary<string, string> _emptyQuery = new Dictionary<string, string>();

    /// <summary>
    /// Gets an empty asset URI.
    /// </summary>
    public static AssetUri Empty { get; } = new AssetUri(FileScheme, string.Empty, _emptyQuery, null);

    /// <summary>
    /// Gets the scheme of the URI.
    /// </summary>
    public string Scheme { get; }

    /// <summary>
    /// Gets the path of the URI.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets a dictionary of query parameters.
    /// </summary>
    public IReadOnlyDictionary<string, string> Query { get; }

    /// <summary>
    /// Gets the fragment of the URI or null if there is none.
    /// </summary>
    public string? Fragment { get; }

    private readonly int _hashCode;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetUri"/> struct with the specified components.
    /// </summary>
    /// <param name="schema">The schema of the URI.</param>
    /// <param name="path">The path of the URI.</param>
    /// <param name="query">The query parameters of the URI.</param>
    /// <param name="fragment">The fragment of the URI.</param>
    public AssetUri(string schema, string path, IReadOnlyDictionary<string, string> query, string? fragment)
    {
        this.Scheme = schema;
        this.Path = path.Replace('\\', '/'); // Windows paths are ugly
        this.Query = query;
        this.Fragment = string.IsNullOrEmpty(fragment) ? null : fragment;
        this._hashCode = ComputeHashCode(this.Scheme, this.Path, this.Query, this.Fragment);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetUri"/> struct by parsing the specified URI string.
    /// </summary>
    /// <param name="uri">The URI string to parse.</param>
    /// <exception cref="ArgumentException">Thrown when the URI is null or empty.</exception>
    /// <exception cref="FormatException">Thrown when the URI format is invalid.</exception>
    public AssetUri(string uri)
    {
        Guard.IsNotNullOrEmpty(uri);

        // Early out for non-URIs (regular paths)
        if (!uri.Contains(':') && !uri.Contains('?') && !uri.Contains('#'))
        {
            this.Scheme = FileScheme;
            this.Path = uri.Replace('\\', '/'); // Windows paths are ugly
            this.Query = _emptyQuery;
            this.Fragment = null;
            this._hashCode = ComputeHashCode(this.Scheme, this.Path, this.Query, this.Fragment);
            return;
        }

        if (!uri.Contains(':'))
        {
            uri = FileScheme + ":" + uri;
        }

        var match = GetUriRegex().Match(uri);
        if (!match.Success)
        {
            throw new FormatException($"Invalid URI: {uri}");
        }

        // Scheme is always lowercase
        this.Scheme = match.Groups["scheme"].Value?.ToLowerInvariant() ?? FileScheme;

        // Path
        this.Path = match.Groups["path"].Value?.Trim().Replace('\\', '/') ?? string.Empty;

        // Fragment
        string? fragment = match.Groups["fragment"].Value?.Trim();
        this.Fragment = string.IsNullOrEmpty(fragment) ? null : fragment;

        // Now parse the query
        var query = match.Groups["query"].Value;
        if (string.IsNullOrEmpty(query))
        {
            this.Query = _emptyQuery;
        }
        else
        {
            var queryParts = query.Split('&');
            var queryDict = new Dictionary<string, string>(queryParts.Length);
            foreach (var queryPart in queryParts)
            {
                var queryPartParts = queryPart.Split('=');
                if (queryPartParts.Length != 2)
                {
                    throw new FormatException($"Invalid URI query: {query}");
                }

                queryDict.Add(queryPartParts[0], queryPartParts[1]);
            }

            this.Query = queryDict;
        }

        this._hashCode = ComputeHashCode(this.Scheme, this.Path, this.Query, this.Fragment);
    }

    private static int ComputeHashCode(string scheme, string path, IReadOnlyDictionary<string, string> query, string? fragment)
    {
        return HashCode.Combine(scheme, path, fragment, query.Count); // Only hash the count, not the values. It's good enough.
    }

    /// <summary>
    /// Gets this URI without its query and its fragment.
    /// </summary>
    /// <returns>The URI with only the scheme and the path.</returns>
    public AssetUri WithoutOptions()
    {
        return new AssetUri(this.Scheme, this.Path, _emptyQuery, null);
    }

    /// <summary>
    /// Checks if this URI is a file with one of the given extensions. Upper and lower case are the same.
    /// </summary>
    /// <param name="extensions">The extensions, with the dot.</param>
    /// <returns>True if the URI is a file with one of the extensions, false otherwise.</returns>
    public bool HasFileExtension(params ReadOnlySpan<string> extensions)
    {
        if (this.Scheme != FileScheme) return false;

        foreach (string extension in extensions)
        {
            if (this.Path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    [GeneratedRegex("^(?<scheme>[a-z]+):(?<path>[^?#]*)(\\?(?<query>[^#]*))?(#(?<fragment>.*))?$")]
    private static partial Regex GetUriRegex();

    /// <summary>
    /// Gets a typed value from the query parameters.
    /// </summary>
    /// <typeparam name="T">The type to parse the value as.</typeparam>
    /// <param name="key">The query parameter key.</param>
    /// <returns>The parsed value, or null if the key doesn't exist or parsing fails.</returns>
    public T? Get<T>(string key) where T : struct, IParsable<T>
    {
        if (this.Query.TryGetValue(key, out var value))
        {
            var ic = CultureInfo.InvariantCulture;
            if (T.TryParse(value, ic, out var parsedValue))
            {
                return parsedValue;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets a string value from the query parameters.
    /// </summary>
    /// <param name="key">The query parameter key.</param>
    /// <returns>The string value, or null if the key doesn't exist.</returns>
    public string? GetString(string key)
    {
        if (this.Query.TryGetValue(key, out var value))
        {
            return value;
        }

        return null;
    }

    /// <summary>
    /// Gets an integer value from the query parameters.
    /// </summary>
    /// <param name="key">The query parameter key.</param>
    /// <returns>The integer value, or null if the key doesn't exist or parsing fails.</returns>
    public int? GetInt(string key)
    {
        return this.Get<int>(key);
    }

    /// <summary>
    /// Gets a float value from the query parameters.
    /// </summary>
    /// <param name="key">The query parameter key.</param>
    /// <returns>The float value, or null if the key doesn't exist or parsing fails.</returns>
    public float? GetFloat(string key)
    {
        return this.Get<float>(key);
    }

    /// <summary>
    /// Gets a boolean value from the query parameters.
    /// Supports "1", "true", "True" for true and "0", "false", "False" for false.
    /// </summary>
    /// <param name="key">The query parameter key.</param>
    /// <returns>The boolean value, or null if the key doesn't exist or parsing fails.</returns>
    public bool? GetBool(string key)
    {
        string? value = this.GetString(key);
        if (value is null) return null;
        if (value == "1" || value == "true" || value == "True") return true;
        if (value == "0" || value == "false" || value == "False") return false;
        return null;
    }

    /// <summary>
    /// Gets a Vector2 value from the query parameters.
    /// Expects comma-separated X,Y values (e.g., "1.5,2.0").
    /// </summary>
    /// <param name="key">The query parameter key.</param>
    /// <returns>The Vector2 value, or null if the key doesn't exist or parsing fails.</returns>
    public Vector2? GetVector2(string key)
    {
        if (this.Query.TryGetValue(key, out var value))
        {
            var parts = value.Split(',');
            var ic = CultureInfo.InvariantCulture;

            if (parts.Length == 2 && float.TryParse(parts[0], ic, out var x) && float.TryParse(parts[1], ic, out var y))
            {
                return new Vector2(x, y);
            }
        }

        return null;
    }

    /// <summary>
    /// Gets a Vector3 value from the query parameters.
    /// Expects comma-separated X,Y,Z values (e.g., "1.5,2.0,3.5").
    /// </summary>
    /// <param name="key">The query parameter key.</param>
    /// <returns>The Vector3 value, or null if the key doesn't exist or parsing fails.</returns>
    public Vector3? GetVector3(string key)
    {
        if (this.Query.TryGetValue(key, out var value))
        {
            var parts = value.Split(',');
            var ic = CultureInfo.InvariantCulture;
            if (parts.Length == 3 && float.TryParse(parts[0], ic, out var x) && float.TryParse(parts[1], ic, out var y) && float.TryParse(parts[2], ic, out var z))
            {
                return new Vector3(x, y, z);
            }
        }

        return null;
    }

    /// <summary>
    /// Parses a string representation of an asset URI.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">An object that provides culture-specific formatting information (not used).</param>
    /// <returns>A AssetUri instance parsed from the string.</returns>
    /// <exception cref="FormatException">Thrown when the string format is invalid.</exception>
    public static AssetUri Parse(string s, IFormatProvider? provider)
    {
        return new AssetUri(s);
    }

    /// <summary>
    /// Tries to parse a string representation of an asset URI.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">An object that provides culture-specific formatting information (not used).</param>
    /// <param name="result">When this method returns, contains the parsed AssetUri if successful, or default if parsing failed.</param>
    /// <returns>True if parsing was successful, false otherwise.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out AssetUri result)
    {
        try
        {
            result = new AssetUri(s!); // Dont do this at home kids
            return true;
        }
        catch (Exception)
        {
            result = default;
            return false;
        }
    }

    /// <summary>
    /// Determines whether two AssetUri instances are equal.
    /// </summary>
    /// <param name="left">The first AssetUri to compare.</param>
    /// <param name="right">The second AssetUri to compare.</param>
    /// <returns>True if the instances are equal, false otherwise.</returns>
    public static bool operator ==(AssetUri left, AssetUri right)
    {
        return left.Equals(right);
    }

    /// <summary>
    /// Determines whether two AssetUri instances are not equal.
    /// </summary>
    /// <param name="left">The first AssetUri to compare.</param>
    /// <param name="right">The second AssetUri to compare.</param>
    /// <returns>True if the instances are not equal, false otherwise.</returns>
    public static bool operator !=(AssetUri left, AssetUri right)
    {
        return !(left == right);
    }

    /// <summary>
    /// Determines whether this AssetUri instance is equal to another AssetUri instance.
    /// </summary>
    /// <param name="other">The AssetUri to compare with this instance.</param>
    /// <returns>True if the instances are equal, false otherwise.</returns>
    public bool Equals(AssetUri other)
    {
        return this._hashCode == other._hashCode
            && this.Scheme == other.Scheme
            && this.Path == other.Path
            && this.Fragment == other.Fragment
            && HasSameQuery(this.Query, other.Query);
    }

    private static bool HasSameQuery(IReadOnlyDictionary<string, string> left, IReadOnlyDictionary<string, string> right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left.Count != right.Count) return false;

        foreach (var (key, value) in left)
        {
            if (!right.TryGetValue(key, out var otherValue) || value != otherValue) return false;
        }

        return true;
    }

    /// <summary>
    /// Determines whether this AssetUri instance is equal to the specified object.
    /// </summary>
    /// <param name="obj">The object to compare with this instance.</param>
    /// <returns>True if the specified object is equal to this instance, false otherwise.</returns>
    public override bool Equals(object? obj)
    {
        return obj is AssetUri other && this.Equals(other);
    }

    /// <summary>
    /// Gets the hash code for this AssetUri instance.
    /// </summary>
    /// <returns>A hash code for this instance.</returns>
    public override int GetHashCode()
    {
        return this._hashCode;
    }

    /// <summary>
    /// Implicitly converts a string to a AssetUri.
    /// </summary>
    /// <param name="uri">The URI string to convert.</param>
    /// <returns>A AssetUri instance, or Empty if the string is null or empty.</returns>
    public static implicit operator AssetUri(string uri)
    {
        if (string.IsNullOrEmpty(uri))
        {
            return Empty;
        }

        return new AssetUri(uri);
    }

    /// <summary>
    /// Implicitly converts a AssetUri to a string.
    /// </summary>
    /// <param name="uri">The AssetUri to convert.</param>
    /// <returns>The string representation of the AssetUri.</returns>
    public static implicit operator string(AssetUri uri)
    {
        return uri.ToString();
    }

    /// <summary>
    /// Returns the string representation of this AssetUri.
    /// </summary>
    /// <returns>A string that represents this AssetUri.</returns>
    public override string ToString()
    {
        if (string.IsNullOrEmpty(this.Path) && this.Query.Count == 0 && this.Fragment is null)
        {
            return string.Empty;
        }

        var sb = new System.Text.StringBuilder();
        sb.Append(this.Scheme);
        sb.Append(':');
        sb.Append(this.Path);
        if (this.Query.Count > 0)
        {
            sb.Append('?');
            foreach (var (key, value) in this.Query)
            {
                sb.Append(key);
                sb.Append('=');
                sb.Append(value);
                sb.Append('&');
            }

            sb.Length--; // Remove last &
        }

        if (this.Fragment is not null)
        {
            sb.Append('#');
            sb.Append(this.Fragment);
        }

        return sb.ToString();
    }
}
