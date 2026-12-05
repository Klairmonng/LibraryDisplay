using Godot;
using LibraryDisplay.Game.Scene;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// The Manager's look: the Display's evening palette (charcoal, warm cream text, the mood accent) with the bundled
/// fonts (system fallbacks until Sofia Sans / PT Serif are added). Type variations: <c>Heading</c>, <c>Subheading</c>,
/// <c>Muted</c>, <c>Warning</c>, <c>Error</c>, <c>PrimaryButton</c>, <c>DangerButton</c>, <c>NavButton</c>, <c>Card</c>, <c>Sidebar</c>.
/// </summary>
public static class ManagerTheme
{
    public static readonly Color Background = new("#14161B");
    public static readonly Color Panel = new("#1D2027");
    public static readonly Color PanelHover = new("#262A33");
    public static readonly Color Field = new("#262A33");
    public static readonly Color SidebarColor = new("#0F1115");
    public static readonly Color Text = new("#F3E9D6");
    public static readonly Color MutedText = new("#A9A397");
    public static readonly Color WarningText = new("#F2C46D");
    public static readonly Color ErrorText = new("#F08A7E");
    public static readonly Color Danger = new("#8E3B33");

    public const int BaseFontSize = 17;

    public static Theme Build(FontLibrary fonts, Color accent)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        var t = new Theme { DefaultFont = fonts.Sans, DefaultFontSize = BaseFontSize };
        var accentDim = accent with { A = 0.28f };

        // Labels
        t.SetColor("font_color", "Label", Text);
        Variation(t, "Heading", "Label");
        t.SetFont("font", "Heading", fonts.SerifBold);
        t.SetFontSize("font_size", "Heading", 30);
        Variation(t, "Subheading", "Label");
        t.SetFont("font", "Subheading", fonts.SansBold);
        t.SetFontSize("font_size", "Subheading", 19);
        Variation(t, "Muted", "Label");
        t.SetColor("font_color", "Muted", MutedText);
        t.SetFontSize("font_size", "Muted", 15);
        Variation(t, "Warning", "Label");
        t.SetColor("font_color", "Warning", WarningText);
        Variation(t, "Error", "Label");
        t.SetColor("font_color", "Error", ErrorText);

        // Containers
        t.SetStylebox("panel", "PanelContainer", Box(Panel, 8, pad: 14));
        Variation(t, "Sidebar", "PanelContainer");
        t.SetStylebox("panel", "Sidebar", Box(SidebarColor, 0, pad: 14));
        Variation(t, "Card", "PanelContainer");
        t.SetStylebox("panel", "Card", Box(Panel, 8, pad: 10));
        t.SetStylebox("panel", "AcceptDialog", Box(Panel, 0, pad: 16));
        t.SetStylebox("panel", "PopupMenu", Box(Field, 6, accent with { A = 0.5f }, pad: 6));
        t.SetStylebox("hover", "PopupMenu", Box(accentDim, 4, pad: 4));
        t.SetColor("font_color", "PopupMenu", Text);
        t.SetColor("font_hover_color", "PopupMenu", Text);
        t.SetStylebox("panel", "TooltipPanel", Box(Field, 4, pad: 6));
        t.SetColor("font_color", "TooltipLabel", Text);
        t.SetStylebox("panel", "ScrollContainer", new StyleBoxEmpty());
        t.SetConstant("separation", "VBoxContainer", 10);
        t.SetConstant("separation", "HBoxContainer", 10);
        t.SetConstant("h_separation", "GridContainer", 14);
        t.SetConstant("v_separation", "GridContainer", 10);
        t.SetConstant("h_separation", "HFlowContainer", 14);
        t.SetConstant("v_separation", "HFlowContainer", 14);

        // Buttons
        ButtonStyles(t, "Button", Field, PanelHover, accentDim, Text);
        ButtonStyles(t, "OptionButton", Field, PanelHover, accentDim, Text);
        ButtonStyles(t, "ColorPickerButton", Field, PanelHover, accentDim, Text);
        ButtonStyles(t, "MenuButton", Field, PanelHover, accentDim, Text);
        Variation(t, "PrimaryButton", "Button");
        ButtonStyles(t, "PrimaryButton", accent.Darkened(0.35f), accent.Darkened(0.2f), accent.Darkened(0.45f), Colors.White);
        t.SetFont("font", "PrimaryButton", fonts.SansBold);
        Variation(t, "DangerButton", "Button");
        ButtonStyles(t, "DangerButton", Danger, Danger.Lightened(0.15f), Danger.Darkened(0.2f), Colors.White);
        Variation(t, "NavButton", "Button");
        ButtonStyles(t, "NavButton", Colors.Transparent, PanelHover, accentDim, Text, align: true);
        t.SetFontSize("font_size", "NavButton", 19);
        Variation(t, "CardButton", "Button");
        ButtonStyles(t, "CardButton", Panel, PanelHover, accentDim, Text);
        t.SetStylebox("hover", "CardButton", Box(PanelHover, 8, accent, pad: 8));
        t.SetStylebox("normal", "CardButton", Box(Panel, 8, pad: 8));
        t.SetStylebox("pressed", "CardButton", Box(accentDim, 8, accent, pad: 8));
        t.SetStylebox("focus", "CardButton", Box(Colors.Transparent, 8, accent, pad: 8));
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "focus", "disabled" })
        {
            t.SetStylebox(state, "CheckBox", Box(Colors.Transparent, 4, pad: 4));
        }

        t.SetColor("font_color", "CheckBox", Text);
        t.SetColor("font_hover_color", "CheckBox", Text);
        t.SetColor("font_pressed_color", "CheckBox", Text);
        t.SetColor("font_hover_pressed_color", "CheckBox", Text);

        // Text fields
        var field = Box(Field, 6, pad: 10);
        var focus = Box(Field, 6, accent, pad: 10);
        foreach (var type in new[] { "LineEdit", "TextEdit" })
        {
            t.SetStylebox("normal", type, field);
            t.SetStylebox("focus", type, focus);
            t.SetStylebox("read_only", type, Box(Panel, 6, pad: 10));
            t.SetColor("font_color", type, Text);
            t.SetColor("font_readonly_color", type, MutedText);
            t.SetColor("font_placeholder_color", type, Text with { A = 0.38f });
            t.SetColor("caret_color", type, accent);
            t.SetColor("selection_color", type, accentDim);
        }

        // Lists
        foreach (var type in new[] { "ItemList", "Tree" })
        {
            t.SetStylebox("panel", type, Box(Panel, 8, pad: 6));
            t.SetStylebox("focus", type, new StyleBoxEmpty());
            t.SetStylebox("selected", type, Box(accentDim, 4, pad: 2));
            t.SetStylebox("selected_focus", type, Box(accentDim, 4, pad: 2));
            t.SetStylebox("hovered", type, Box(PanelHover, 4, pad: 2));
            t.SetColor("font_color", type, Text);
            t.SetColor("font_selected_color", type, Colors.White);
            t.SetColor("font_hovered_color", type, Text);
            t.SetColor("guide_color", type, Colors.Transparent);
        }

        t.SetConstant("v_separation", "ItemList", 8);
        t.SetConstant("v_separation", "Tree", 8);
        t.SetConstant("h_separation", "Tree", 10);
        t.SetStylebox("title_button_normal", "Tree", Box(SidebarColor, 0, pad: 6));
        t.SetStylebox("title_button_hover", "Tree", Box(SidebarColor, 0, pad: 6));
        t.SetStylebox("title_button_pressed", "Tree", Box(SidebarColor, 0, pad: 6));
        t.SetColor("title_button_color", "Tree", MutedText);
        t.SetFont("title_button_font", "Tree", fonts.SansBold);

        // Slider
        var track = Box(Field, 3, pad: 0);
        track.ContentMarginTop = 4;
        track.ContentMarginBottom = 4;
        t.SetStylebox("slider", "HSlider", track);
        t.SetStylebox("grabber_area", "HSlider", Box(accent.Darkened(0.2f), 3, pad: 0));
        t.SetStylebox("grabber_area_highlight", "HSlider", Box(accent, 3, pad: 0));
        return t;
    }

    public static StyleBoxFlat Box(Color background, int radius, Color? border = null, int pad = 8)
    {
        var box = new StyleBoxFlat
        {
            BgColor = background,
            ContentMarginLeft = pad,
            ContentMarginRight = pad,
            ContentMarginTop = Math.Max(2, pad * 2 / 3),
            ContentMarginBottom = Math.Max(2, pad * 2 / 3),
        };
        box.SetCornerRadiusAll(radius);
        if (border is { } b)
        {
            box.BorderColor = b;
            box.SetBorderWidthAll(2);
        }

        return box;
    }

    private static void Variation(Theme theme, string name, string baseType) => theme.SetTypeVariation(name, baseType);

    private static void ButtonStyles(Theme t, string type, Color normal, Color hover, Color pressed, Color text, bool align = false)
    {
        var pad = align ? 14 : 12;
        t.SetStylebox("normal", type, Box(normal, 6, pad: pad));
        t.SetStylebox("hover", type, Box(hover, 6, pad: pad));
        t.SetStylebox("pressed", type, Box(pressed, 6, pad: pad));
        t.SetStylebox("hover_pressed", type, Box(pressed, 6, pad: pad));
        t.SetStylebox("disabled", type, Box(normal with { A = normal.A * 0.5f }, 6, pad: pad));
        t.SetStylebox("focus", type, new StyleBoxEmpty());
        t.SetColor("font_color", type, text);
        t.SetColor("font_hover_color", type, text);
        t.SetColor("font_pressed_color", type, text);
        t.SetColor("font_hover_pressed_color", type, text);
        t.SetColor("font_focus_color", type, text);
        t.SetColor("font_disabled_color", type, text with { A = 0.4f });
    }
}
