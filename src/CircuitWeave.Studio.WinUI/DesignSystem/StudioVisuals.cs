using Microsoft.UI.Reactor;
using CircuitWeave.Studio.WinUI.Accessibility;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.DesignSystem;

/// <summary>
/// Fluent presentation only. A trust badge cannot assert independent hardware
/// verification. Icons are decorative; each state has one accessible text label.
/// </summary>
internal static class StudioVisuals
{
    public static Element Status(StudioDisplayStatus state, bool russian = false)
    {
        StudioStatusSpec info = StudioStatusSemantics.Describe(state);
        string label = russian ? info.Russian : info.English;
        string meaning = russian ? Ux14ShellText.StatusMeaning(state) : info.Definition;
        ThemeRef ink = info.Tone switch
        {
            StudioStatusTone.Caution => Theme.SystemCaution,
            StudioStatusTone.Critical => Theme.SystemCritical,
            StudioStatusTone.Information => Theme.SystemAttention,
            _ => Theme.PrimaryText
        };
        return HStack(StudioDesignTokens.RowGap(StudioDensity.Compact),
            TextBlock(info.FluentGlyph).FontFamily(StudioDesignTokens.IconsFont)
                .FontSize(StudioDesignTokens.BodyFontSize)
                .Foreground(ink).AccessibilityHidden(),
            TextBlock(label).SemiBold().FontSize(StudioDesignTokens.BodyFontSize)
                .Foreground(Theme.PrimaryText).ToolTip(meaning)
                .AutomationName(label + ". " + meaning).HelpText(meaning));
    }

    public static Element ViewHeader(string title, string source,
        StudioDisplayStatus state, bool russian = false, params Element[] contextActions)
    {
        return VStack(StudioDesignTokens.RowGap(StudioDensity.Balanced),
            Heading(title).FontFamily(StudioDesignTokens.ShellFont)
                .FontSize(StudioDesignTokens.HeaderFontSize),
            Status(state, russian),
            TextBlock((russian ? "Источник: " : "Source: ") +
                (string.IsNullOrWhiteSpace(source) ? (russian ? "не указан" : "not supplied") : source))
                .Foreground(Theme.SecondaryText).FontSize(StudioDesignTokens.PropertyFontSize),
            contextActions.Length == 0 ? Empty() : ContextualToolbar(title, contextActions))
            .Padding(StudioDesignTokens.Space(StudioDensity.Compact));
    }

    public static Element EmptyState(StudioDisplayStatus state, string title, string explanation)
    {
        return Border(VStack(StudioDesignTokens.RowGap(StudioDensity.Comfortable),
            Status(state),
            TextBlock(title).Bold().FontSize(StudioDesignTokens.SectionFontSize),
            TextBlock(explanation).FontSize(StudioDesignTokens.BodyFontSize)
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)))
            .Background(Theme.CardBackground)
            .WithBorder(Theme.CardStroke, 1)
            .CornerRadius(StudioDesignTokens.CornerRadius)
            .Padding(StudioDesignTokens.Space(StudioDensity.Comfortable));
    }

    public static Element SectionHeader(string label, StudioDisplayStatus? state = null)
    {
        return HStack(8,
            TextBlock(label).SemiBold().FontFamily(StudioDesignTokens.ShellFont)
                .FontSize(StudioDesignTokens.SectionFontSize),
            state is null ? Empty() : Status(state.Value));
    }

    public static Element Property(string label, string? value, bool identifier = false)
    {
        return HStack(8,
            TextBlock(label + ":").FontSize(StudioDesignTokens.PropertyFontSize)
                .Foreground(Theme.SecondaryText),
            TextBlock(string.IsNullOrWhiteSpace(value) ? "Not supplied" : value)
                .FontFamily(identifier ? StudioDesignTokens.CodeFont : StudioDesignTokens.ShellFont)
                .FontSize(StudioDesignTokens.PropertyFontSize)
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap));
    }

    public static Element ContextualToolbar(string context, params Element[] actions)
    {
        return Border(VStack(6,
            TextBlock(context + " · read-only controls").FontSize(StudioDesignTokens.PropertyFontSize)
                .Foreground(Theme.SecondaryText),
            HStack(StudioDesignTokens.RowGap(StudioDensity.Balanced), actions)))
            .Background(Theme.LayerFill)
            .CornerRadius(StudioDesignTokens.SmallCornerRadius).Padding(8);
    }

    public static Element ToolBoundary(string category)
    {
        return Border(VStack(6,
            SectionHeader(category, StudioDisplayStatus.Unqualified),
            TextBlock("Tool configuration/receipts are not independent hardware proof. Opening this view does not launch a tool; explicit actions remain subject to pinned runtime, consent and native security gates.")
                .FontSize(StudioDesignTokens.PropertyFontSize)
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)))
            .Background(Theme.CardBackground)
            .WithBorder(Theme.CardStroke, 1).CornerRadius(StudioDesignTokens.CornerRadius)
            .Padding(10);
    }

    public static Element Loading(string text, bool reduceMotion = false)
    {
        // UI preference suppresses Studio's indeterminate progress animation;
        // the accepted workspace and the plain-text announcement stay visible.
        if (reduceMotion)
            return TextBlock(text).FontSize(StudioDesignTokens.BodyFontSize)
                .AutomationName(text + ". Reduced motion; loading, previous snapshot retained.");
        return HStack(10,
            ProgressIndeterminate().Width(120),
            TextBlock(text).FontSize(StudioDesignTokens.BodyFontSize)
                .AutomationName(text));
    }

    // Native Fluent glyphs; decorative only, with explicit accessible button name.
    public static Element IconAction(string fluentGlyph, string label, Action activate)
    {
        return Button(HStack(8,
            TextBlock(fluentGlyph).FontFamily(StudioDesignTokens.IconsFont)
                .FontSize(StudioDesignTokens.BodyFontSize).AccessibilityHidden(),
            TextBlock(label).FontSize(StudioDesignTokens.BodyFontSize)), activate)
            .AutomationName(label)
            .MinHeight(StudioDesignTokens.MinimumTouchTarget);
    }

    public static Element SelectedNodeAction(string name, bool selected, Action activate)
    {
        ButtonElement action = Button((selected ? "Selected · " : "") + name, activate)
            .MinHeight(StudioDesignTokens.MinimumTouchTarget)
            .AutomationName((selected ? "Selected node. " : "Select node. ") + name)
            .ToolTip("Navigation within the accepted snapshot; not a verification result.");
        return selected ? action.WithBorder(Theme.Accent, 2) : action;
    }
}
