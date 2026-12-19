using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Windows;

[assembly: InternalsVisibleTo("GitCodeSearch.Tests")]

// for the analyzer (CA1416); the one generated for net10.0-windows, Windows 7, is turned off in the project
[assembly: SupportedOSPlatform("windows10.0")]

[assembly: ThemeInfo(
    ResourceDictionaryLocation.None, //where theme specific resource dictionaries are located
                                     //(used if a resource is not found in the page,
                                     // or application resource dictionaries)
    ResourceDictionaryLocation.SourceAssembly //where the generic resource dictionary is located
                                              //(used if a resource is not found in the page,
                                              // app, or any theme specific resource dictionaries)
)]
