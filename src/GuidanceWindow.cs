using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Util;

namespace SeraphCivilizationSimulation;

internal sealed class GuidanceWindow : GuiDialog
{
    private record Page(string Key, string Gesture, string? Contact = null);
    private static readonly Page[] Story =
    [
        new("welcome", "wave"),
        new("vision", "cheer"),
        new("world", "lookaround"),
        new("survival", "headscratch"),
        new("guide", "nod"),
        new("tribe", "cheer"),
        new("map", "lookaround"),
        new("help", "shrug"),
        new("wiki", "nod", "https://vscn-studio.github.io/Civilization-Simulation-Wiki/"),
        new("group", "wave", "1125824445"),
        new("community", "bow", "https://vintagestory.top/"),
        new("name", "nod")
    ];
    private static readonly Page Farewell = new("farewell", "wave");
    private readonly GuidanceBookmarks? bookmarks;
    private readonly GuidancePortrait portrait = new();
    private readonly LoadedTexture backdrop;
    private readonly List<GuidanceLine> lines = [];
    private readonly Action<GuidanceDecision> send;
    private GuidancePacket packet;
    private ElementBounds portraitClip = null!;
    private double portraitCenter;
    private int page;
    private double revealed;
    private int length;
    private bool released, submitted, copied;
    private string draft = "";
    private int composedFrameWidth, composedFrameHeight;
    private double composedScale;

    private bool spoken;
    private double farewellTime;
    private string? authNotice;
    internal bool SayingGoodbye { get; private set; }
    internal bool Finished { get; private set; }
    private Page Current => SayingGoodbye ? Farewell : Story[page];
    private bool Naming => !SayingGoodbye && page == Story.Length - 1;
    private double PortraitWidth => Naming ? GuidancePortrait.NamingWidth : GuidancePortrait.FrameWidth;
    internal GuiComposer? NamePanel => Composers["naming"];
    private static string L(string key) => Lang.Get("vsscsmod:intro-" + key);
    internal string Nonce => packet.Nonce;
    public override string ToggleKeyCombinationCode => null!;
    public override double DrawOrder => .8;
    public override bool UnregisterOnClose => true;
    public override float ZSize => Math.Max(150, (float)portraitClip.OuterWidth * .65f + 70);
    public override bool CaptureAllInputs() => IsOpened();
    public override bool TryClose() => released && base.TryClose();

    internal GuidanceWindow(ICoreClientAPI api, GuidancePacket packet, Action<GuidanceDecision> send,
        GuidanceBookmarks? bookmarks = null, string? authNotice = null) : base(api)
    {
        this.packet = packet;
        this.send = send;
        this.bookmarks = bookmarks;
        this.authNotice = authNotice;
        if (bookmarks?.Current is { } saved)
        {
            SayingGoodbye = !packet.Required && saved.Page == Farewell.Key;
            page = saved.Page == Farewell.Key ? Story.Length - 1 : Math.Max(0, Array.FindIndex(Story, p => p.Key == saved.Page));
            if (Current.Key == saved.Page) revealed = Math.Max(0, saved.Revealed);
        }
        if (packet.Error.Length > 0) page = Story.Length - 1;
        Compose();
        using var pixel = new Cairo.ImageSurface(Cairo.Format.Argb32, 1, 1);
        using var ctx = new Cairo.Context(pixel);
        ctx.SetSourceRGB(0, 0, 0);
        ctx.Paint();
        backdrop = new LoadedTexture(api, api.Gui.LoadCairoTexture(pixel, false), 1, 1);
    }

    internal void Remember()
    {
        if (!Finished) bookmarks?.Save(new(Current.Key, (int)revealed));
    }

    internal void Accept()
    {
        if (SayingGoodbye) return;
        SayingGoodbye = true;
        revealed = 0;
        spoken = false;
        Remember();
        Compose();
    }

    internal void SetAuthNotice(string? notice)
    {
        if (authNotice == notice) return;
        authNotice = notice;
        Compose();
    }

    internal void Update(GuidancePacket next)
    {
        packet = next;
        if (next.Error.Length > 0)
        {
            submitted = false;
            page = Story.Length - 1;
        }
        Compose();
    }

    private bool GoTo(int target)
    {
        if (SayingGoodbye || submitted || target < 0 || target >= Story.Length || target == page) return true;
        page = target;
        copied = spoken = false;
        revealed = 0;
        Remember();
        Compose();
        return true;
    }

    private bool Advance()
    {
        if (revealed < length) revealed = length;
        else if (SayingGoodbye) Finished = true;
        else GoTo(page + 1);
        return true;
    }

    private bool CopyContact()
    {
        capi.Input.ClipboardText = Story[page].Contact!;
        copied = true;
        Compose();
        return true;
    }

    private void Compose()
    {
        ClearComposers();
        lines.Clear();
        length = 0;
        composedFrameWidth = capi.Render.FrameWidth;
        composedFrameHeight = capi.Render.FrameHeight;
        double scale = composedScale = Math.Max(.25, RuntimeEnv.GUIScale);
        double width = composedFrameWidth / scale, screen = composedFrameHeight / scale;
        double inset = Math.Clamp(width * .045, 12, 86);
        double inner = width - 2 * inset;
        bool compact = width < 680 || screen < 440;
        var current = Current;
        string speech = SayingGoodbye
            ? (draft.Length == 0 ? L("farewell-return") : Lang.Get("vsscsmod:intro-farewell", draft))
            : L(current.Key);
        bool small = width < 380 || screen < 290;
        float bodySize = small ? 13 : compact ? 16 : (float)Math.Clamp(Math.Min(screen * .029, width / 52), 22, 30);
        var gold = new double[] { 1, .83, .53, 1 };
        var speaker = AnnouncementFonts.Readable(CairoFont.WhiteSmallishText(), L("speaker"))
            .WithFontSize(bodySize + 2).WithWeight(Cairo.FontWeight.Bold).WithColor(gold);
        var body = AnnouncementFonts.Readable(CairoFont.WhiteSmallText(), speech)
            .WithFontSize(bodySize).WithColor([1, .96, .88, 1]);
        var detail = AnnouncementFonts.Readable(CairoFont.WhiteSmallText(), speech).WithFontSize(small ? 11 : compact ? 13 : bodySize * .78f);
        string notice = authNotice == null || (authNotice == "auth-hint" && current.Key != "welcome") ? "" : L(authNotice);
        var warning = AnnouncementFonts.Readable(CairoFont.WhiteSmallText(), notice).WithFontSize(small ? 11 : compact ? 13 : 16)
            .WithColor([1, .68, .43, 1]);
        string[] Wrap(CairoFont font, string text) => AnnouncementTextLayout.Wrap(font, text, (inner - 6) * scale, 0, 0)
            .Select(line => line.Text).ToArray();
        double Line(CairoFont font, string text) => GuidanceLine.Height(font, text, 4);
        double BodyHeight() => GuidanceLine.Height(body, speech, compact ? 4 : 9);
        string[] notices = Wrap(warning, notice);
        double top = compact ? 40 : Math.Max(57, Line(speaker, L("speaker")) + 24), buttonHeight = compact ? 28 : 34, gap = compact ? 7 : 14;
        bool link = current.Contact?.StartsWith("https://", StringComparison.Ordinal) == true;
        double addressHeight = link ? Line(detail, current.Contact!) : 0;
        double noticeHeight = notices.Length * Line(warning, notice);
        double extra = addressHeight + noticeHeight;
        double controls = top + buttonHeight + gap * 2;
        string[] words = Wrap(body, speech);
        // Only shrink long lines on small screens, never clip a notice or URL.
        while (compact && body.UnscaledFontsize > 12 && controls + words.Length * BodyHeight() + extra > screen * .52)
        {
            body.UnscaledFontsize--;
            words = Wrap(body, speech);
        }
        double lineHeight = BodyHeight();
        double contentHeight = words.Length * lineHeight + extra;
        // Keep the original reading area and lift the text on taller displays.
        double reserved = compact ? (Naming ? 2 : 3) * lineHeight : Math.Max(92, 2 * lineHeight);
        double height = Math.Ceiling(Math.Max(screen * .25, controls + Math.Max(contentHeight, reserved)));
        if (!compact) height = Math.Max(height, Math.Ceiling(screen * .17 + top + 9));
        double footer = height - buttonHeight - gap;
        double buttonWidth = Math.Min(122, (inner - 3 * gap) / 4);
        var bounds = ElementBounds.Fixed(0, 0, width, height).WithAlignment(EnumDialogArea.CenterBottom);
        var composer = capi.Gui.CreateCompo("vscncs-guidance", bounds)
            .AddStaticElement(new GuiElementDialogBackground(capi, ElementBounds.Fill, withTitlebar: false, strokeWidth: 5), "name-background")
            .AddStaticText(L("speaker"), speaker, ElementBounds.Fixed(inset, gap - 3, inner - 84, top - gap), "speaker")
            .AddStaticText(SayingGoodbye ? "" : $"{page + 1} / {Story.Length}", detail.Clone().WithColor(gold).WithOrientation(EnumTextOrientation.Right),
                ElementBounds.Fixed(width - inset - 84, gap, 84, top - gap), "page")
            .AddStaticElement(new GuidanceProgress(capi, ElementBounds.Fixed(inset, top - (compact ? 10 : 13), inner,
                compact ? 6 : GuiElementStatbar.DefaultHeight), SayingGoodbye ? Story.Length : page + 1, Story.Length), "progress");

        double cursor = top + Math.Min(8, (footer - gap - top - contentHeight) / 3);
        void Button(string key, string label, double x, ActionConsumable press)
        {
            var font = AnnouncementFonts.Readable(CairoFont.SmallButtonText(EnumButtonStyle.Normal), label);
            font.UnscaledFontsize *= Math.Min(1, (buttonWidth - 8) * scale / Math.Max(1, font.GetTextExtents(label).XAdvance));
            composer.AddButton(label, press, ElementBounds.Fixed(x, footer, buttonWidth, buttonHeight), font, key: key);
        }
        // Avoid a final line containing only a couple of characters.
        if (words.Length == 2 && body.GetTextExtents(words[1]).XAdvance < inner * scale * .3)
        {
            int split = speech.IndexOfAny(['。', '！', '？', '.', '!', '?'], speech.Length / 3);
            if (split >= 0 && split < speech.Length * .7 && split < words[0].Length
                && body.GetTextExtents(speech[(split + 1)..]).XAdvance <= (inner - 6) * scale)
                words = [speech[..(split + 1)], speech[(split + 1)..]];
            else
            {
                var balanced = AnnouncementTextLayout.Wrap(body, speech, inner * scale * .68, 0, 0);
                if (balanced.Length == 2) words = balanced.Select(line => line.Text).ToArray();
            }
        }
        var highlights = GuidanceLine.Highlights(speech, L("emphasis"), L("actions"));
        int textStart = 0;
        foreach (string word in words)
        {
            var line = new GuidanceLine(capi, word, body, ElementBounds.Fixed(inset, cursor, inner, lineHeight), length,
                highlights, textStart);
            textStart += word.Length;
            composer.AddInteractiveElement(line, "line-" + lines.Count);
            lines.Add(line);
            length = line.End;
            cursor += lineHeight;
        }
        if (link)
        {
            var address = detail.Clone().WithColor([.52, .91, .90, 1]);
            address.UnscaledFontsize *= Math.Min(1, (inner - 6) * scale / address.GetTextExtents(current.Contact).XAdvance);
            composer.AddStaticText(current.Contact, address, ElementBounds.Fixed(inset, cursor, inner, addressHeight), "address");
            cursor += addressHeight;
        }
        if (notices.Length > 0)
            composer.AddStaticText(string.Join("\n", notices), warning, ElementBounds.Fixed(inset, cursor, inner, noticeHeight), "auth-notice");
        if (!Naming) Button("next", L(SayingGoodbye ? "finish" : "next"), width - inset - buttonWidth, Advance);
        if (!Naming && !SayingGoodbye)
        {
            Button("skip", L("skip"), inset, () => GoTo(Story.Length - 1));
            if (current.Contact != null)
                Button("copy", L(copied ? "copied" : link ? "copy" : "qq"), inset + buttonWidth + gap, CopyContact);
        }
        if (!SayingGoodbye && page > 0)
            Button("back", L("back"), width - inset - buttonWidth - (Naming ? 0 : buttonWidth + gap), () => GoTo(page - 1));
        SingleComposer = composer.Compose(focusFirstElement: !Naming);
        double stage = Math.Max(0, screen - height);
        double panelWidth = Math.Min(480, width * (width < 680 ? .59 : .50));
        double leftSpace = Naming ? Math.Min(width * .47, width * .94 - panelWidth - gap) : width * .68;
        double portraitWidth = Math.Min(leftSpace, stage * PortraitWidth / GuidancePortrait.FrameHeight);
        // Leave the original reach on the right for the waving arm.
        double center = Math.Min(width * (Naming ? .215 : .28), leftSpace / 2);
        portraitClip = ElementBounds.Fixed(Math.Max(0, center - portraitWidth / 2), -stage, portraitWidth, stage).WithParent(bounds);
        portraitCenter = Math.Max(center, (Naming ? .66 : .83) * portraitWidth / PortraitWidth) * scale;
        portraitClip.CalcWorldBounds();
        if (Naming)
        {
            composer.GetButton("back").Enabled = !submitted;
            ComposeNamePanel(panelWidth, stage, scale, gap);
        }
    }

    private void ComposeNamePanel(double panelWidth, double available, double scale, double gap)
    {
        double inner = panelWidth - 2 * gap;
        bool compact = available < 220 || panelWidth < 300;
        string title = string.IsNullOrWhiteSpace(packet.Title) ? L("title") : packet.Title;
        var heading = AnnouncementFonts.Readable(CairoFont.WhiteSmallishText(), title).WithFontSize(compact ? 13 : 18);
        var detail = AnnouncementFonts.Readable(CairoFont.WhiteSmallText(), packet.Error + L("label")).WithFontSize(compact ? 12 : 15);
        var inputFont = AnnouncementFonts.Readable(CairoFont.TextInput(), draft + L("label") + "gjpq");
        double inputHeight = Math.Max(32, GuidanceLine.Height(inputFont, draft + "gjpq", 6));
        string Wrap(CairoFont font, string text) => string.Join("\n",
            AnnouncementTextLayout.Wrap(font, text, (inner - 6) * scale, 0, 0).Select(l => l.Text));
        double Height(CairoFont font, string text) => text.Length == 0 ? 0 :
            Math.Ceiling(capi.Gui.Text.GetMultilineTextHeight(font, text, inner * scale) / scale) + 3;
        if (compact)
            heading.UnscaledFontsize *= Math.Clamp((inner - 6) * scale / Math.Max(1, heading.GetTextExtents(title).XAdvance), .8, 1);
        title = Wrap(heading, title);
        string error = Wrap(detail, packet.Error);
        double titleHeight = Height(heading, title);
        double errorHeight = Height(detail, error);
        double labelY = gap + titleHeight, inputY = labelY + Height(detail, L("label"));
        double errorY = inputY + inputHeight + 2;
        double buttonY = errorY + errorHeight + gap;
        double buttonHeight = compact ? 30 : 32;
        double buttonWidth = compact ? 80 : 110;
        bool inline = buttonY + buttonHeight + gap > available * .84;
        double panelHeight = inline ? buttonY : buttonY + buttonHeight + gap;
        if (inline) buttonY = inputY + (inputHeight - buttonHeight) / 2;
        // Anchor to the resting shoulder, independent of the current dodge or nod.
        double unit = portraitClip.fixedWidth / PortraitWidth;
        double panelX = portraitClip.fixedX + portraitClip.fixedWidth + gap;
        double shoulder = available - (1.56 - GuidancePortrait.Waist) * unit;
        double panelY = Math.Clamp(shoulder - panelHeight / 2, 0, Math.Max(0, available - panelHeight - gap));
        var panel = capi.Gui.CreateCompo("vscncs-guidance-name", ElementBounds.Fixed(panelX, panelY, panelWidth, panelHeight))
            .AddStaticElement(new GuiElementDialogBackground(capi, ElementBounds.Fill, false, 4), "name-background")
            .AddStaticText(title, heading, ElementBounds.Fixed(gap, gap, inner, titleHeight), "name-title")
            .AddStaticText(L("label"), detail.Clone().WithColor([1, .83, .53, 1]),
                ElementBounds.Fixed(gap, labelY, inner, inputY - labelY), "game-name-label")
            .AddTextInput(ElementBounds.Fixed(gap, inputY, inline ? inner - buttonWidth - gap : inner, inputHeight), value => draft = value,
                inputFont, key: "game-name");
        if (error.Length > 0)
            panel.AddStaticText(error, detail.WithColor([1, .56, .42, 1]), ElementBounds.Fixed(gap, errorY, inner, errorHeight), "name-error");
        string confirm = L(submitted ? "pending" : "confirm");
        var confirmFont = AnnouncementFonts.Readable(CairoFont.SmallButtonText(EnumButtonStyle.Normal), confirm);
        confirmFont.UnscaledFontsize *= Math.Min(1, (buttonWidth - 8) * scale / Math.Max(1, confirmFont.GetTextExtents(confirm).XAdvance));
        panel.AddButton(confirm, () => Choose(true), ElementBounds.Fixed(panelWidth - gap - buttonWidth, buttonY, buttonWidth, buttonHeight),
            confirmFont, key: "agree");
        Composers["naming"] = panel.Compose();
        var input = panel.GetTextInput("game-name");
        input.SetValue(draft);
        input.Enabled = panel.GetButton("agree").Enabled = !submitted;
    }

    private bool Choose(bool agree)
    {
        if (!Naming || submitted || !agree) return true;
        draft = NamePanel!.GetTextInput("game-name").GetText();
        submitted = true;
        Compose();
        send(new() { Nonce = packet.Nonce, Agree = true, GameName = draft });
        return true;
    }

    public override void OnKeyDown(KeyEvent args)
    {
        if (!args.Handled && !Naming)
        {
            var key = (GlKeys)args.KeyCode;
            if (key == GlKeys.Left) { args.Handled = GoTo(page - 1); return; }
            if (key is GlKeys.Space or GlKeys.Right or GlKeys.KeypadEnter ||
                (key == GlKeys.Enter && SingleComposer.CurrentTabIndexElement == null))
            {
                args.Handled = Advance();
                return;
            }
        }
        base.OnKeyDown(args);
    }

    public override void OnKeyPress(KeyEvent args)
    {
        // A space used to reach the prompt can also generate a text-input event.
        if (Naming && args.KeyChar == ' ' && draft.Length == 0) { args.Handled = true; return; }
        base.OnKeyPress(args);
    }

    public override void OnMouseDown(MouseEvent args)
    {
        if (!args.Handled && args.Button == EnumMouseButton.Left && portraitClip.PointInside(args.X, args.Y)
            && portrait.Touch(args.X, args.Y))
        {
            args.Handled = true;
            return;
        }
        if (!args.Handled && !Naming && args.Button == EnumMouseButton.Left
            && SingleComposer.Bounds.PointInside(args.X, args.Y)
            && args.Y < SingleComposer.GetButton("next").Bounds.renderY)
        {
            args.Handled = Advance();
            return;
        }
        base.OnMouseDown(args);
    }

    internal void Release() { released = true; TryClose(); Dispose(); }
    internal void Suspend() { if (IsOpened()) { Remember(); base.TryClose(); } }

    public override void Dispose()
    {
        portrait.Dispose();
        backdrop.Dispose();
        base.Dispose();
    }

    public override void OnRenderGUI(float deltaTime)
    {
        if (composedFrameWidth != capi.Render.FrameWidth || composedFrameHeight != capi.Render.FrameHeight
            || composedScale != Math.Max(.25, RuntimeEnv.GUIScale)) Compose();
        capi.Render.Render2DTexture(backdrop.TextureId, 0, 0, composedFrameWidth, composedFrameHeight, 0);
        portrait.Draw(capi, Current.Gesture, portraitClip, portraitCenter, PortraitWidth, deltaTime);
        if (!spoken && !capi.IsGamePaused && capi.World.Player?.Entity?.talkUtil is { } voice)
        {
            spoken = true;
            voice.Talk(Current.Key switch
            {
                "welcome" => EnumTalkType.Meet,
                "farewell" => EnumTalkType.Goodbye,
                "name" => EnumTalkType.Shrug,
                "vision" or "world" or "survival" => EnumTalkType.Idle,
                _ => EnumTalkType.IdleShort
            });
        }
        revealed = Math.Min(length, revealed + deltaTime * Math.Max(25, length / 4.0));
        if (SayingGoodbye && revealed >= length && (farewellTime += deltaTime) >= 2.2) Finished = true;
        foreach (var line in lines) line.Revealed = (int)revealed;
        base.OnRenderGUI(deltaTime);
    }
}
