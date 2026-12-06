using Godot;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Game.Manager;

/// <summary>Small builders so the pages read as layout, not plumbing. All text is plain (no BBCode), spec §8.</summary>
public static class Ui
{
    public static Label Label(string text, string? variation = null, bool wrap = false)
    {
        var label = new Label { Text = text, ThemeTypeVariation = variation ?? string.Empty };
        if (wrap)
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            label.CustomMinimumSize = new Vector2(80, 0);
        }

        return label;
    }

    public static Button Button(string text, Action pressed, string? variation = null)
    {
        var button = new Button { Text = text, ThemeTypeVariation = variation ?? string.Empty, FocusMode = Control.FocusModeEnum.All };
        button.Pressed += pressed;
        return button;
    }

    public static VBoxContainer Column(int separation = 10, params Control[] children)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", separation);
        foreach (var child in children)
        {
            box.AddChild(child);
        }

        return box;
    }

    public static HBoxContainer Row(params Control[] children)
    {
        var box = new HBoxContainer();
        foreach (var child in children)
        {
            box.AddChild(child);
        }

        return box;
    }

    public static Control Spacer(float height = 0, bool expand = false) => new()
    {
        CustomMinimumSize = new Vector2(0, height),
        SizeFlagsHorizontal = expand ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill,
        SizeFlagsVertical = expand ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    public static T Expand<T>(T control)
        where T : Control
    {
        control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return control;
    }

    public static ScrollContainer Scroll(Control content)
    {
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(content);
        return scroll;
    }

    /// <summary>A two-column label | field form.</summary>
    public static GridContainer Form() => new() { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

    public static void AddField(GridContainer form, string label, Control field)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(field);
        var caption = Label(label, "Muted");
        caption.CustomMinimumSize = new Vector2(120, 40); // centred on a one-line field, top-aligned beside tall ones
        caption.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        caption.VerticalAlignment = VerticalAlignment.Center;
        form.AddChild(caption);
        field.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        form.AddChild(field);
    }

    public static OptionButton Options(IEnumerable<(string Text, int Id)> items, int selectedId)
    {
        var options = new OptionButton { FitToLongestItem = false };
        foreach (var (text, id) in items)
        {
            options.AddItem(text, id);
        }

        options.Select(Math.Max(0, options.GetItemIndex(selectedId)));
        return options;
    }

    /// <summary>A cover-shaped placeholder until a thumbnail arrives.</summary>
    public static TextureRect CoverRect(Vector2 size) => new()
    {
        CustomMinimumSize = size,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>Makes every descendant ignore the mouse so a parent button gets the clicks.</summary>
    public static void PassMouseThrough(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);
        foreach (var child in node.GetChildren())
        {
            if (child is Control control)
            {
                control.MouseFilter = Control.MouseFilterEnum.Ignore;
            }

            PassMouseThrough(child);
        }
    }

    public static Rgb ToRgb(this Color color) =>
        new((byte)Math.Clamp(Mathf.RoundToInt(color.R * 255), 0, 255), (byte)Math.Clamp(Mathf.RoundToInt(color.G * 255), 0, 255), (byte)Math.Clamp(Mathf.RoundToInt(color.B * 255), 0, 255));

    /// <summary>A modal yes/no question. <paramref name="onConfirm"/> runs when the owner presses OK.</summary>
    public static void Confirm(Node owner, string title, string text, string okText, Action onConfirm)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var dialog = new ConfirmationDialog
        {
            Title = title,
            DialogText = text,
            OkButtonText = okText,
            DialogAutowrap = true,
            MinSize = new Vector2I(460, 0),
        };
        dialog.GetCancelButton().Text = "Cancel";
        dialog.Confirmed += () =>
        {
            onConfirm();
            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree;
        owner.AddChild(dialog);
        dialog.PopupCentered(new Vector2I(520, 180));
    }
}
