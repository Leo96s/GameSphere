using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

internal static class FailureTexts
{
    /// <summary>Why the games were not sent, and what happens now.</summary>
    public static string Failure(this Texts texts, ApiFailure failure) => texts[failure switch
    {
        ApiFailure.Offline => TextKey.FailureOffline,
        ApiFailure.Limited => TextKey.FailureLimited,
        ApiFailure.Rejected => TextKey.FailureRejected,
        _ => TextKey.FailureServer,
    }];
}
