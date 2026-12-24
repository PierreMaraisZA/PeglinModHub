using System;
using System.Collections.Generic;
using System.Linq;
using PeglinModHub.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PeglinModHub
{
    /// <summary>
    /// Builds the Mods screen's pieces from the main menu's own art and font. The art is borrowed from the running game,
    /// so none is shipped with the mod; anything that can't be found is drawn as a plain colour instead.
    /// </summary>
    internal sealed class Ui
    {
        internal static readonly Color Ink = Hex(0x33222a);
        internal static readonly Color Brown = Hex(0x7a4a2c);
        internal static readonly Color Faded = Hex(0x8a5a2c);
        internal static readonly Color Leaf = Hex(0x3f6b22);
        internal static readonly Color Warning = Hex(0x9e2a1f);
        internal static readonly Color Page = Hex(0xfcd189);

        // Sizes for Peglin's own font, at 1920 x 1080. PeglinFonts matches its fonts' letters to that font.
        internal const float TitleSize = 108f, HeadingSize = 66f, NameSize = 63f, TextSize = 50f;

        /// <summary>The game's font leaves a lot of room between lines.</summary>
        private const float LineSpacing = -26f;

        internal enum Look
        {
            Green,
            Brown,
            Gold,
            Red
        }

        /// <summary>One of the game's sprites: how it stretches, how big its pixels are drawn, and any change of colour.</summary>
        private sealed class Art
        {
            public string Sprite;
            public Vector4 Border; // left, bottom, right, top; a paper's has to take in its corners' curls, or half of one is repeated
            public float Scale;
            public Vector3 Tint = Vector3.one;
            public Color Plain;
        }

        private static readonly Art Scroll = new Art { Sprite = "Notice_Relic", Border = new Vector4(12, 20, 12, 34), Scale = 4.2f, Plain = Hex(0xf0b867) };
        private static readonly Art Note = new Art { Sprite = "Notice_StatusEffectTooltip", Border = new Vector4(12, 12, 12, 13), Scale = 6f, Plain = Hex(0xf0b867) };
        private static readonly Art Strip = new Art { Sprite = "achievement_scroll", Border = new Vector4(14, 6, 14, 6), Scale = 3f, Tint = new Vector3(1.05f, 1.13f, 1.24f), Plain = Page };
        private static readonly Art Leaves = new Art { Sprite = "ForestBackground", Scale = 4.5f, Plain = Hex(0x141a2a) };
        private static readonly Art Gilt = new Art { Sprite = "achievement_frame", Plain = new Color(0, 0, 0, 0) };

        private static readonly Dictionary<Look, Art> Buttons = new Dictionary<Look, Art>
        {
            [Look.Green] = new Art { Sprite = "greenbutton", Border = new Vector4(3, 4, 3, 4), Scale = 4.5f, Plain = Hex(0x4b692f) },
            [Look.Brown] = new Art { Sprite = "brownbutton", Border = new Vector4(3, 4, 3, 4), Scale = 4.5f, Plain = Hex(0x7d4b35) },
            [Look.Gold] = new Art { Sprite = "whitebutton_0", Border = new Vector4(3, 4, 3, 4), Scale = 4.5f, Tint = new Vector3(1.12f, 0.72f, 0.08f), Plain = Hex(0xd99010) },
            [Look.Red] = new Art { Sprite = "whitebutton_0", Border = new Vector4(3, 4, 3, 4), Scale = 4.5f, Tint = new Vector3(0.98f, 0.22f, 0.18f), Plain = Hex(0xbe2b23) }
        };

        // Kept for the session, so opening the screen again makes no more copies.
        private static readonly Dictionary<Art, Sprite> Made = new Dictionary<Art, Sprite>();

        private readonly Dictionary<string, Sprite> _game = new Dictionary<string, Sprite>();
        private readonly TMP_FontAsset _font;

        internal Ui()
        {
            foreach (Sprite s in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (s != null && s.texture != null && !_game.ContainsKey(s.name)) _game[s.name] = s;
            }
            // The game has a Silver for each language too, such as "Silver SDF-ko-lfs", with different spacing.
            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            _font = fonts.FirstOrDefault(f => f.name == "Silver SDF-lfs") ?? fonts.FirstOrDefault(f => f.name.StartsWith("Silver", StringComparison.Ordinal) && f.name.IndexOf("outline", StringComparison.OrdinalIgnoreCase) < 0)
                ?? Resources.FindObjectsOfTypeAll<TMP_Text>().Select(t => t.font).FirstOrDefault(f => f != null);
            List<string> plain = new[] { Scroll, Note, Strip, Leaves, Gilt }.Concat(Buttons.Values).Where(a => Get(a) == null).Select(a => a.Sprite).Distinct().ToList();
            Plugin.Log.LogInfo($"Mods screen look: font {(_font != null ? _font.name : "default")}, game art missing: {(plain.Count > 0 ? string.Join(", ", plain) : "none")}.");
        }

        private static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        // ---- the game's art ----

        private Sprite Get(Art art)
        {
            if (Made.TryGetValue(art, out Sprite made)) return made;
            if (!_game.TryGetValue(art.Sprite, out Sprite source)) return null;
            try
            {
                return Made[art] = Copy(source, art);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't use the game's {art.Sprite}: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// A copy with its own borders and colour. The game's textures can't be read directly, so this goes through the
        /// graphics card.
        /// </summary>
        private static Sprite Copy(Sprite source, Art art)
        {
            Rect r = source.textureRect;
            int width = (int)r.width, height = (int)r.height;
            Texture texture = source.texture;
            RenderTexture target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture before = RenderTexture.active;
            var copy = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            try
            {
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                copy.ReadPixels(new Rect((int)r.x, (int)r.y, width, height), 0, 0);
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(target);
            }
            if (art.Tint != Vector3.one)
            {
                Color[] pixels = copy.GetPixels();
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color c = pixels[i];
                    pixels[i] = new Color(Mathf.Min(1, c.r * art.Tint.x), Mathf.Min(1, c.g * art.Tint.y), Mathf.Min(1, c.b * art.Tint.z), c.a);
                }
                copy.SetPixels(pixels);
            }
            return ToSprite(copy, art.Border);
        }

        /// <summary>Finishes a texture drawn here, and makes a sprite of all of it.</summary>
        private static Sprite ToSprite(Texture2D texture, Vector4 border = default)
        {
            texture.filterMode = FilterMode.Point;
            texture.hideFlags = HideFlags.HideAndDontSave;
            texture.Apply();
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private Image Draw(RectTransform rect, Art art)
        {
            Sprite sprite = Get(art);
            Image image = Box(rect, sprite != null ? Color.white : art.Plain);
            if (sprite == null) return image;
            image.sprite = sprite;
            image.type = art.Border != Vector4.zero ? Image.Type.Sliced : art.Scale > 0 ? Image.Type.Tiled : Image.Type.Simple;
            if (art.Scale > 0) image.pixelsPerUnitMultiplier = 1f / art.Scale;
            return image;
        }

        internal Image Background(RectTransform rect) => Draw(rect, Leaves);

        internal Image ScrollPanel(RectTransform rect) => Paper(rect, Scroll);

        internal Image NotePanel(RectTransform rect) => Paper(rect, Note);

        private static readonly Dictionary<Art, Sprite> Papers = new Dictionary<Art, Sprite>();

        /// <summary>
        /// A sheet of paper this size, or resized to it. Its torn edges are repeated rather than stretched, so their pixels
        /// match everything else's.
        /// </summary>
        private Image Paper(RectTransform rect, Art art)
        {
            Image image = rect.GetComponent<Image>();
            if (image == null) image = Box(rect, art.Plain);
            Sprite source = Get(art);
            if (source == null) return image;
            int width = Mathf.Max(1, Mathf.RoundToInt(rect.sizeDelta.x / art.Scale)), height = Mathf.Max(1, Mathf.RoundToInt(rect.sizeDelta.y / art.Scale));
            if (!Papers.TryGetValue(art, out Sprite paper) || paper == null || paper.texture.width != width || paper.texture.height != height)
            {
                if (paper != null)
                {
                    UnityEngine.Object.Destroy(paper.texture);
                    UnityEngine.Object.Destroy(paper);
                }
                Texture2D from = source.texture;
                Color32[] old = from.GetPixels32();
                var pixels = new Color32[width * height];
                for (int y = 0; y < height; y++)
                {
                    int row = PaperMap.Source(y, height, from.height, (int)art.Border.y, (int)art.Border.w) * from.width;
                    for (int x = 0; x < width; x++) pixels[y * width + x] = old[row + PaperMap.Source(x, width, from.width, (int)art.Border.x, (int)art.Border.z)];
                }
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.SetPixels32(pixels);
                Papers[art] = paper = ToSprite(texture);
            }
            image.color = Color.white;
            image.sprite = paper;
            image.type = Image.Type.Simple;
            return image;
        }

        /// <summary>A gold frame, and the picture inside it to fill in later.</summary>
        internal RawImage Frame(RectTransform rect, string initial)
        {
            float inset = rect.sizeDelta.x / 8f;
            Box(Fill(Rect("Back", rect), inset, inset, inset, inset), Ink).raycastTarget = false;
            Text(Fill(Rect("Initial", rect)), initial, NameSize, Page, TextAlignmentOptions.Capline);
            var picture = Fill(Rect("Picture", rect), inset, inset, inset, inset).gameObject.AddComponent<RawImage>();
            picture.raycastTarget = false;
            picture.enabled = false;
            Draw(Fill(Rect("Gilt", rect)), Gilt).raycastTarget = false;
            return picture;
        }

        // ---- pieces ----

        internal static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Stretches over its parent, leaving these gaps at each side.</summary>
        internal static RectTransform Fill(RectTransform rect, float left = 0, float right = 0, float top = 0, float bottom = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        /// <summary>A fixed size, placed from one point of the parent (0,0 is bottom left, 1,1 top right).</summary>
        internal static RectTransform Place(RectTransform rect, Vector2 from, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = from;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        /// <summary>As wide as the parent less the gaps, this far down it.</summary>
        internal static RectTransform Across(RectTransform rect, float left, float right, float top, float height)
        {
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1);
            rect.offsetMin = new Vector2(left, -top - height);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        internal static Image Box(RectTransform rect, Color colour)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = colour;
            return image;
        }

        internal TMP_Text Text(RectTransform rect, string text, float size, Color colour, TextAlignmentOptions align = TextAlignmentOptions.CaplineLeft)
        {
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null) label.font = _font;
            // Names and descriptions come from Thunderstore, so tags in them are shown as typed.
            label.richText = false;
            label.fontSize = size;
            label.color = colour;
            label.alignment = align;
            label.lineSpacing = LineSpacing;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            // A line taller than its box isn't drawn at all, and fonts differ in height, so single lines get room to spare.
            // The label itself grows, by the same above and below: a margin would move this kind of text down.
            if (((int)align & (int)VerticalAlignmentOptions.Capline) != 0)
            {
                rect.offsetMin -= new Vector2(0, size);
                rect.offsetMax += new Vector2(0, size);
            }
            label.text = Drawable(label, text);
            return label;
        }

        /// <summary>Moves a label along its line, leaving its height alone.</summary>
        internal static void Along(TMP_Text label, float x, float width)
        {
            RectTransform rect = label.rectTransform;
            rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
            rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
        }

        internal static void Lift(TMP_Text label, float by) => label.rectTransform.anchoredPosition += new Vector2(0, by);

        /// <summary>
        /// The top and bottom of the letters themselves, measured from the top of the row they're on, so they can be lined
        /// up whatever the font; fonts leave very different amounts of space around them. False if nothing is drawn.
        /// </summary>
        internal static bool Letters(TMP_Text label, out float top, out float bottom)
        {
            top = float.MinValue;
            bottom = float.MaxValue;
            label.ForceMeshUpdate(true);
            TMP_TextInfo info = label.textInfo;
            for (int i = 0; i < info.characterCount; i++)
            {
                TMP_CharacterInfo c = info.characterInfo[i];
                if (!c.isVisible || c.textElement?.glyph == null) continue;
                float high = c.baseLine + c.textElement.glyph.metrics.horizontalBearingY * c.scale;
                top = Mathf.Max(top, high);
                bottom = Mathf.Min(bottom, high - c.textElement.glyph.metrics.height * c.scale);
            }
            if (top < bottom) return false;
            float offset = label.rectTransform.localPosition.y - ((RectTransform)label.transform.parent).rect.yMax;
            top += offset;
            bottom += offset;
            return true;
        }

        /// <summary>Spaces a description's lines to go with the name above it, and cuts it short after the second.</summary>
        internal static void TwoLines(TMP_Text label, float height, float nameHeight)
        {
            label.ForceMeshUpdate(true);
            TMP_TextInfo info = label.textInfo;
            if (info.lineCount < 2) return;
            float natural = info.lineInfo[0].baseline - info.lineInfo[1].baseline, line = info.lineInfo[0].ascender - info.lineInfo[0].descender;
            float below = Mathf.Max(0, -label.font.faceInfo.descentLine * label.fontSize / label.font.faceInfo.pointSize * label.font.faceInfo.scale) * 0.8f;
            float pitch = RowText.LinePitch(height, nameHeight, below, natural);
            label.lineSpacing += (pitch - natural) / (label.fontSize * 0.01f);
            // Room for two lines but not a third.
            label.rectTransform.sizeDelta = new Vector2(label.rectTransform.sizeDelta.x, line + pitch * 1.5f);
        }

        /// <summary>A label whose text shrinks to fit.</summary>
        internal TMP_Text Fitted(RectTransform rect, string text, float size, Color colour, TextAlignmentOptions align = TextAlignmentOptions.CaplineLeft)
        {
            TMP_Text label = Text(rect, text, size, colour, align);
            label.enableAutoSizing = true;
            label.fontSizeMin = size * 0.55f;
            label.fontSizeMax = size;
            return label;
        }

        /// <summary>Leaves out what the font can't draw, such as emoji, instead of showing empty boxes.</summary>
        internal static string Drawable(TMP_Text label, string text)
        {
            if (string.IsNullOrEmpty(text) || label.font == null || text.All(c => c < 127)) return text ?? "";
            return Known(label, text).Trim();
        }

        private static string Known(TMP_Text label, string text) => label.font == null ? text
            : new string(text.Where(c => c < 127 || (!char.IsSurrogate(c) && label.font.HasCharacter(c, true, true))).ToArray());

        /// <summary>Shows text with its links underlined in green. The rest still shows any tags in it as typed.</summary>
        internal static void ShowLinks(TMP_Text label, string text, List<TextLink> links)
        {
            string Typed(int from, int to) => Known(label, text.Substring(from, to - from)).Replace("<", "<noparse><</noparse>");

            var tagged = new System.Text.StringBuilder();
            int done = 0;
            for (int i = 0; i < links.Count; i++)
            {
                TextLink link = links[i];
                tagged.Append(Typed(done, link.Start)).Append("<link=\"").Append(i).Append("\"><color=#").Append(ColorUtility.ToHtmlStringRGB(Leaf)).Append("><u>");
                done = link.Start + link.Length;
                tagged.Append(Typed(link.Start, done)).Append("</u></color></link>");
            }
            label.richText = true;
            label.text = tagged.Append(Typed(done, text.Length)).ToString();
        }

        /// <summary>Lays a button over each link in a label, one for each line it's on; returns them in order.</summary>
        internal static List<Selectable> LinkButtons(TMP_Text label, string id, List<TextLink> links, Action<string> onClick)
        {
            var buttons = new List<Selectable>();
            label.ForceMeshUpdate(true);
            TMP_TextInfo info = label.textInfo;
            for (int i = 0; i < info.linkCount; i++)
            {
                TMP_LinkInfo place = info.linkInfo[i];
                if (!int.TryParse(place.GetLinkID(), out int number) || number < 0 || number >= links.Count) continue;
                string address = links[number].Address;
                int last = Mathf.Min(place.linkTextfirstCharacterIndex + place.linkTextLength, info.characterCount);
                for (int from = place.linkTextfirstCharacterIndex, to; from < last; from = to)
                {
                    int line = info.characterInfo[from].lineNumber;
                    for (to = from + 1; to < last && info.characterInfo[to].lineNumber == line;) to++;
                    float left = info.characterInfo[from].origin, right = info.characterInfo[to - 1].xAdvance;
                    float top = info.lineInfo[line].ascender, bottom = info.lineInfo[line].descender;
                    RectTransform rect = Place(Rect(id + buttons.Count, label.transform), new Vector2(0, 1), left - 4, top + 2, right - left + 8, top - bottom + 4);
                    buttons.Add(ShadedButton(rect, () => onClick(address)));
                }
            }
            return buttons;
        }

        internal Button Button(RectTransform rect, string text, Look look, Action onClick, float size = TextSize)
        {
            Button button = Clickable(rect, Draw(rect, Buttons[look]), onClick);
            Fitted(Fill(Rect("Label", rect), 14, 14, 2, 12), text, size, Color.white, TextAlignmentOptions.Capline);
            return button;
        }

        /// <summary>A round button for a single character. The game has no round one to borrow, so it's drawn here.</summary>
        internal Button RoundButton(RectTransform rect, string text, Action onClick)
        {
            Image image = Box(rect, Color.white);
            image.sprite = Circle();
            Button button = Clickable(rect, image, onClick);
            Text(Fill(Rect("Label", rect), 0, 0, 0, 4), text, NameSize, Color.white, TextAlignmentOptions.Capline);
            return button;
        }

        private static Sprite _circle;

        private static Sprite Circle()
        {
            if (_circle != null) return _circle;
            const int size = 16;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color fill = Hex(0x7d4b35), shine = Hex(0xa9694a);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 7.5f, dy = y - 7.5f, distance = Mathf.Sqrt(dx * dx + dy * dy);
                    texture.SetPixel(x, y, distance > 8f ? Color.clear : distance > 6.6f ? Ink : distance > 5.4f && dy > 2 ? shine : fill);
                }
            }
            return _circle = ToSprite(texture);
        }

        /// <summary>A mod's strip of parchment, which opens when clicked.</summary>
        internal Button RowButton(RectTransform rect, Action onClick) => Clickable(rect, Draw(rect, Strip), onClick);

        private static Button Clickable(RectTransform rect, Image image, Action onClick)
        {
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colours = button.colors;
            colours.fadeDuration = 0; // or every redraw starts with a flash of the wrong colour
            colours.normalColor = new Color(0.95f, 0.95f, 0.95f);
            colours.highlightedColor = colours.selectedColor = Color.white;
            colours.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            button.colors = colours;
            button.onClick.AddListener(() => onClick());
            AddOutline(rect);
            return button;
        }

        /// <summary>Shown while it's selected, so a controller player can always see where they are.</summary>
        private static void AddOutline(RectTransform rect)
        {
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = Ink;
            outline.effectDistance = new Vector2(4f, -4f);
            outline.enabled = false;
        }

        /// <summary>A picture with a thin edge, which can be clicked.</summary>
        internal static Button PictureButton(RectTransform rect, Picture picture, Action onClick)
        {
            Button button = Clickable(rect, Box(rect, Ink), onClick);
            Box(Fill(Rect("Back", rect), 4, 4, 4, 4), Page).raycastTarget = false; // seen through any clear parts
            RectTransform inside = Fill(Rect("Picture", rect), 4, 4, 4, 4);
            var image = inside.gameObject.AddComponent<RawImage>();
            image.texture = picture.Texture;
            image.raycastTarget = false;
            inside.gameObject.AddComponent<PicturePlayer>().Picture = picture;
            return button;
        }

        /// <summary>A word that can be clicked, for choices that aren't worth a whole button.</summary>
        /// <remarks>It becomes as wide as the word needs, whatever the font.</remarks>
        internal Button Word(RectTransform rect, string text, bool chosen, Action onClick)
        {
            Button button = ShadedButton(rect, onClick);
            TMP_Text label = Text(Fill(Rect("Label", rect)), text, TextSize, chosen ? Ink : Faded, TextAlignmentOptions.Capline);
            rect.sizeDelta = new Vector2(label.GetPreferredValues(label.text).x + 32, rect.sizeDelta.y);
            return button;
        }

        /// <summary>A button that can't be seen until it's pointed at or selected, and is then a light shade.</summary>
        private static Button ShadedButton(RectTransform rect, Action onClick)
        {
            Image shade = Box(rect, new Color(Ink.r, Ink.g, Ink.b, 0.14f));
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = shade;
            ColorBlock colours = button.colors;
            colours.fadeDuration = 0;
            colours.normalColor = new Color(1, 1, 1, 0);
            colours.highlightedColor = colours.selectedColor = colours.pressedColor = Color.white;
            button.colors = colours;
            button.onClick.AddListener(() => onClick());
            return button;
        }

        internal TMP_InputField Input(RectTransform rect, string hint, Action<string> onChange)
        {
            var input = Field<TMP_InputField>(rect, hint);
            input.characterLimit = 60;
            input.restoreOriginalTextOnEscape = false;
            // Reached with the mouse only: typing needs a keyboard, and arrow keys must not leave the box mid-word.
            input.navigation = new Navigation { mode = Navigation.Mode.None };
            input.onValueChanged.AddListener(value => onChange(value));
            return input;
        }

        /// <summary>A box for changing a setting's value. Esc puts back what was there.</summary>
        internal SettingField SettingField(RectTransform rect, string value)
        {
            var input = Field<SettingField>(rect, "");
            input.SetTextWithoutNotify(value);
            AddOutline(rect);
            return input;
        }

        private T Field<T>(RectTransform rect, string hint) where T : TMP_InputField
        {
            rect.gameObject.SetActive(false);
            Box(rect, new Color(Ink.r, Ink.g, Ink.b, 0.12f));
            RectTransform area = Fill(Rect("Area", rect), 16, 16, 0, 0);
            area.gameObject.AddComponent<RectMask2D>();
            TMP_Text placeholder = Text(Fill(Rect("Hint", area)), hint, TextSize, Faded);
            TMP_Text text = Text(Fill(Rect("Text", area)), "", TextSize, Ink);
            // The box scrolls its text to keep it in view, so it has to be the box's own size.
            foreach (TMP_Text label in new[] { placeholder, text })
            {
                Fill(label.rectTransform);
                label.overflowMode = TextOverflowModes.Overflow;
            }
            var input = rect.gameObject.AddComponent<T>();
            input.textViewport = area;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.richText = false;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.customCaretColor = true;
            input.caretColor = Ink;
            input.caretWidth = 3;
            rect.gameObject.SetActive(true);
            return input;
        }
    }
}
