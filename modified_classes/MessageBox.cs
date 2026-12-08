using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using CatlikeCoding.TextBox;
using Game;
using UnityEngine;

[ExecuteInEditMode]
public class MessageBox : MonoBehaviour {
    public event Action OnMessageScreenHide = delegate { };

    public event Action OnNextMessage = delegate { };

    public HashSet<ISuspendable> GetSuspendables() {
        var hashSet = new HashSet<ISuspendable>();
        foreach (ISuspendable item in GetComponentsInChildren(typeof(ISuspendable))) {
            hashSet.Add(item);
        }

        return hashSet;
    }

    public void OverrideLanuage(Language language) {
        m_language = language;
        m_forceLanguage = true;
    }

    public void SetAvatar(GameObject avatarPrefab) {
        if (m_avatar) {
            InstantiateUtility.Destroy(m_avatar);
            m_avatar = null;
        }

        if (avatarPrefab) {
            m_avatar = Instantiate(avatarPrefab);
            m_avatar.transform.parent = Avatar;
            m_avatar.transform.localPosition = Vector3.zero;
            m_avatar.transform.localRotation = avatarPrefab.transform.localRotation;
            m_avatar.transform.localScale = avatarPrefab.transform.localScale;
        }
    }

    public void SetAvatarArray(GameObject[] avatarPrefabs) {
        m_avatarPrefabs = avatarPrefabs;
    }

    public void HideMessageScreen() {
        Visibility.HideMessageScreen();
        OnMessageScreenHide();
    }

    public void Awake() {
        if (Application.isPlaying) {
            Events.Scheduler.OnGameLanguageChange.Add(RefreshText);
            Events.Scheduler.OnGameControlSchemeChange.Add(RefreshText);
        }
    }

    public void OnDestroy() {
        if (Application.isPlaying) {
            Events.Scheduler.OnGameLanguageChange.Remove(RefreshText);
            Events.Scheduler.OnGameControlSchemeChange.Remove(RefreshText);
        }
    }

    public void Start() {
        RefreshText();
        if (WriteOutTextBox) {
            WriteOutTextBox.GoToStart();
        }
    }

    public void Update() {
        if (m_previousOverrideText != OverrideText) {
            m_previousOverrideText = OverrideText;
            RefreshText();
        }
    }

    public void RemoveMessageFade() {
        SetMessageFade(999999f);
    }

    public void SetMessageFade(float time) {
        if (TextBox.textRenderers != null) {
            foreach (var textRenderer in TextBox.textRenderers) {
                var moonTextMeshRenderer = textRenderer as MoonTextMeshRenderer;
                if (moonTextMeshRenderer != null) {
                    var component = moonTextMeshRenderer.GetComponent<Renderer>();
                    if (component) {
                        var val = time / FadeSpread;
                        UberShaderAPI.SetFloat(component, val, "_TxtTime", true);
                    }
                }
            }
        }
    }

    public void SetMessage(MessageDescriptor messageDescriptor) {
        MessageProvider = null;
        m_messageDescriptors = null;
        m_currentMessage = messageDescriptor;
        if (FormatText) {
            var text = MessageParserUtility.ProcessString(m_currentMessage.Message);
            TextBox.SetText(text);
        } else {
            TextBox.SetText(m_currentMessage.Message);
        }

        RefreshText();
    }

    public void RefreshText() {
        var styleCollection = m_forceLanguage ? LanguageStyles.GetStyle(m_language) : LanguageStyles.Current;
        string balance = null;

        if (MessageProvider) {
            m_messageDescriptors = MessageProvider.GetMessages().ToArray();
            MessageIndex = Mathf.Clamp(MessageIndex, 0, m_messageDescriptors.Length);
            m_currentMessage = m_messageDescriptors[MessageIndex];

            var text = m_currentMessage.Message;
            ProcessStyleTags(styleCollection, text);

            if (text.StartsWith("ALIGNLEFT")) {
                TextBox.alignment = AlignmentMode.Left;
                text = text.Substring(9);
            } else if (text.StartsWith("ALIGNRIGHT")) {
                TextBox.alignment = AlignmentMode.Right;
                text = text.Substring(10);
            }

            if (text.StartsWith("ANCHORTOP")) {
                TextBox.verticalAnchor = VerticalAnchorMode.Top;
                text = text.Substring(9);
            } else if (text.StartsWith("ANCHORBOT")) {
                TextBox.verticalAnchor = VerticalAnchorMode.Bottom;
                text = text.Substring(9);
            }

            if (text.StartsWith("ANCHORLEFT")) {
                TextBox.horizontalAnchor = HorizontalAnchorMode.Left;
                text = text.Substring(10);
            } else if (text.StartsWith("ANCHORRIGHT")) {
                TextBox.horizontalAnchor = HorizontalAnchorMode.Right;
                text = text.Substring(11);
            }

            if (text.StartsWith("PADDING")) {
                var p = new Queue<string>(text.Split('_'));
                p.Dequeue();
                TextBox.paddingBottom = Number(p.Dequeue());
                TextBox.paddingLeft = Number(p.Dequeue());
                TextBox.paddingRight = Number(p.Dequeue());
                TextBox.paddingTop = Number(p.Dequeue());
                text = string.Join("_", p.ToArray());
            }

            if (text.StartsWith("PARAMS")) {
                var p = new Queue<string>(text.Split('_'));
                p.Dequeue();
                TextBox.maxHeight = Number(p.Dequeue());
                TextBox.width = Number(p.Dequeue());
                TextBox.TabSize = Number(p.Dequeue());
                text = string.Join("_", p.ToArray());
            }

            // a layout prefix means the lines were placed by hand
            var placed = text.Length != m_currentMessage.Message.Length;

            float r = 0f, g = 0f, b = 0f, a = 0f;
            if (text.StartsWith("BGCOLOR")) {
                var p = new Queue<string>(text.Split('_'));
                p.Dequeue();
                r = Number(p.Dequeue());
                g = Number(p.Dequeue());
                b = Number(p.Dequeue());
                a = Number(p.Dequeue());
                text = string.Join("_", p.ToArray());
                SetBackgroundColor(new Color(r / 510f, g / 510f, b / 510f, a / 510f));
                m_hasBackgroundColor = true;
            }

            if (text.StartsWith("SHOWINFO")) {
                text = $"{text.Substring(8)}\nHeight: {TextBox.maxHeight},\nWidth: {TextBox.width}\n";
                text += $"Anchors: {TextBox.horizontalAnchor} {TextBox.verticalAnchor}\n";
                text += $"Padding: {TextBox.paddingBottom}/{TextBox.paddingLeft}/{TextBox.paddingRight}/{TextBox.paddingTop}\n";
                if (m_hasBackgroundColor) {
                    text += $"Color: {r},{g},{b},{a}";
                }
            }

            text = RandomizerInventory.ResolveSlots(RandomizerRebinding.ResolveBindNames(text));
            if (FormatText) {
                text = MessageParserUtility.ProcessString(text);
                TextBox.SetText(text);
            } else {
                TextBox.SetText(text);
            }

            if (!placed && MessageProvider is RandomizerMessageProvider && text.IndexOf('\n') < 0 && text.IndexOf('\t') < 0) {
                balance = text;
            }
        } else if (OverrideText != string.Empty) {
            var overrideText = RandomizerInventory.ResolveSlots(RandomizerRebinding.ResolveBindNames(OverrideText));
            if (FormatText) {
                TextBox.SetText(MessageParserUtility.ProcessString(overrideText));
            } else {
                TextBox.SetText(overrideText);
            }
        }

        TextBox.SetStyleCollection(styleCollection);
        TextBox.CreateRendersIfThereAreNone();
        var textRenderers = TextBox.textRenderers;
        for (var i = 0; i < textRenderers.Length; i++) {
            var moonTextMeshRenderer = textRenderers[i] as MoonTextMeshRenderer;
            if (moonTextMeshRenderer) {
                moonTextMeshRenderer.FadeSpread = FadeSpread;
            }
        }

        TextBox.size = ScaleOverLetterCount.Evaluate(TextBoxExtended.CountLetters(TextBox));
        TextBox.RenderText();
        if (balance != null && TextBox.LineCount > 1) {
            BalanceLines(balance);
            TextBox.RenderText();
        }

        if (WriteOutTextBox) {
            WriteOutTextBox.OnTextChange();
        } else {
            RemoveMessageFade();
        }

        if (m_avatarPrefabs != null) {
            SetAvatar(m_avatarPrefabs[MessageIndex]);
        }

        if (!Application.isPlaying) {
            RemoveMessageFade();
        }
    }

    // Rewraps text the box had to wrap: at spaces only, so a link never splits, into lines as even as they go.
    private void BalanceLines(string text) {
        var width = TextBox.width;
        var alignment = TextBox.alignment;
        TextBox.width = 1000f;
        TextBox.alignment = AlignmentMode.Left;
        TextBox.RenderText();
        TextBox.width = width;
        TextBox.alignment = alignment;
        if (TextBox.LineCount != 1) {
            return;
        }

        var baseline = TextBox.GetLineInfo(0).baseline;
        // a hair under the limit, so float error can't wrap a line measured to fit
        var room = width + TextBox.GetRightContour(baseline) - TextBox.GetLeftContour(baseline) - 0.01f;
        // a colored name stays on one line, unless one is too long for any line
        List<int> gaps;
        var breaks = Breaks(text, room, true, out gaps) ?? Breaks(text, room, false, out gaps);
        if (breaks == null) {
            return;
        }

        var chars = text.ToCharArray();
        foreach (var word in breaks) {
            chars[gaps[word]] = '\n';
        }

        TextBox.SetText(new string(chars));
    }

    // Words from the one-line layout; gaps[k] is the space to break at after word k.
    private int[] Breaks(string text, float room, bool keepStyled, out List<int> gaps) {
        var starts = new List<float>();
        var ends = new List<float>();
        gaps = new List<int>();
        // breaks after a sentence or before a parenthesis read best
        var preferred = new List<bool>();
        var sentenceEnd = false;
        var gap = -1;
        var styled = 0;
        for (var i = 0; i < text.Length; i++) {
            var c = TextBox.GetCharacterMetaData(i);
            if (c.type == CharType.Style) {
                if (text[i] == '<') {
                    styled = i + 1 < text.Length && text[i + 1] == '/' ? Math.Max(0, styled - 1) : styled + 1;
                }

                continue;
            }

            if (c.type == CharType.Whitespace) {
                if (styled == 0 || !keepStyled) {
                    gap = i;
                }

                continue;
            }

            var ch = text[i];
            if (gap >= 0 || starts.Count == 0) {
                if (starts.Count > 0) {
                    gaps.Add(gap);
                    preferred.Add(sentenceEnd || ch == '(');
                }

                starts.Add(c.positionInBox.x);
                ends.Add(0f);
            }

            ends[ends.Count - 1] = c.After;
            // a closing paren or quote after the punctuation still ends the sentence
            sentenceEnd = ch == '.' || ch == '!' || ch == '?' || (sentenceEnd && (ch == ')' || ch == '"' || ch == '\''));
            gap = -1;
        }

        return RandomizerLineBalance.Breaks(starts.ToArray(), ends.ToArray(), room, preferred.ToArray());
    }

    // prefix numbers are written with invariant decimals, whatever the player's locale
    private static float Number(string text) {
        return float.Parse(text, CultureInfo.InvariantCulture);
    }

    private static readonly Regex StyleTagRegex = new(
        @"(?inx)
        <style
                (\s+color=(?<color>[0-9a-f]{6,8}(,[0-9a-f]{6,8})*))?
                (\s+font=(?<font>[a-z]+))?
                (\s+letterspacing=(?<letter_spacing>[-.0-9]+))?
                (\s+fontscale=(?<font_scale>[-.0-9]+))?
                (\s+linescale=(?<line_scale>[-.0-9]+))?
        >"
    );

    // null for anything unparseable, so the caller drops the style rather than half-applying it
    private static Color32[] ParseColors(string colorString) {
        try {
            var parts = colorString.Split(',');
            var stops = new Color32[parts.Length];
            for (var i = 0; i < parts.Length; i++) {
                var part = parts[i];
                if (part.Length != 6 && part.Length != 8) {
                    Randomizer.log($"Invalid font color property: \"{colorString}\"");
                    return null;
                }

                var r = byte.Parse(part.Substring(0, 2), NumberStyles.HexNumber);
                var g = byte.Parse(part.Substring(2, 2), NumberStyles.HexNumber);
                var b = byte.Parse(part.Substring(4, 2), NumberStyles.HexNumber);
                var a = part.Length == 8 ? byte.Parse(part.Substring(6, 2), NumberStyles.HexNumber) : (byte)255;
                stops[i] = new Color32(r, g, b, a);
            }

            return stops;
        } catch (Exception e) {
            Randomizer.log($"Invalid font color property: \"{colorString}\" ({e.Message})");
            return null;
        }
    }

    // the tag regex admits strings float cannot read, such as "-" or "1.2.3"
    private static bool StyleNumber(string text, out float value) {
        if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) {
            return true;
        }

        Randomizer.log($"Invalid style number: \"{text}\"");
        return false;
    }

    // tags that failed to parse, dropped on later refreshes without another parse or log line
    private static readonly HashSet<string> RejectedStyles = new HashSet<string>();

    private void ProcessStyleTags(TextStyleCollection styleCollection, string message) {
        List<TextStyle> styles = null;
        Dictionary<string, TextFont> fonts = null;

        foreach (Match match in StyleTagRegex.Matches(message)) {
            var styleName = match.Groups[0].Value.Substring(1, match.Groups[0].Value.Length - 2);
            if (RejectedStyles.Contains(styleName)) {
                continue;
            }

            if (styles == null) {
                if (styleCollection.styles.Any(s => s.name == styleName)) {
                    continue;
                }

                styles = new List<TextStyle>(styleCollection.styles);
            }

            if (styles.Any(s => s.name == styleName)) {
                continue;
            }

            var style = new TextStyle { name = styleName };

            if (match.Groups["color"] is { Success: true, Value: var colorString }) {
                var stops = ParseColors(colorString);
                if (stops == null) {
                    RejectedStyles.Add(styleName);
                    continue;
                }

                style.color = stops[0];
                style.hasColor = true;
                // one stop is a flat color; more is a ramp the renderer spreads across the run
                style.gradient = stops.Length > 1 ? stops : null;
            }

            if (match.Groups["font"] is { Success: true, Value: var fontName }) {
                fonts ??= GetFonts();

                if (!fonts.TryGetValue(fontName, out var textFont)) {
                    Randomizer.log($"Invalid font: \"{fontName}\". Available: {string.Join(", ", fonts.Keys.Select(n => $"'{n}'").ToArray())}");
                    RejectedStyles.Add(styleName);
                    continue;
                }

                style.font = textFont.Font;
                style.renderer = textFont.Renderer;
            }

            if (match.Groups["letter_spacing"] is { Success: true, Value: var letterSpacing }) {
                if (!StyleNumber(letterSpacing, out style.letterSpacing)) {
                    RejectedStyles.Add(styleName);
                    continue;
                }

                style.hasLetterSpacing = true;
            }

            if (match.Groups["font_scale"] is { Success: true, Value: var fontScale }) {
                if (!StyleNumber(fontScale, out style.fontScale)) {
                    RejectedStyles.Add(styleName);
                    continue;
                }

                style.hasFontScale = true;
            }

            if (match.Groups["line_scale"] is { Success: true, Value: var lineScale }) {
                if (!StyleNumber(lineScale, out style.lineScale)) {
                    RejectedStyles.Add(styleName);
                    continue;
                }

                style.hasLineScale = true;
            }

            styles.Add(style);
        }

        if (styles != null) {
            styleCollection.styles = styles.ToArray();
            styleCollection.ComputeRendererCount();
            // Force text box to refresh style collection
            TextBox.styleCollection = null;
        }
    }

    private Dictionary<string, TextFont> GetFonts() {
        var fonts = new Dictionary<string, TextFont>();
        foreach (Language lang in Enum.GetValues(typeof(Language))) {
            foreach (var style in LanguageStyles.GetStyle(lang).styles) {
                if (style.font != null && !fonts.ContainsKey(style.font.name)) {
                    fonts.Add(style.font.name, new TextFont(style.font, style.renderer));
                }
            }
        }

        return fonts;
    }

    public void OnEnable() {
        if (!Application.isPlaying) {
            RemoveMessageFade();
        }
    }

    public void SetMessageProvider(MessageProvider messageProvider) {
        if (m_tinted) {
            var material = Background().material;
            material.SetTexture("_MainTex", m_untintedTexture);
            material.SetColor("_Color", m_untinted);
            m_tinted = false;
        }

        MessageProvider = messageProvider;
        RefreshText();
    }

    public int MessageCount {
        get {
            if (m_messageDescriptors == null) {
                return 1;
            }

            return m_messageDescriptors.Length;
        }
    }

    public void SetWaitDuration(float duration) {
        Visibility.WaitDuration = duration;
    }

    public EmotionType CurrentEmotion => m_currentMessage.Emotion;

    public SoundProvider CurrentMessageSound => m_currentMessage.Sound;

    public void FinishWriting() {
        if (WriteOutTextBox) {
            WriteOutTextBox.AnimatorDriver.GoToEnd();
        }
    }

    public bool IsLastMessage => m_messageDescriptors == null || MessageIndex == m_messageDescriptors.Length - 1;

    public bool FinishedWriting => WriteOutTextBox == null || WriteOutTextBox.AtEnd;

    public void NextMessage() {
        MessageIndex++;
        RefreshText();
        if (WriteOutTextBox) {
            WriteOutTextBox.GoToStart();
        }

        OnNextMessage();
        if (NextMessageAnimator) {
            NextMessageAnimator.AnimatorDriver.Restart();
        }
    }

    public void SetBackgroundColor(Color bgColor) {
        if (m_hasBackgroundColor) {
            return;
        }

        var backgroundRenderer = Visibility.transform.FindChild("background/hintMessageBackground").GetComponent<Renderer>();
        UberShaderAPI.SetMainTexture(backgroundRenderer, WhiteBackground, true);
        UberShaderAPI.SetColor(backgroundRenderer, bgColor, true);
    }

    // This one box in a dark shade of a player's colour; shown again, it comes back plain. The
    // game's texture is black, so the colour goes on the white copy the randomizer's boxes use.
    public void TintBackground(Color shade, float strength) {
        var renderer = Background();
        if (renderer == null) {
            return;
        }

        var material = renderer.material;
        if (!m_tinted) {
            m_untintedTexture = material.GetTexture("_MainTex");
            m_untinted = material.GetColor("_Color");
            m_tinted = true;
        }

        var dark = Color.Lerp(Color.black, shade, strength);
        dark.a = m_untinted.a;
        material.SetTexture("_MainTex", WhiteBackground);
        material.SetColor("_Color", dark);
    }

    private Renderer Background() {
        var background = Visibility ? Visibility.transform.FindChild("background/hintMessageBackground") : null;
        return background ? background.GetComponent<Renderer>() : null;
    }

    private static Texture2D WhiteBackground => field ??= RandomizerResources.LoadTexture("hintMessageBackgroundWhite.png");

    public const float WaitTimeBetweenMessages = 0.3f;

    public MessageBoxLanguageStyles LanguageStyles;

    public WriteOutTextBox WriteOutTextBox;

    public MessageBoxVisibility Visibility;

    public TextBox TextBox;

    public Transform Avatar;

    public int MessageIndex;

    public MessageProvider MessageProvider;

    public AnimationCurve ScaleOverLetterCount = AnimationCurve.Linear(0f, 1f, 150f, 1f);

    private float m_remainingWaitTime;

    private GameObject m_avatar;

    private GameObject[] m_avatarPrefabs;

    public BaseAnimator NextMessageAnimator;

    public bool FormatText = true;

    private bool m_forceLanguage;

    private Language m_language;

    public float FadeSpread = 5f;

    public string OverrideText;

    private string m_previousOverrideText = string.Empty;

    private MessageDescriptor[] m_messageDescriptors;

    private MessageDescriptor m_currentMessage;

    private bool m_hasBackgroundColor;

    private bool m_tinted;

    private Color m_untinted;

    private Texture m_untintedTexture;

    private struct TextFont {
        public BitmapFont Font;
        public TextRenderer Renderer;

        public TextFont(BitmapFont font, TextRenderer renderer) {
            Font = font;
            Renderer = renderer;
        }
    }
}
