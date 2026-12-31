using System.Collections.Generic;
using System.Globalization;

namespace Imago.DevConsole;

/// <summary>
/// Provides context for command execution, including parsed arguments and console access.
/// </summary>
public class CommandContext
{
    private readonly Dictionary<string, string> _arguments;

    /// <summary>
    /// Gets the developer console instance.
    /// </summary>
    public DeveloperConsole Console { get; }

    /// <summary>
    /// Gets the raw argument values by name.
    /// </summary>
    public IReadOnlyDictionary<string, string> Arguments => this._arguments;

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandContext"/> class.
    /// </summary>
    /// <param name="console">The developer console.</param>
    /// <param name="arguments">The parsed arguments.</param>
    public CommandContext(DeveloperConsole console, Dictionary<string, string> arguments)
    {
        this.Console = console;
        this._arguments = arguments;
    }

    /// <summary>
    /// Gets an argument value as a string.
    /// </summary>
    /// <param name="name">The argument name.</param>
    /// <returns>The argument value.</returns>
    public string GetString(string name)
    {
        return this._arguments.TryGetValue(name, out var value) ? value : string.Empty;
    }

    /// <summary>
    /// Gets an argument value as an integer.
    /// </summary>
    /// <param name="name">The argument name.</param>
    /// <param name="defaultValue">The value to return when the user did not give the argument.</param>
    /// <returns>The parsed integer value.</returns>
    /// <exception cref="CommandException">The user typed something that is not a whole number.</exception>
    public int GetInt(string name, int defaultValue = 0)
    {
        if (!this._arguments.TryGetValue(name, out var value)) return defaultValue;

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
        {
            throw new CommandException($"Invalid {name}: '{value}'. It must be a whole number.");
        }

        return result;
    }

    /// <summary>
    /// Gets an argument value as a float.
    /// </summary>
    /// <param name="name">The argument name.</param>
    /// <param name="defaultValue">The value to return when the user did not give the argument.</param>
    /// <returns>The parsed float value.</returns>
    /// <exception cref="CommandException">The user typed something that is not a number.</exception>
    public float GetFloat(string name, float defaultValue = 0f)
    {
        if (!this._arguments.TryGetValue(name, out var value)) return defaultValue;

        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
        {
            throw new CommandException($"Invalid {name}: '{value}'. It must be a number.");
        }

        return result;
    }

    /// <summary>
    /// Gets an argument value as a boolean.
    /// </summary>
    /// <param name="name">The argument name.</param>
    /// <param name="defaultValue">The value to return when the user did not give the argument.</param>
    /// <returns>The parsed boolean value.</returns>
    /// <exception cref="CommandException">The user typed something that is not on or off.</exception>
    public bool GetBool(string name, bool defaultValue = false)
    {
        if (!this._arguments.TryGetValue(name, out var value))
        {
            return defaultValue;
        }

        return value.ToLowerInvariant() switch
        {
            "true" or "1" or "yes" or "on" => true,
            "false" or "0" or "no" or "off" => false,
            _ => throw new CommandException($"Invalid {name}: '{value}'. It must be on or off.")
        };
    }

    /// <summary>
    /// Tries to get an argument value.
    /// </summary>
    /// <param name="name">The argument name.</param>
    /// <param name="value">The argument value if found.</param>
    /// <returns>True if the argument exists.</returns>
    public bool TryGetArgument(string name, out string value)
    {
        return this._arguments.TryGetValue(name, out value!);
    }

    /// <summary>
    /// Checks if an argument was provided.
    /// </summary>
    /// <param name="name">The argument name.</param>
    /// <returns>True if the argument was provided.</returns>
    public bool HasArgument(string name)
    {
        return this._arguments.ContainsKey(name);
    }

    /// <summary>
    /// Resolves a boolean toggle argument. If the argument is present, parses it as a bool;
    /// otherwise inverts the current value.
    /// </summary>
    /// <param name="argName">The argument name.</param>
    /// <param name="current">The current value to invert if no argument is provided.</param>
    /// <returns>The resolved boolean value.</returns>
    /// <exception cref="CommandException">The user typed something that is not on or off.</exception>
    public bool ResolveToggle(string argName, bool current)
    {
        return this.HasArgument(argName) ? this.GetBool(argName) : !current;
    }
}
