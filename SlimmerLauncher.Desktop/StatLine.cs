namespace SlimmerLauncher;

/// <summary>A label with its value, as shown in the small fact lists.</summary>
public sealed record StatLine(string Label, string Value, string? Tip = null);
