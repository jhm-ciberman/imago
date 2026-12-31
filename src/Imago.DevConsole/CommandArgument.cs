using System;
using System.Collections.Generic;
using System.Linq;

namespace Imago.DevConsole;

/// <summary>
/// Represents a value that the user can give to a command argument.
/// </summary>
/// <param name="Name">The short name that the user types.</param>
/// <param name="Description">The text to show next to the name.</param>
public readonly record struct ArgumentValue(string Name, string Description = "")
{
    /// <summary>
    /// Gets the text that the command receives. The user can type it too. The default is the name.
    /// </summary>
    public string Value { get; init; } = Name;

    /// <summary>
    /// Gets other names that the user can type for this value. The console does not suggest them.
    /// </summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>
    /// Checks if the given text is the name, the value or an alias. Upper and lower case are the same.
    /// </summary>
    /// <param name="text">The text to check.</param>
    /// <returns>True if the text means this value.</returns>
    public bool Matches(string text)
    {
        return this.Name.Equals(text, StringComparison.OrdinalIgnoreCase)
            || this.Value.Equals(text, StringComparison.OrdinalIgnoreCase)
            || this.Aliases.Contains(text, StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Defines an argument for a console command.
/// </summary>
public class CommandArgument
{
    private readonly Func<IEnumerable<ArgumentValue>>? _values;

    /// <summary>
    /// Gets the name of the argument.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the description of the argument.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets a value indicating whether this argument is required.
    /// </summary>
    public bool IsRequired { get; }

    /// <summary>
    /// Gets the default value for optional arguments.
    /// </summary>
    public string? DefaultValue { get; }

    /// <summary>
    /// Gets a value indicating whether the user can type a value that is not in the list of known values.
    /// </summary>
    public bool AllowsOtherValues { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandArgument"/> class that accepts any value.
    /// </summary>
    /// <param name="name">The argument name.</param>
    /// <param name="description">The argument description.</param>
    /// <param name="isRequired">Whether the argument is required.</param>
    /// <param name="defaultValue">The default value for optional arguments.</param>
    public CommandArgument(string name, string description, bool isRequired = true, string? defaultValue = null)
    {
        this.Name = name;
        this.Description = description;
        this.IsRequired = isRequired;
        this.DefaultValue = defaultValue;
        this.AllowsOtherValues = true;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandArgument"/> class with a list of known values.
    /// </summary>
    /// <param name="name">The argument name.</param>
    /// <param name="description">The argument description.</param>
    /// <param name="isRequired">Whether the argument is required.</param>
    /// <param name="values">Returns the known values. It is called each time the values are needed.</param>
    /// <param name="allowsOtherValues">Whether the user can type a value that is not in the list.</param>
    public CommandArgument(
        string name,
        string description,
        bool isRequired,
        Func<IEnumerable<ArgumentValue>> values,
        bool allowsOtherValues = false
    )
    {
        this.Name = name;
        this.Description = description;
        this.IsRequired = isRequired;
        this._values = values;
        this.AllowsOtherValues = allowsOtherValues;
    }

    /// <summary>
    /// Gets the known values of this argument.
    /// </summary>
    /// <returns>The values, or an empty list if the argument has no known values.</returns>
    public IEnumerable<ArgumentValue> GetValues()
    {
        return this._values?.Invoke() ?? [];
    }

    /// <summary>
    /// Gets the value that the command receives when the user types the given text.
    /// </summary>
    /// <param name="text">The text that the user typed.</param>
    /// <param name="value">The value for the command.</param>
    /// <returns>True if the argument accepts the text.</returns>
    public bool TryResolve(string text, out string value)
    {
        foreach (var known in this.GetValues())
        {
            if (known.Matches(text))
            {
                value = known.Value;
                return true;
            }
        }

        value = text;
        return this.AllowsOtherValues;
    }

    /// <summary>
    /// Gets the text that represents this argument in the usage of a command, like "&lt;item&gt;" or "[state]".
    /// </summary>
    /// <returns>The usage text.</returns>
    public string GetUsage()
    {
        return this.IsRequired ? $"<{this.Name}>" : $"[{this.Name}]";
    }
}
