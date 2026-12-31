using System;

namespace Imago.DevConsole;

/// <summary>
/// The exception to throw when a command can't run because of what the user typed. The console shows its message.
/// </summary>
/// <param name="message">The message to show to the user.</param>
public sealed class CommandException(string message) : Exception(message);
