using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using AdBlocker.Core;

namespace AdBlocker;

/// <summary>A text in XAML: {me:Say home}. A change of language makes the view anew.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class SayExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) => Words.Of(key);
}

public static class Speech
{
    /// <summary>Fonts and direction for the language in use.</summary>
    public static void Dress(FrameworkElement view)
    {
        view.Language = XmlLanguage.GetLanguage(Words.Tag);
        view.FlowDirection = Words.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        NumberSubstitution.SetSubstitution(view, NumberSubstitutionMethod.European);
    }
}
