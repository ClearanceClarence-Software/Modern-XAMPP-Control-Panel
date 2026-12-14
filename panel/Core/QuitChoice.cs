namespace XamppControl.Core;

/// <summary>What quitting the panel does while modules are running.</summary>
public static class QuitChoice
{
    /// <summary>The question comes up every time.</summary>
    public const string Ask = "ask";

    /// <summary>The modules are stopped, then the panel quits.</summary>
    public const string Stop = "stop";

    /// <summary>The panel quits and the modules keep running.</summary>
    public const string Leave = "leave";

    /// <summary>Every choice, in the order Config lists them.</summary>
    public static readonly string[] All = [Ask, Stop, Leave];

    /// <summary>Makes a value from the settings file one of the three.</summary>
    /// <param name="value">The value as read; may be null in a file from an older version.</param>
    /// <returns>The value when it is a known choice, otherwise <see cref="Ask"/>.</returns>
    public static string Normalize(string? value) =>
        All.FirstOrDefault(choice => string.Equals(choice, value?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Ask;
}
