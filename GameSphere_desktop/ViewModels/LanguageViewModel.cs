using GameSphere_desktop.Localization;

namespace GameSphere_desktop.ViewModels;

/// <summary>The choice of language, which is kept for the next time.</summary>
public sealed class LanguageViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly Texts _texts;

    public LanguageViewModel(AppSession session, Texts texts)
    {
        (_session, _texts) = (session, texts);
        texts.PropertyChanged += (_, _) => RaiseAll();
    }

    public bool IsPortuguese
    {
        get => _texts.Language == Language.Portuguese;
        set => Choose(value ? Language.Portuguese : Language.English);
    }

    public bool IsEnglish
    {
        get => !IsPortuguese;
        set => IsPortuguese = !value;
    }

    private void Choose(Language language)
    {
        if (_texts.Language != language)
        {
            _texts.Language = language;
            _session.SetLanguage(Texts.NameOf(language));
        }
    }
}
