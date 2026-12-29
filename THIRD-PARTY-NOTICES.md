# Third-party notices

Simple Photo Manager itself is licensed under the [PolyForm Noncommercial License 1.0.0](LICENSE). It uses the components below, each under its own licence. The non-commercial restriction applies only to Simple Photo Manager's own code. It does not change the licences of these components.

Versions are pinned in [`Directory.Packages.props`](Directory.Packages.props) and `global.json`.

## Shipped with the app

| Component | Used for | Licence |
|---|---|---|
| [.NET runtime](https://github.com/dotnet/runtime) | Runtime (self-contained build) | MIT |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) (`Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`) | UI framework | MIT |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | MVVM helpers | MIT |
| [FluentIcons.Avalonia](https://github.com/davidxuang/FluentIcons) | Icons ([Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons), MIT) | MIT |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | Image decoding and drawing ([Skia](https://skia.org/), BSD-3-Clause) | MIT |
| [Magick.NET](https://github.com/dlemstra/Magick.NET) (`Magick.NET-Q8-AnyCPU`) | HEIC, TIFF, RAW previews, writing metadata | Apache-2.0 |
| [MetadataExtractor](https://github.com/drewnoakes/metadata-extractor-dotnet) | Reading EXIF | Apache-2.0 |
| [Microsoft.Extensions.DependencyInjection](https://github.com/dotnet/runtime) | Dependency injection | MIT |

Magick.NET bundles native [ImageMagick](https://imagemagick.org/script/license.php) and the codec libraries it depends on. Each of those has its own licence. See the notice files that ship in the Magick.NET native package and the [Magick.NET repository](https://github.com/dlemstra/Magick.NET).

## Used only to build or test

| Component | Used for | Licence |
|---|---|---|
| [xUnit v3](https://github.com/xunit/xunit), `xunit.runner.visualstudio` | Tests | Apache-2.0 |
| [Microsoft.NET.Test.Sdk](https://github.com/microsoft/vstest) | Test runner | MIT |
| [NSIS](https://nsis.sourceforge.io/) | Windows installer | zlib/libpng and others ([NSIS licence](https://nsis.sourceforge.io/License)) |

The full licence text of each component is in its repository, linked above. Fonts are not bundled: the app uses fonts already installed with Windows (Segoe UI Variable, Cascadia Mono).
