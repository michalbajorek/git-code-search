namespace GitCodeSearch.Tests;

/// <summary>
/// The tests which replace the static <see cref="Model.Settings.Current"/>, they must not run in parallel with others.
/// </summary>
[CollectionDefinition(nameof(SettingsCollection), DisableParallelization = true)]
public class SettingsCollection;
