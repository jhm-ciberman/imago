using System;
using System.Collections.Generic;
using System.Linq;

namespace Imago.DevConsole;

/// <summary>
/// Provides common lists of values for command arguments.
/// </summary>
public static class ConsoleValues
{
    private static readonly ArgumentValue[] _onOff =
    [
        new ArgumentValue("on") { Aliases = ["true", "yes", "1"] },
        new ArgumentValue("off") { Aliases = ["false", "no", "0"] },
    ];

    /// <summary>
    /// Gets the values "on" and "off". The user can also type true/false, yes/no or 1/0.
    /// </summary>
    /// <returns>The values.</returns>
    public static IEnumerable<ArgumentValue> OnOff()
    {
        return _onOff;
    }

    /// <summary>
    /// Creates a fixed list of values.
    /// </summary>
    /// <param name="names">The names of the values, in the order to show them.</param>
    /// <returns>A function that returns the values, to pass to an argument.</returns>
    public static Func<IEnumerable<ArgumentValue>> OneOf(params string[] names)
    {
        var values = names.Select(name => new ArgumentValue(name)).ToArray();
        return () => values;
    }
}
