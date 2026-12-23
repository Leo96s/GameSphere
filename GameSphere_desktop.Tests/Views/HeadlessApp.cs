using Avalonia;
using Avalonia.Headless;
using GameSphere_desktop.Tests.Views;

[assembly: AvaloniaTestApplication(typeof(HeadlessApp))]

namespace GameSphere_desktop.Tests.Views;

/// <summary>
/// The styles and fonts of the app, without a screen. The app has no start options, so it opens no window, reads no
/// folder and asks nothing of the system.
/// </summary>
public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure(() => new App())
        .UseSkia()
        .UseHarfBuzz()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
