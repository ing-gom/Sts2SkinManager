using System;
using Godot;

namespace Sts2SkinManager.Runtime;

/// <summary>
/// A Godot <see cref="Theme"/> built from the game's OWN UI art, so the overlay reads as part of the
/// character select screen instead of default Godot widgets:
///
/// <code>
///   popup_vertical.png         slate stone slab   (the restart modal's panel)  -> tab panel
///   popup_confirm/cancel.png   green / red ribbon (the modal's Yes / No)       -> Save / Discard
///   checkbox_(un)ticked.png    the settings screen's checkbox                 -> CheckBox icons
///   settings_tiny_left_arrow   the settings dropdown's gold arrow             -> OptionButton arrow
///   kreon_*_glyph_space_one    the game's UI fonts (localized base font)      -> every label/button
/// </code>
///
/// The game tints those textures with <c>shaders/hsv.gdshader</c> per scene (the stone is brown on
/// disk). That tint is baked into the image here once, with the scene's exact parameters, so plain
/// StyleBoxTextures can be used anywhere without a ShaderMaterial on every node.
///
/// Everything is best-effort: if any game resource is missing (renamed on another branch) the
/// affected part falls back to flat colours, and if building fails entirely <see cref="Get"/>
/// returns null and the overlay keeps the stock Godot look.
/// </summary>
internal static class GameUiTheme
{
    // Palette sampled from the game's own scenes (vertical_popup.tscn / settings_dropdown.tscn).
    public static readonly Color Gold = new(0.937f, 0.784f, 0.318f);
    public static readonly Color GoldOutline = new(0.33f, 0.2475f, 0f);
    public static readonly Color Cream = new(1f, 0.965f, 0.886f);
    public static readonly Color Ink = new(0.055f, 0.07f, 0.08f);
    public static readonly Color Slot = new(0.071f, 0.129f, 0.161f);      // dropdown list background
    public static readonly Color SlotHi = new(0.173f, 0.263f, 0.31f);     // dropdown highlight
    public static readonly Color Slate = new(0.16f, 0.235f, 0.275f);
    public static readonly Color Muted = new(0.62f, 0.66f, 0.66f);

    public const string HeaderLabel = "SmHeaderLabel";
    public const string SaveButton = "SmSaveButton";
    public const string DiscardButton = "SmDiscardButton";
    public const string FlatButton = "SmFlatButton";

    private static Theme? _theme;
    private static bool _failed;

    public static Theme? Get()
    {
        if (_theme != null || _failed) return _theme;
        try
        {
            _theme = Build();
        }
        catch (Exception ex)
        {
            _failed = true;
            MainFile.Logger.Warn($"game UI theme unavailable, keeping stock look: {ex.Message}");
        }
        return _theme;
    }

    private static Theme Build()
    {
        var t = new Theme();
        var bold = Load<Font>("res://themes/kreon_bold_glyph_space_one.tres");
        var regular = Load<Font>("res://themes/kreon_regular_glyph_space_one.tres");
        if (regular != null) t.DefaultFont = regular;
        t.DefaultFontSize = 20;

        // ── Label ───────────────────────────────────────────────────────────────────────────────
        t.SetColor("font_color", "Label", Cream);
        t.SetColor("font_shadow_color", "Label", new Color(0, 0, 0, 0.3f));
        t.SetColor("font_outline_color", "Label", Ink);
        t.SetConstant("shadow_offset_x", "Label", 2);
        t.SetConstant("shadow_offset_y", "Label", 2);
        t.SetConstant("outline_size", "Label", 4);

        // Title-style label (the "Skin [char]:" caption) — the modal header's gold + brown outline.
        t.SetTypeVariation(HeaderLabel, "Label");
        if (bold != null) t.SetFont("font", HeaderLabel, bold);
        t.SetFontSize("font_size", HeaderLabel, 24);
        t.SetColor("font_color", HeaderLabel, Gold);
        t.SetColor("font_outline_color", HeaderLabel, GoldOutline);
        t.SetConstant("outline_size", HeaderLabel, 8);

        // ── Button (small square buttons: ✏ ↑ ↓ ✕ and the section toggle) ───────────────────────
        ButtonColors(t, "Button", bold);
        t.SetStylebox("normal", "Button", Flat(Slate, Ink, 2, 5));
        t.SetStylebox("hover", "Button", Flat(SlotHi, Gold, 2, 5));
        t.SetStylebox("pressed", "Button", Flat(Slot, Gold, 2, 5));
        t.SetStylebox("disabled", "Button", Flat(new Color(Slate, 0.55f), new Color(Ink, 0.6f), 2, 5));
        t.SetStylebox("focus", "Button", FocusRing());

        // ── OptionButton: the settings-dropdown look — dark slot, gold text, gold arrow ─────────
        ButtonColors(t, "OptionButton", bold);
        t.SetColor("font_color", "OptionButton", Gold);
        t.SetColor("font_hover_color", "OptionButton", Gold.Lightened(0.15f));
        t.SetFontSize("font_size", "OptionButton", 24);
        t.SetStylebox("normal", "OptionButton", Flat(Slot, Ink, 3, 5, 14));
        t.SetStylebox("hover", "OptionButton", Flat(SlotHi, Gold, 3, 5, 14));
        t.SetStylebox("pressed", "OptionButton", Flat(SlotHi, Gold, 3, 5, 14));
        t.SetStylebox("disabled", "OptionButton", Flat(new Color(Slot, 0.6f), Ink, 3, 5, 14));
        t.SetStylebox("focus", "OptionButton", FocusRing());
        var arrow = DownArrow();
        if (arrow != null) t.SetIcon("arrow", "OptionButton", arrow);
        t.SetConstant("arrow_margin", "OptionButton", 12);

        // Its list.
        t.SetStylebox("panel", "PopupMenu", Flat(Slot, Ink, 3, 4, 6));
        t.SetStylebox("hover", "PopupMenu", Flat(SlotHi, Gold, 1, 3));
        if (bold != null) t.SetFont("font", "PopupMenu", bold);
        t.SetFontSize("font_size", "PopupMenu", 22);
        t.SetColor("font_color", "PopupMenu", Cream);
        t.SetColor("font_hover_color", "PopupMenu", Gold);
        t.SetColor("font_disabled_color", "PopupMenu", Muted);
        t.SetConstant("v_separation", "PopupMenu", 10);
        // The stock radio dots are dark-on-dark here: a gold gem marks the current pick, others get
        // an equally sized blank so the names stay aligned.
        t.SetIcon("radio_checked", "PopupMenu", Dot(16, Gold));
        t.SetIcon("radio_unchecked", "PopupMenu", Dot(16, new Color(0, 0, 0, 0)));
        t.SetIcon("checked", "PopupMenu", Dot(16, Gold));
        t.SetIcon("unchecked", "PopupMenu", Dot(16, new Color(0, 0, 0, 0)));
        t.SetConstant("h_separation", "PopupMenu", 10);

        // ── Save / Discard: the restart modal's own ribbons ─────────────────────────────────────
        Ribbon(t, SaveButton, "popup_confirm_button", 0.75f, 1.2f, 1.1f, bold);
        Ribbon(t, DiscardButton, "popup_cancel_button", 1.0f, 0.75f, 1.2f, bold);

        // ── CheckBox: the settings screen's checkbox art ────────────────────────────────────────
        var on = Scaled(LoadImage("res://images/packed/common_ui/checkbox_ticked.png",
                                  "res://images/atlases/ui_atlas.sprites/checkbox_ticked.tres"), 30, 30);
        var off = Scaled(LoadImage("res://images/packed/common_ui/checkbox_unticked.png",
                                   "res://images/atlases/ui_atlas.sprites/checkbox_unticked.tres"), 30, 30);
        if (on != null && off != null)
        {
            t.SetIcon("checked", "CheckBox", on);
            t.SetIcon("unchecked", "CheckBox", off);
            t.SetIcon("checked_disabled", "CheckBox", on);
            t.SetIcon("unchecked_disabled", "CheckBox", off);
        }
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            t.SetStylebox(s, "CheckBox", new StyleBoxEmpty());
        t.SetStylebox("focus", "CheckBox", new StyleBoxEmpty());

        // ── LineEdit (alias rename) ─────────────────────────────────────────────────────────────
        t.SetStylebox("normal", "LineEdit", Flat(Slot, Ink, 2, 4, 10));
        t.SetStylebox("focus", "LineEdit", Unfilled(Flat(Slot, Gold, 2, 4, 10)));
        t.SetColor("font_color", "LineEdit", Cream);
        t.SetColor("font_placeholder_color", "LineEdit", Muted);
        t.SetColor("caret_color", "LineEdit", Gold);
        t.SetColor("selection_color", "LineEdit", new Color(Gold, 0.35f));

        // ── TabContainer: stone slab body, slate tabs, gold selected caption ────────────────────
        var stone = Stone();
        t.SetStylebox("panel", "TabContainer", (StyleBox?)stone ?? Flat(Slate, Ink, 3, 6, 16));
        t.SetStylebox("tab_selected", "TabContainer", Tab(SlotHi, Gold));
        t.SetStylebox("tab_hovered", "TabContainer", Tab(new Color(SlotHi, 0.85f), Ink));
        t.SetStylebox("tab_unselected", "TabContainer", Tab(new Color(Slot, 0.92f), Ink));
        t.SetStylebox("tab_disabled", "TabContainer", Tab(new Color(Slot, 0.6f), Ink));
        t.SetStylebox("tab_focus", "TabContainer", new StyleBoxEmpty());
        if (bold != null) t.SetFont("font", "TabContainer", bold);
        t.SetFontSize("font_size", "TabContainer", 18);
        t.SetColor("font_selected_color", "TabContainer", Gold);
        t.SetColor("font_hovered_color", "TabContainer", Cream);
        t.SetColor("font_unselected_color", "TabContainer", new Color(Cream, 0.7f));
        t.SetColor("font_outline_color", "TabContainer", Ink);
        t.SetConstant("outline_size", "TabContainer", 4);
        t.SetConstant("side_margin", "TabContainer", 10);

        // ── Scrollbar: the settings dropdown's thin dark track + light train ────────────────────
        t.SetStylebox("scroll", "VScrollBar", Flat(new Color(0, 0, 0, 0.35f), new Color(0, 0, 0, 0), 0, 4, 0, 4));
        t.SetStylebox("grabber", "VScrollBar", Flat(new Color(0.78f, 0.74f, 0.62f, 0.8f), Ink, 1, 4, 0, 4));
        t.SetStylebox("grabber_highlight", "VScrollBar", Flat(Gold, Ink, 1, 4, 0, 4));
        t.SetStylebox("grabber_pressed", "VScrollBar", Flat(Gold, Ink, 1, 4, 0, 4));

        // ── Tooltips ────────────────────────────────────────────────────────────────────────────
        t.SetStylebox("panel", "TooltipPanel", Flat(Slot, Gold, 2, 4, 10));
        t.SetColor("font_color", "TooltipLabel", Cream);
        if (regular != null) t.SetFont("font", "TooltipLabel", regular);
        t.SetFontSize("font_size", "TooltipLabel", 18);

        MainFile.Logger.Info($"game UI theme built (stone={(stone != null)}, fonts={(bold != null && regular != null)}, checkbox={(on != null)}, arrow={(arrow != null)})");
        return t;
    }

    private static StyleBoxTexture? _smallStone;
    private static bool _smallStoneTried;

    /// <summary>The same slab at a third of its size, for the one-row skin selector backdrop.</summary>
    public static StyleBoxTexture? SmallStone()
    {
        if (_smallStoneTried) return _smallStone;
        _smallStoneTried = true;
        try
        {
            var img = LoadImage("res://images/packed/common_ui/popup_vertical.png",
                                "res://images/atlases/ui_atlas.sprites/popup_vertical.tres");
            if (img == null) return null;
            Hsv(img, 0.505f, 1.0f, 0.75f);
            img.Resize(img.GetWidth() / 3, img.GetHeight() / 3, Image.Interpolation.Lanczos);
            _smallStone = new StyleBoxTexture { Texture = ImageTexture.CreateFromImage(img) };
            _smallStone.SetTextureMarginAll(24);
        }
        catch (Exception ex) { MainFile.Logger.Warn($"selector slab unavailable: {ex.Message}"); }
        return _smallStone;
    }

    /// <summary>Hover-preview card: the dropdown list's dark slot with a gold rim and a soft shadow.</summary>
    public static StyleBoxFlat PreviewFrame()
    {
        var sb = Flat(new Color(Slot, 0.96f), Gold, 3, 6);
        sb.ShadowColor = new Color(0, 0, 0, 0.45f);
        sb.ShadowSize = 8;
        return sb;
    }

    /// <summary>A list row: a slightly lighter slate inset on the stone, with the dark ink rim.</summary>
    public static StyleBoxFlat RowStrip()
    {
        var sb = Flat(new Color(SlotHi, 0.55f), new Color(Ink, 0.85f), 2, 5, 0, 0);
        sb.ShadowColor = new Color(0, 0, 0, 0.25f);
        sb.ShadowSize = 2;
        sb.ShadowOffset = new Vector2(0, 2);
        return sb;
    }

    /// <summary>A stylebox for one-off flat buttons (the drag grip) in the same slate material.</summary>
    public static StyleBoxFlat Grip(bool hovered) => Flat(hovered ? SlotHi : Slate, hovered ? Gold : Ink, 2, 5, 2);

    // ── builders ────────────────────────────────────────────────────────────────────────────────

    private static void ButtonColors(Theme t, string type, Font? bold)
    {
        if (bold != null) t.SetFont("font", type, bold);
        t.SetFontSize("font_size", type, 20);
        t.SetColor("font_color", type, Cream);
        t.SetColor("font_hover_color", type, Gold);
        t.SetColor("font_pressed_color", type, Gold);
        t.SetColor("font_hover_pressed_color", type, Gold);
        t.SetColor("font_focus_color", type, Cream);
        t.SetColor("font_disabled_color", type, Muted);
        t.SetColor("font_outline_color", type, Ink);
        t.SetConstant("outline_size", type, 4);
        t.SetColor("icon_normal_color", type, Cream);
        t.SetColor("icon_hover_color", type, Gold);
    }

    private static StyleBoxFlat Flat(Color bg, Color border, int borderW, int radius, int hMargin = 8, int vMargin = 4)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            ContentMarginLeft = hMargin, ContentMarginRight = hMargin,
            ContentMarginTop = vMargin, ContentMarginBottom = vMargin,
            AntiAliasing = true,
        };
        sb.SetBorderWidthAll(borderW);
        sb.SetCornerRadiusAll(radius);
        return sb;
    }

    private static StyleBoxFlat Unfilled(StyleBoxFlat sb)
    {
        sb.DrawCenter = false;
        return sb;
    }

    private static StyleBoxFlat FocusRing() => Unfilled(Flat(new Color(0, 0, 0, 0), new Color(Gold, 0.85f), 2, 5));

    private static StyleBoxFlat Tab(Color bg, Color topBorder)
    {
        var sb = Flat(bg, Ink, 2, 0, 14, 6);
        sb.BorderWidthTop = 3;
        sb.BorderColor = topBorder;
        sb.CornerRadiusTopLeft = 6;
        sb.CornerRadiusTopRight = 6;
        sb.BorderWidthBottom = 0;
        return sb;
    }

    /// <summary>The restart modal's slab at half size, 9-sliced so the chipped rim keeps its shape.</summary>
    private static StyleBoxTexture? Stone()
    {
        var img = LoadImage("res://images/packed/common_ui/popup_vertical.png",
                            "res://images/atlases/ui_atlas.sprites/popup_vertical.tres");
        if (img == null) return null;
        Hsv(img, 0.505f, 1.0f, 0.75f);                       // vertical_popup.tscn's tint
        img.Resize(img.GetWidth() / 2, img.GetHeight() / 2, Image.Interpolation.Lanczos);
        var sb = new StyleBoxTexture { Texture = ImageTexture.CreateFromImage(img) };
        sb.SetTextureMarginAll(34);
        sb.ContentMarginLeft = 22; sb.ContentMarginRight = 22;
        sb.ContentMarginTop = 20; sb.ContentMarginBottom = 22;
        return sb;
    }

    /// <summary>The modal's Yes/No ribbon (dark outline composited underneath, as the scene draws it),
    /// tinted with that button scene's hsv parameters and 9-sliced horizontally so it can widen.</summary>
    private static void Ribbon(Theme t, string variation, string name, float h, float s, float v, Font? bold)
    {
        t.SetTypeVariation(variation, "Button");
        ButtonColors(t, variation, bold);
        t.SetColor("font_hover_color", variation, Cream);
        t.SetColor("font_pressed_color", variation, Cream.Darkened(0.1f));
        t.SetColor("font_hover_pressed_color", variation, Cream);
        t.SetConstant("outline_size", variation, 6);
        t.SetFontSize("font_size", variation, 22);

        var img = LoadImage($"res://images/packed/common_ui/{name}.png", $"res://images/atlases/ui_atlas.sprites/{name}.tres");
        if (img == null)
        {
            var fallback = name.Contains("confirm") ? new Color(0.27f, 0.45f, 0.16f) : new Color(0.6f, 0.2f, 0.18f);
            t.SetStylebox("normal", variation, Flat(fallback, Ink, 3, 4, 16));
            t.SetStylebox("hover", variation, Flat(fallback.Lightened(0.12f), Gold, 3, 4, 16));
            t.SetStylebox("pressed", variation, Flat(fallback.Darkened(0.15f), Gold, 3, 4, 16));
            t.SetStylebox("disabled", variation, Flat(new Color(fallback, 0.45f), Ink, 3, 4, 16));
            t.SetStylebox("focus", variation, FocusRing());
            return;
        }
        Hsv(img, h, s, v);
        var outline = LoadImage($"res://images/compressed_ui/{name}_outline.png", $"res://images/atlases/compressed_atlas.sprites/{name}_outline.tres");
        if (outline != null && outline.GetSize() == img.GetSize())
        {
            // Scene: Outline TextureRect, self_modulate black, modulate alpha 0.5, drawn behind.
            var under = Image.CreateEmpty(img.GetWidth(), img.GetHeight(), false, Image.Format.Rgba8);
            for (int y = 0; y < img.GetHeight(); y++)
            for (int x = 0; x < img.GetWidth(); x++)
            {
                var a = outline.GetPixel(x, y).A * 0.5f;
                under.SetPixel(x, y, new Color(0, 0, 0, a));
            }
            under.BlendRect(img, new Rect2I(Vector2I.Zero, img.GetSize()), Vector2I.Zero);
            img = under;
        }
        const int height = 50;
        img.Resize(Mathf.RoundToInt(img.GetWidth() * height / (float)img.GetHeight()), height, Image.Interpolation.Lanczos);
        var tex = ImageTexture.CreateFromImage(img);

        StyleBoxTexture Box(Color mod)
        {
            var sb = new StyleBoxTexture { Texture = tex, ModulateColor = mod };
            sb.TextureMarginLeft = 26; sb.TextureMarginRight = 26;
            sb.TextureMarginTop = 0; sb.TextureMarginBottom = 0;
            sb.AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Stretch;
            sb.ContentMarginLeft = 22; sb.ContentMarginRight = 22;
            sb.ContentMarginTop = 4; sb.ContentMarginBottom = 9;        // the ribbon's body sits high
            return sb;
        }
        t.SetStylebox("normal", variation, Box(Colors.White));
        t.SetStylebox("hover", variation, Box(new Color(1.15f, 1.15f, 1.15f)));
        t.SetStylebox("pressed", variation, Box(new Color(0.82f, 0.82f, 0.82f)));
        t.SetStylebox("hover_pressed", variation, Box(new Color(0.9f, 0.9f, 0.9f)));
        t.SetStylebox("disabled", variation, Box(new Color(0.7f, 0.7f, 0.7f, 0.85f)));
        t.SetStylebox("focus", variation, new StyleBoxEmpty());
    }

    /// <summary>A small diamond gem (ink rim) — drawn, since the game has no bare bullet sprite.</summary>
    private static ImageTexture Dot(int size, Color fill)
    {
        var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        float c = (size - 1) / 2f, r = size / 2f - 1.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Mathf.Abs(x - c) + Mathf.Abs(y - c);          // diamond distance
            if (fill.A <= 0f || d > r) { img.SetPixel(x, y, new Color(0, 0, 0, 0)); continue; }
            float edge = Mathf.Clamp(r - d, 0f, 1f);
            var col = d > r - 2f ? Ink : (x + y < 2 * c - 1 ? fill.Lightened(0.35f) : fill);
            img.SetPixel(x, y, new Color(col, edge));
        }
        return ImageTexture.CreateFromImage(img);
    }

    private static ImageTexture? DownArrow()
    {
        var img = LoadImage("res://images/packed/common_ui/settings_tiny_left_arrow.png", null);
        if (img == null) return null;
        img.Rotate90(ClockDirection.Counterclockwise);       // the settings dropdown rotates it -90°
        return Scaled(img, 22, 22);
    }

    private static ImageTexture? Scaled(Image? img, int w, int h)
    {
        if (img == null) return null;
        img.Resize(w, h, Image.Interpolation.Lanczos);
        return ImageTexture.CreateFromImage(img);
    }

    private static T? Load<T>(string path) where T : Resource
    {
        try { return ResourceLoader.Exists(path) ? ResourceLoader.Load<T>(path) : null; }
        catch { return null; }
    }

    /// <summary>A CPU-side RGBA8 copy of a game texture (packed path first, atlas sprite second).</summary>
    private static Image? LoadImage(string path, string? fallbackPath)
    {
        foreach (var p in new[] { path, fallbackPath })
        {
            if (p == null) continue;
            var tex = Load<Texture2D>(p);
            var img = tex?.GetImage();
            if (img == null || img.IsEmpty()) continue;
            if (img.IsCompressed()) img.Decompress();
            if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
            return img;
        }
        return null;
    }

    /// <summary>CPU port of <c>res://shaders/hsv.gdshader</c> (YIQ hue rotation, chroma scale, value
    /// scale), so a baked texture looks exactly like the game's tinted TextureRect.</summary>
    private static void Hsv(Image img, float h, float s, float v)
    {
        float hue = (1f - h) * Mathf.Tau, c = Mathf.Cos(hue), sn = Mathf.Sin(hue);
        var data = img.GetData();
        for (int i = 0; i < data.Length; i += 4)
        {
            float r = data[i] / 255f, g = data[i + 1] / 255f, b = data[i + 2] / 255f;
            float y = 0.2989f * r + 0.5870f * g + 0.1140f * b;
            float iq = 0.5959f * r - 0.2774f * g - 0.3216f * b;
            float q = 0.2115f * r - 0.5229f * g + 0.3114f * b;
            // row-vector * hue_shift (GLSL `col *= m`), then chroma scale, then value scale
            float i2 = (iq * c - q * sn) * s * v;
            float q2 = (iq * sn + q * c) * s * v;
            y *= v;
            data[i] = ToByte(y + 0.956f * i2 + 0.621f * q2);
            data[i + 1] = ToByte(y - 0.272f * i2 - 0.647f * q2);
            data[i + 2] = ToByte(y - 1.106f * i2 + 1.703f * q2);
        }
        img.SetData(img.GetWidth(), img.GetHeight(), false, Image.Format.Rgba8, data);
    }

    private static byte ToByte(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255);
}
