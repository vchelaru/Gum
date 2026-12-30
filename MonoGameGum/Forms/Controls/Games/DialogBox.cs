#if MONOGAME || KNI || XNA4 || FNA
#define XNALIKE
#endif
using FlatRedBall.Glue.StateInterpolation;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

#if FRB

using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
using FlatRedBall.Gui;
using FlatRedBall.Input;
using Microsoft.Xna.Framework.Input;
using MonoGameGum.Forms.Controls;
namespace FlatRedBall.Forms.Controls.Games;

#else
namespace Gum.Forms.Controls.Games;

#endif
using global::RenderingLibrary.Graphics;

using GamepadButton = Gum.Input.GamepadButton;

#if XNALIKE
using MonoGameGum;
#endif

#if !FRB || !XNALIKE
using Keys = Gum.Forms.Input.Keys;
#endif

#region DialogPageTask

public class DialogPageTask
{
    public string? Page { get; set; }
    public Func<Task>? Task { get; set; }

    /// <summary>
    /// True for a page piece already translated and split when Show was called, which is shown as-is.
    /// False for a key or literal that is translated when the page is shown.
    /// </summary>
    internal bool IsTranslated { get; set; }

    public static implicit operator DialogPageTask(string page) => 
        new DialogPageTask { Page = page };

    public static implicit operator DialogPageTask(Func<Task> task) =>
        new DialogPageTask { Task = task };

}

#endregion

public class DialogBox : FrameworkElement, IInputReceiver
#if !FRB
    , Gum.Wireframe.IUpdateEveryFrame
#endif
{
    #region Fields/Properties

    GraphicalUiElement? textComponent;
    IFormsText? coreTextObject;

    // Required to show text. Checked on use rather than when the visual is assigned so a
    // visual without a TextInstance can still be loaded.
    GraphicalUiElement TextComponent => textComponent
        ?? throw new InvalidOperationException("The DialogBox visual must have an object called \"TextInstance\"");
    IFormsText CoreTextObject => coreTextObject
        ?? throw new InvalidOperationException("The DialogBox's \"TextInstance\" must be a text object");

    GraphicalUiElement? continueIndicatorInstance;


    public IInputReceiver? ParentInputReceiver =>
        this.GetParentInputReceiver();
    public static double LastTimeDismissed { get; private set; }

    List<DialogPageTask> Pages = new List<DialogPageTask>();

    public int PagesRemaining => Pages.Count;

    static global::Gum.DataTypes.Variables.StateSave NoTextShownState;

    string currentPageText = string.Empty;
    bool _isCurrentPageTranslated;

#if FRB
    Tweener showLetterTweener;
#else
    bool isTyping;
    double typingElapsedSeconds;
#endif

    public event Action<IInputReceiver>? FocusUpdate;

    /// <summary>
    /// A list of keys that should be ignored by this control. Empty by default.
    /// </summary>
    public List<Keys> IgnoredKeys => _ignoredKeys ??= new List<Keys>();
    List<Keys>? _ignoredKeys;

    /// <summary>
    /// Whether the player's input advances the dialog box. If false, input does nothing: it does not finish a page that
    /// is typing, show the next page or dismiss, and the continue indicator stays hidden. Typing goes on, and methods
    /// called from code, such as <see cref="Advance"/>, still work.
    /// </summary>
    public bool TakingInput
    {
        get => _takingInput;
        set
        {
            _takingInput = value;
            if (_isPageFullyShown)
            {
                UpdateContinueIndicator();
            }
        }
    }
    bool _takingInput = true;

    // Whether the page that is showing has all of its letters out. False before the first page and after the last.
    bool _isPageFullyShown;

    public IInputReceiver? NextInTabSequence { get; set; }

    public override bool IsFocused
    {
        get => base.IsFocused;
        set
        {
            base.IsFocused = value;
            UpdateToIsFocused();
        }
    }

    /// <summary>
    /// The number of letters to show per second when printing out in "typewriter style". 
    /// If null, 0, or negative, then the text is shown immediately.
    /// </summary>
    public int? LettersPerSecond { get; set; } = 20;

    public bool TypeNextPageImmediatelyOnCancelPush { get; set; } = true;

    #endregion

    #region Events

    /// <summary>
    /// Raised when the dialog box finishes showing all pages.
    /// </summary>
    public event EventHandler? FinishedShowing;

    /// <summary>
    /// Raised whenever a page finishes typing out, either automatically or in response to input.
    /// </summary>
    public event EventHandler? FinishedTypingPage;

    public event EventHandler? PageAdvanced;

    /// <summary>
    /// If not null, this predicate is used to determine if input
    /// has been pressed to advance the input. If null, the default 
    /// page-advancing logic will be performed.
    /// </summary>
    public Func<bool>? AdvancePageInputPredicate;

    #endregion

    #region Initialize

    static DialogBox()
    {
        NoTextShownState = new global::Gum.DataTypes.Variables.StateSave();
        NoTextShownState.Variables.Add(new global::Gum.DataTypes.Variables.VariableSave
        {
            Name = "TextInstance.MaxLettersToShow",
            Value = 0,
            SetsValue = true
        });
    }

    public DialogBox() : base() { }

    public DialogBox(InteractiveGue visual) : base(visual) { }

    protected override void ReactToVisualChanged()
    {
        RefreshNamedChildren();

#if FRB
        Visual.Click += this.HandleClick(this, EventArgs.Empty);
#else
        Visual.Click += this.HandleClick;
#endif

        base.ReactToVisualChanged();
    }

    internal override void RefreshNamedChildren()
    {
        GraphicalUiElement? previousText = textComponent;
        int? lettersShown = coreTextObject?.MaxLettersToShow;
        textComponent = FindNamedChild("TextInstance", textComponent);
        coreTextObject = textComponent?.RenderableComponent as IFormsText;

        GraphicalUiElement? previousIndicator = continueIndicatorInstance;
        // it's okay if this is null
        continueIndicatorInstance = FindInVisual("ContinueIndicatorInstance");

        if (!IsRefreshingAfterReload)
        {
            return;
        }

        if (previousIndicator != null && continueIndicatorInstance != null && previousIndicator != continueIndicatorInstance)
        {
            continueIndicatorInstance.Visible = previousIndicator.Visible;
        }

        if (textComponent != previousText && textComponent != null && coreTextObject != null && currentPageText.Length > 0)
        {
            SetPageText();
            coreTextObject.MaxLettersToShow = lettersShown ?? coreTextObject.DisplayedLetterCount;
        }
#if !FRB
        if (coreTextObject == null)
        {
            isTyping = false;
        }
#endif
    }

    // A Visual made from a file lists its instances apart from Children, so a child added to it in code is only in Children.
    private GraphicalUiElement? FindInVisual(string name) =>
        Visual.GetGraphicalUiElementByName(name) ?? Visual.Children.FirstOrDefault(child => child.Name == name);

    // Finds children added after the Visual was assigned. One that is not there keeps the current child, since a hot
    // reload can have removed TextInstance until the next one.
    private void FindChildrenAddedLater()
    {
        textComponent = FindInVisual("TextInstance") ?? textComponent;
        coreTextObject = textComponent?.RenderableComponent as IFormsText;
        continueIndicatorInstance = FindInVisual("ContinueIndicatorInstance") ?? continueIndicatorInstance;
    }

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        base.ReactToVisualRemoved();
        _isPageFullyShown = false;

        // FRB1 only: these lambdas cannot be unsubscribed when the Visual is replaced, so the old
        // Visual keeps driving this control after a swap (see #6208). Not fixed until a FRB1 project needs it.
#if !FRB
        Visual.Click -= this.HandleClick;
#endif
    }

    #endregion

    #region Show Methods
    /// <summary>
    /// Shows the dialog box (adds it to managers and sets IsVisible to true) and begins showing the text.
    /// </summary>
    /// <param name="text">The text to print out, either immediately or letter-by-letter according to LettersPerSecond.</param>
    /// <param name="frbLayer">The FlatRedBall Layer to add the DialogBox to. If null, the dialog box will not be layered. This will attempt to use a Gum layer matching the FRB layer. This will automatically work if the Layer has been added through the FlatRedBall Editor.</param>
    public void Show(string text, Layer? frbLayer = null)
    {
        // Delegate to the IEnumerable overload which calls ConvertToPages on each
        // entry; doing it here too would double-paginate.
        Show(new[] { text }, frbLayer);
    }

    public void Show(IEnumerable<string> pages, Layer? frbLayer = null)
    {
        ShowVisual(frbLayer);

        Pages.Clear();
#if FRB
        showLetterTweener?.Stop();
#else
        isTyping = false;
#endif

        showNextPageOnDismissedPage = true;
        if (pages.Any())
        {
            foreach(var page in pages)
            {
                // Each entry is a caller-supplied page break, but if the entry
                // itself overflows the visual's height it gets split further.
                AddPages(page);
            }

            ShowNextPage();
        }
    }

    // base.Show uses the (obsolete) AddToManagers path which sets up rendering
    // but does not parent the Visual into GumService.Default.Root. The per-frame
    // pump (GumService.Update -> FormsUtilities.AnimateRoots) walks only Root and the popup/modal roots, so
    // without this the typewriter (IUpdateEveryFrame.Activity) never ticks.
    // Skipped under FRB — that runtime has its own pump path via base.Show.
    // Parents first, so base.Show sees a managed ancestor and does not also register the
    // renderable as a top-level layer item, which would draw the dialog twice.
    private void ShowVisual(Layer? frbLayer)
    {
        EnsureVisualInRoot();
#pragma warning disable CS0618 // DialogBox's layer overloads are built on the obsolete Show(Layer)
        base.Show(frbLayer);
#pragma warning restore CS0618
        // Before the pages are split, which measures TextInstance.
        FindChildrenAddedLater();
    }

    private void EnsureVisualInRoot()
    {
#if !FRB
        if (Visual == null || Visual.Parent != null) return;
        var root = global::RenderingLibrary.IGumService.Default?.Root;
        if (root != null && !root.Children.Contains(Visual))
        {
            root.Children.Add(Visual);
        }
#endif
    }

    /// <summary>
    /// Shows the dialog box (adds it to managers and sets IsVisible to true) and begins showing the text.
    /// </summary>
    /// <param name="text">The text to print out, either immediately or letter-by-letter according to LettersPerSecond.</param>
    /// <returns>A task which completes when the text has been displayed and the DialogBox has been dismissed.</returns>
    public Task ShowAsync(string text)
    {
        // Delegate to the IEnumerable overload which calls ConvertToPages on each
        // entry; doing it here too would double-paginate.
        return ShowAsync(new[] { text });
    }


    public async Task ShowAsync(IEnumerable<string> pages, Layer? frbLayer = null)
    {
        ShowVisual(frbLayer);

        Pages.Clear();
#if FRB
        showLetterTweener?.Stop();
#else
        isTyping = false;
#endif

        showNextPageOnDismissedPage = false;
        if (pages.Any())
        {
            foreach (var page in pages)
            {
                AddPages(page);
            }
            await StartShowAllPagesLoop();
        }
    }

    public async Task ShowAsync(IEnumerable<DialogPageTask> pageTasks, Layer? frbLayer = null)
    {
        ShowVisual(frbLayer);

        Pages.Clear();
#if FRB
        showLetterTweener?.Stop();
#else
        isTyping = false;
#endif

        showNextPageOnDismissedPage = false;
        if (pageTasks.Any())
        {
            this.Pages.AddRange(pageTasks);
            await StartShowAllPagesLoop();
        }
    }

    // September 28, 2023
    // Vic asks - why do we 
    // have ShowDialog? Is it
    // to match the ShowDialog 
    // from the base FrameworkElement?
    // If so, what's the point because
    // this doesn't override the base parameters.
    // It requires pages. 
    [Obsolete("Use ShowAsync")]
    public async Task<bool?> ShowDialog(IEnumerable<string> pageTasks, Layer? frbLayer = null)
    {
#if DEBUG
        if (Visual == null)
        {
            throw new InvalidOperationException("Visual must be set before calling Show");
        }
#endif
        await ShowAsync(pageTasks, frbLayer);

        this.Close();

        return null;
    }

#if FRB
    // See comment above about why this is obsolete.
    [Obsolete("Use ShowAsync")]
    public async Task<bool?> ShowDialog(IEnumerable<DialogPageTask> pageTasks, Layer? frbLayer = null)
    {
#if DEBUG
        if (Visual == null)
        {
            throw new InvalidOperationException("Visual must be set before calling Show");
        }
#endif
        var semaphoreSlim = new SemaphoreSlim(1);

        void HandleRemovedFromManagers(object? sender, EventArgs args) => semaphoreSlim.Release();
        Visual.RemovedFromGuiManager += HandleRemovedFromManagers;

        semaphoreSlim.Wait();
        await ShowAsync(pageTasks, frbLayer);
        await semaphoreSlim.WaitAsync();

        Visual.RemovedFromGuiManager -= HandleRemovedFromManagers;
        // for now, return null, todo add dialog results

        semaphoreSlim.Dispose();

        return null;
    }
#endif


    public void ShowNextPage(bool forceImmediatePrint = false)
    {
        var page = Pages.FirstOrDefault();

        if(page != null)
        {
            // Removed first: showing it can raise FinishedTypingPage, whose handler can advance or dismiss.
            Pages.RemoveAt(0);
            ShowInternal(page.Page ?? string.Empty, forceImmediatePrint, page.IsTranslated);
        }
    }

    // Splits one entry into the pages that fit the text box and queues them. The split measures the
    // translated text, since a key is short and its translation is what has to fit.
    private void AddPages(string page)
    {
        string translated = TranslateAsTextAssignment(TextComponent, page) ?? page;
        string[] pieces = ConvertToPages(translated);

        if (pieces.Length == 1)
        {
            // It fits: keep the original so it is translated when shown and follows a language change.
            Pages.Add(new DialogPageTask { Page = page });
        }
        else
        {
            // The pieces are slices of one language's translation, so they are shown as-is: looked up
            // again they would be missing keys ("(loc)" suffix) and could not follow a language change.
            foreach (var piece in pieces)
            {
                Pages.Add(new DialogPageTask { Page = piece, IsTranslated = true });
            }
        }
    }

    // Ends the page that is showing, so a later Activity tick or TakingInput change cannot act on it.
    // Under FRB this does not stop typing: FRB types with a tweener, and FRB projects use their own DialogBox.cs,
    // so Dismiss and Close do not stop that tweener here.
    private void EndPage()
    {
        _isPageFullyShown = false;
#if !FRB
        isTyping = false;
#endif
    }

    bool wasLastAdvancePressPrintImmediate = false;
    private async Task StartShowAllPagesLoop()
    {
        var page = Pages.FirstOrDefault();
        wasLastAdvancePressPrintImmediate = false;

        while (page != null)
        {
            // remove it before calling ShowInternal so that the dialog box hides if there are no pages
            Pages.RemoveAt(0);
            if(page.Task != null)
            {
                SetVisibleFromPages(false);
                this.IsFocused = false;
                await page.Task();

                // special case if ending on a dialog:
                if(Pages.Count == 0)
                {
#if FRB
                    LastTimeDismissed = TimeManager.CurrentTime;
#else
                    LastTimeDismissed = global::RenderingLibrary.IGumService.Default?.GameTime ?? 0;
#endif
                    PageAdvanced?.Invoke(this, EventArgs.Empty);
                    FinishedShowing?.Invoke(this, EventArgs.Empty);
                }
            }
            else
            {
                SetVisibleFromPages(true);
                // todo - do we want to always focus it?
                // Update August 9, 2023 - no, don't always 
                // focus it. The user may have intentionally 
                // unfocused:
                //this.IsFocused = true;

                var semaphoreSlim = new SemaphoreSlim(1);

                void ReleaseSemaphor(object? sender, EventArgs args) => 
                    semaphoreSlim.Release();

                this.PageAdvanced += ReleaseSemaphor;

                semaphoreSlim.Wait();
                ShowInternal(page.Page ?? string.Empty, forceImmediatePrint: wasLastAdvancePressPrintImmediate, isTranslated: page.IsTranslated);

                await semaphoreSlim.WaitAsync();
                semaphoreSlim.Dispose();
                this.PageAdvanced -= ReleaseSemaphor;

            }
            page = Pages.FirstOrDefault();
        }
    }

    // Goes through the component instead of the core text object to force a layout refresh if necessary.
    private void SetPageText() =>
        TextComponent.SetProperty(_isCurrentPageTranslated ? "TextNoTranslate" : "Text", currentPageText);

    // Whether the pages showed or hid this dialog.
    ValueOverProject<bool> _visibleFromPages;
    bool _hasShownPage;
    bool _keptIndicatorVisible;
    int? _keptLettersToShow;

    private void SetVisibleFromPages(bool isVisible)
    {
        _visibleFromPages.Written(IsVisible, isVisible, Visual, nameof(Visual.Visible));
        _hasShownPage = true;
        IsVisible = isVisible;
    }

    private protected override void KeepOwnPartValues()
    {
        base.KeepOwnPartValues();
        HoldVisibility(Visual);
        _visibleFromPages.Keep(IsVisible);
        _keptIndicatorVisible = continueIndicatorInstance?.Visible == true;
        _keptLettersToShow = coreTextObject?.MaxLettersToShow;
    }

    private protected override void PutBackOwnPartValues()
    {
        base.PutBackOwnPartValues();
        if (_hasShownPage && textComponent != null && coreTextObject != null)
        {
            SetPageText();
            coreTextObject.MaxLettersToShow = _keptLettersToShow;
        }
        if (_hasShownPage && continueIndicatorInstance != null)
        {
            continueIndicatorInstance.Visible = _keptIndicatorVisible;
        }
        if (_visibleFromPages.IsPutBackOver(IsVisible))
        {
            IsVisible = _visibleFromPages.Own;
        }
    }

    // The only place that decides whether the continue indicator shows.
    private void UpdateContinueIndicator()
    {
        if (continueIndicatorInstance != null)
        {
            continueIndicatorInstance.Visible = _isPageFullyShown && TakingInput;
        }
    }

    private void HandlePageFullyShown()
    {
        _isPageFullyShown = true;
        UpdateContinueIndicator();
        FinishedTypingPage?.Invoke(this, EventArgs.Empty);
    }

    private void ShowInternal(string text, bool forceImmediatePrint, bool isTranslated)
    {
        FindChildrenAddedLater();

        // Every show path ends here, so Glyph tags become their character before letters are counted.
        text = BbCodeParser.ReplaceGlyphTags(text);

        SetVisibleFromPages(true);

        currentPageText = text;
        _isCurrentPageTranslated = isTranslated;
        _isPageFullyShown = false;

#if FRB
        showLetterTweener?.Stop();
#else
        isTyping = false;
#endif
        SetPageText();

        // The component translated the text and stripped its tags, so count what it holds rather than
        // the untranslated input: a translation can be longer or shorter than the key.
        var strippedLength = CoreTextObject.DisplayedLetterCount;

        var shouldPrintCharacterByCharacter = LettersPerSecond > 0 && !forceImmediatePrint;
        if(shouldPrintCharacterByCharacter)
        {
            CoreTextObject.MaxLettersToShow = 0;

            UpdateContinueIndicator();

#if FRB
            var allTextShownState = new global::Gum.DataTypes.Variables.StateSave();
            allTextShownState.Variables.Add(new global::Gum.DataTypes.Variables.VariableSave
            {
                Name = "TextInstance.MaxLettersToShow",
                Value = strippedLength,
                SetsValue = true
            });

            var duration = strippedLength / (float)LettersPerSecond;

            showLetterTweener = this.Visual.InterpolateTo(NoTextShownState, allTextShownState, duration, InterpolationType.Linear, Easing.Out);
            showLetterTweener.Ended += HandlePageFullyShown;
#else
            typingElapsedSeconds = 0;
            isTyping = true;
            // Typing needs Activity every frame (IUpdateEveryFrame.IsActivityNeeded), which ancestors
            // that already went idle would otherwise skip.
            Visual.InvalidateSubtreeCaches();
#endif
        }
        else
        {
            CoreTextObject.MaxLettersToShow = strippedLength;
            HandlePageFullyShown();
        }
    }

#if !FRB
    bool Gum.Wireframe.IUpdateEveryFrame.IsActivityNeeded => isTyping;

    void Gum.Wireframe.IUpdateEveryFrame.Activity(double secondDifference)
    {
        if (!isTyping) return;

        typingElapsedSeconds += secondDifference;

        // Read the length every frame: the text can be replaced while typing (a language change
        // re-translates it), so a count stored in ShowInternal would go stale.
        var targetLetterCount = CoreTextObject.DisplayedLetterCount;
        var lettersToShow = (int)(typingElapsedSeconds * (LettersPerSecond ?? 0));
        if (lettersToShow >= targetLetterCount)
        {
            lettersToShow = targetLetterCount;
            isTyping = false;
            CoreTextObject.MaxLettersToShow = lettersToShow;
            HandlePageFullyShown();
        }
        else
        {
            CoreTextObject.MaxLettersToShow = lettersToShow;
        }
    }
#endif

    private string[] ConvertToPages(string text)
    {
        // Glyph tags become their character first so pagination measures the real text. Lines come back with '\n'
        // breaks only, so a '\r' would be a letter the tag indexes count and no line holds.
        text = BbCodeParser.ReplaceGlyphTags(text).Replace("\r\n", "\n");

        var maxNumberOfLines = this.CoreTextObject.MaxNumberOfLines;
        var oldVerticalMode = this.TextComponent.TextOverflowVerticalMode;
        var heightLimitsLines = oldVerticalMode == TextOverflowVerticalMode.TruncateLine &&
            this.TextComponent.HeightUnits != global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;

        // With a maximum of 0 lines no page can show anything, so there is nothing to split.
        if((maxNumberOfLines == null && !heightLimitsLines) || maxNumberOfLines == 0)
        {
            // it can show any number of lines, it's up to the user to handle spillover
            // by limiting the page length or by expanding the dialog box.
            return new string[] { text };
        }
        else
        {
            // Tags are written back into each page by stripped index, which counts no newlines.
            var foundTagsWithoutNewlines = BbCodeParser.Parse(text.Replace("\n", ""), BbCodeParser.KnownTags);

            // Lifted while measuring, so the lines past it are found and go on the following pages.
            this.CoreTextObject.MaxNumberOfLines = null;

            // The text is already translated, so it is set with TextNoTranslate: it must not be looked up again.
            List<string> allLines;
            int plainLinesPerPage;
            // The top of every line, and one past the last, as the Text draws the whole text. Null when no tag changes
            // a line's size, so every page takes the box's plain line count.
            float[]? lineTops = null;
            float pageHeight = float.PositiveInfinity;

            try
            {
                if (!HasSizeChangingTag(foundTagsWithoutNewlines))
                {
                    var withRemovedTags = BbCodeParser.RemoveTags(text, BbCodeParser.Parse(text, BbCodeParser.KnownTags));

                    allLines = new List<string>();
                    this.TextComponent.TextOverflowVerticalMode = TextOverflowVerticalMode.SpillOver;
                    // Through the component, which also clears the runs of the text shown before: they would change the wrap.
                    this.TextComponent.SetProperty("TextNoTranslate", withRemovedTags);
                    CoreTextObject.UpdateLines(allLines);
                    this.TextComponent.TextOverflowVerticalMode = oldVerticalMode;

                    plainLinesPerPage = CoreTextObject.WrappedText.Count;
                }
                else
                {
                    // Every line of the whole text, wrapped and stacked with the sizes its runs draw at ([FontScale],
                    // [FontSize], [Font]...), measured once.
                    this.TextComponent.TextOverflowVerticalMode = TextOverflowVerticalMode.SpillOver;
                    this.TextComponent.SetProperty("TextNoTranslate", text);
                    allLines = new List<string>(CoreTextObject.WrappedText);
                    lineTops = new float[allLines.Count + 1];
                    Func<int, float> getLineTop = CoreTextObject.GetDrawnLineTopReader();
                    for (int i = 0; i < lineTops.Length; i++)
                    {
                        lineTops[i] = getLineTop(i);
                    }
                    this.TextComponent.TextOverflowVerticalMode = oldVerticalMode;

                    plainLinesPerPage = allLines.Count;
                    if (heightLimitsLines)
                    {
                        // The box's capacity in plain lines, measured on as many one-letter lines as the text has (the text
                        // itself can be shorter than the box), and the height those lines take: a page takes no more lines
                        // and no more height.
                        this.TextComponent.SetProperty("TextNoTranslate", string.Join("\n", Enumerable.Repeat("x", allLines.Count)));
                        plainLinesPerPage = CoreTextObject.WrappedText.Count;
                        pageHeight = CoreTextObject.GetDrawnLineTop(plainLinesPerPage);

                        // The Text holds the text again, not the measuring lines.
                        this.TextComponent.SetProperty("TextNoTranslate", text);
                    }
                }
            }
            finally
            {
                // A layout above can run a game's SizeChanged handler, which can throw.
                this.CoreTextObject.MaxNumberOfLines = maxNumberOfLines;
                this.TextComponent.TextOverflowVerticalMode = oldVerticalMode;
            }

            if (maxNumberOfLines != null)
            {
                // The layouts above sized the text to all of its lines.
                this.TextComponent.UpdateLayout();
            }

            plainLinesPerPage = Math.Min(plainLinesPerPage, maxNumberOfLines ?? int.MaxValue);

            if (allLines.Count <= plainLinesPerPage
                && (lineTops == null || lineTops[allLines.Count] <= pageHeight + .5f))
            {
                // no need to break it up
                return new string[] { text };
            }

            var pages = new List<string>();
            var pageLines = new List<string>();
            var pageLineStarts = new List<int>();
            int absoluteLineNumber = 0;
            int strippedTextCount = 0;
            while (absoluteLineNumber < allLines.Count)
            {
                // A page always holds at least one line, even one taller than the box.
                int fittingCount = Math.Max(1, Math.Min(plainLinesPerPage, allLines.Count - absoluteLineNumber));
                while (lineTops != null && fittingCount > 1
                    && lineTops[absoluteLineNumber + fittingCount] - lineTops[absoluteLineNumber] > pageHeight + .5f)
                {
                    fittingCount--;
                }

                strippedTextCount = FillPageLines(allLines, absoluteLineNumber, fittingCount, strippedTextCount, pageLines, pageLineStarts);
                absoluteLineNumber += fittingCount;

                // A page drops the blank lines it ends in: they show nothing, and as lines past the last one shown
                // they make a TruncateLine Text draw its ellipsis (#8347).
                int pageEnd = strippedTextCount;
                while (pageLines.Count > 1 && string.IsNullOrWhiteSpace(pageLines[pageLines.Count - 1]))
                {
                    pageEnd = pageLineStarts[pageLineStarts.Count - 1];
                    pageLines.RemoveAt(pageLines.Count - 1);
                    pageLineStarts.RemoveAt(pageLineStarts.Count - 1);
                }

                // Tags are written back per page, not per line, so a tag spanning lines or pages styles every
                // character it covers (#8319).
                string page = BbCodeParser.AddTags(pageLines, pageLineStarts, pageEnd, foundTagsWithoutNewlines);
                if (heightLimitsLines)
                {
                    page += "\n";
                }
                else if (pageLines.Count == 1 && string.IsNullOrWhiteSpace(pageLines[0]))
                {
                    // A Text sized to its lines would be a blank line too tall with a newline, and has no height when
                    // empty, so a blank page holds a space.
                    page = " ";
                }
                pages.Add(page);
            }

            return pages.ToArray();
        }
    }

    // Tags that never change a letter's size or a line's height. Any other tag ([FontScale], [FontSize], [Font],
    // [IsBold], [IsItalic], [OutlineThickness], [LineHeightMultiplier], a [State] that may set any of them, [Custom])
    // makes pagination measure the lines as drawn.
    static readonly HashSet<string> SizeNeutralTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Alpha", "Red", "Green", "Blue", "Color", "Link", "HasDropshadow", "UseFontSmoothing",
    };

    private static bool HasSizeChangingTag(List<FoundTag> tags)
    {
        foreach (var tag in tags)
        {
            if (!SizeNeutralTags.Contains(tag.Name))
            {
                return true;
            }
        }
        return false;
    }

    // Fills the page's lines (the hard break a line ends in and a trailing space dropped) and the stripped index each
    // starts at, and returns the stripped index just past the last line. AddTags joins the lines with '\n' itself, and
    // the stripped indexes count no newlines (#9002).
    private static int FillPageLines(List<string> allLines, int firstLine, int count, int firstLineStart,
        List<string> pageLines, List<int> pageLineStarts)
    {
        pageLines.Clear();
        pageLineStarts.Clear();
        int start = firstLineStart;
        for (int i = 0; i < count; i++)
        {
            var line = allLines[firstLine + i] ?? string.Empty;
            if (line.EndsWith("\n"))
            {
                line = line.Substring(0, line.Length - 1);
            }
            pageLineStarts.Add(start);
            start += line.Length;
            pageLines.Add(line.EndsWith(" ") ? line.Substring(0, line.Length - 1) : line);
        }
        return start;
    }

#endregion

    #region Event Handler Methods

    private void HandleClick(object? sender, EventArgs args)
    {
        if(AdvancePageInputPredicate == null)
        {
            ReactToConfirmInput();
        }
    }

    /// <summary>
    /// This makes the next page auto-show when pushing input on an already-typed out page.
    /// This should be true if doing a normal Show call, but false if in an async call since
    /// the async call will internally loop through all pages.
    /// </summary>
    bool showNextPageOnDismissedPage = true;
    private void ReactToConfirmInput()
    {
        if (TakingInput)
        {
            Advance();
        }
    }

    private void ReactToCancelInput()
    {
        if (TakingInput)
        {
            Advance(printNextPageImmediately: TypeNextPageImmediatelyOnCancelPush);
        }
    }

    /// <summary>
    /// Does what a click on the dialog box does: finishes the page if it is typing, otherwise shows the next page, or
    /// dismisses after the last one. Works without focus, with <see cref="AdvancePageInputPredicate"/> set and when
    /// <see cref="TakingInput"/> is false. Call it only while the dialog box is showing.
    /// </summary>
    public void Advance() => Advance(printNextPageImmediately: false);

    private void Advance(bool printNextPageImmediately)
    {
        wasLastAdvancePressPrintImmediate = printNextPageImmediately;
        //var hasMoreToType = coreTextObject.MaxLettersToShow < currentPageText?.Length;

        // Count displayed letters: tags are not letters
        var hasMoreToType = CoreTextObject.MaxLettersToShow < CoreTextObject.DisplayedLetterCount;
        if (hasMoreToType)
        {
#if FRB
            showLetterTweener?.Stop();
#else
            isTyping = false;
#endif

            CoreTextObject.MaxLettersToShow = CoreTextObject.DisplayedLetterCount;
            HandlePageFullyShown();
        }
        else if (Pages.Count > 0)
        {
            // Leaving this page ends its typing. The async loop resumes after this returns, so until it
            // does a tick must not finish a page that was already advanced past.
            EndPage();
            if (showNextPageOnDismissedPage)
            {
                ShowNextPage(printNextPageImmediately);
            }

            PageAdvanced?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            Dismiss();
        }
    }

    public void Dismiss()
    {
        EndPage();
        SetVisibleFromPages(false);
#if FRB
        LastTimeDismissed = TimeManager.CurrentTime;
#else
        LastTimeDismissed = global::RenderingLibrary.IGumService.Default?.GameTime ?? 0;
#endif
        PageAdvanced?.Invoke(this, EventArgs.Empty);
        // Finish cleanup BEFORE raising FinishedShowing so a handler that re-shows the
        // dialog (e.g. a chained sequence of dialogs) is not undone by the state reset
        // below. Matches the async path, which fires the event only after the show loop ends.
        this.Pages.Clear();
        IsFocused = false;
        FinishedShowing?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    protected override void ReactToClosed()
    {
        base.ReactToClosed();
        EndPage();
    }

    public void OnFocusUpdatePreview(RoutedEventArgs args)
    {
    }

    public void OnLoseFocus()
    {
        IsFocused = false;
    }

    public void DoKeyboardAction(IInputReceiverKeyboard keyboard)
    {
#if !FRB
        ReceiveInput();

        //var shift = keyboard.IsShiftDown;
        //var ctrl = keyboard.IsCtrlDown;
        //var alt = keyboard.IsAltDown;




        //// This allocates. We could potentially make this return 
        //// an IList or List. That's a breaking change for a tiny amount
        //// of allocation....what to do....

        //// Handle all the special situations only based on Keyboard.GetState
        ////   Situations: LEFT, HOME, END, BACK (Backspace), RIGHT, UP, DOWN, DELETE, CTRL+C, CTRL+X, CTRL+V, CTRL+A
        //foreach (Keys key in keyboard.KeysTyped)
        //{
        //    HandleKeyDown(key, shift, alt, ctrl);
        //}

        //// String of letters typed and captured via the TextInput() Monogame event
        //var stringTyped = keyboard.GetStringTyped();

        //if (stringTyped != null)
        //{
        //    for (int i = 0; i < stringTyped.Length; i++)
        //    {
        //        // If a \t character is here it could be from..
        //        // * pressing tab
        //        // * repeat rate tab
        //        // * paste
        //        // If AcceptsTab is false, we should ignore tabs altogether
        //        // Maybe in the future we can inspect if it was pasted but this
        //        // is trickier because we are relying on the Windows implementation.
        //        // receiver could get nulled out by itself when something like enter is pressed
        //        var character = stringTyped[i];
        //        if (character != '\t' || AcceptsTab)
        //        {
        //            HandleCharEntered(character);
        //        }
        //    }
        //}
#endif
    }

#endregion

    #region IInputReceiver Methods

    public void OnFocusUpdate()
    {
#if !FRB
        // A disabled control can hold focus (AllowFocusWhenDisabled) but does not act on input.
        if (!IsEnabled)
        {
            FocusUpdate?.Invoke(this);
            return;
        }
#endif
        if(AdvancePageInputPredicate != null)
        {
            if(AdvancePageInputPredicate())
            {
                ReactToConfirmInput();
            }
        }
        else
        {

            var gamepads = FrameworkElement.GamePadsForUiControl;
            for (int i = 0; i < gamepads.Count; i++)
            {
                var gamepad = gamepads[i];

#if FRB
                var inputDevice = gamepad as IInputDevice;

                if(inputDevice.DefaultConfirmInput.WasJustPressed)
                {
                    ReactToConfirmInput();
                }

                if(inputDevice.DefaultCancelInput.WasJustPressed)
                {
                    ReactToCancelInput();
                }
#else

                if(gamepad.ButtonPushed(GamepadButton.A))
                {
                    ReactToConfirmInput();
                }

                if(gamepad.ButtonPushed(GamepadButton.B))
                {
                    ReactToCancelInput();
                }
#endif
            }

#if FRB
            var genericGamepads = GuiManager.GenericGamePadsForUiControl;
            for(int i = 0; i < genericGamepads.Count; i++)
            {
                var gamepad = genericGamepads[i];

                var inputDevice = gamepad as IInputDevice;

                if (inputDevice.DefaultConfirmInput.WasJustPressed)
                {
                    ReactToConfirmInput();
                }

                if(inputDevice.DefaultCancelInput.WasJustPressed)
                {
                    ReactToCancelInput();
                }
            }
            var keyboardAsInputDevice = InputManager.Keyboard as IInputDevice;

            if(keyboardAsInputDevice.DefaultPrimaryActionInput.WasJustPressed)
            {
                ReactToConfirmInput();
            }
            if(keyboardAsInputDevice.DefaultCancelInput.WasJustPressed)
            {
                ReactToCancelInput();
            }
#else
            foreach (var keyboard in KeyboardsForUiControl)
            {
                foreach (var combo in FrameworkElement.ClickCombos)
                {
                    if (combo.IsComboPushed())
                    {
                        ReactToConfirmInput();
                        break;
                    }
                }
                // todo - customize this, for now let's go with ESC
                if(keyboard.KeyPushed(Input.Keys.Escape))
                {
                    ReactToCancelInput();
                }
            }

#endif
        }

        // Navigation out of the dialog (Tab/Shift+Tab, arrows, d-pad) works like any other focusable control,
        // independent of how the advance input is configured. Confirm may have dismissed the dialog, and one
        // navigation call may have moved focus, so each step checks that this dialog still holds focus.
        var navigationGamepads = FrameworkElement.GamePadsForUiControl;
        for (int i = 0; i < navigationGamepads.Count && IsFocused; i++)
        {
            HandleGamepadNavigation(navigationGamepads[i]);
        }
#if FRB
        var navigationGenericGamepads = GuiManager.GenericGamePadsForUiControl;
        for (int i = 0; i < navigationGenericGamepads.Count && IsFocused; i++)
        {
            HandleGamepadNavigation(navigationGenericGamepads[i]);
        }
#else
        if (IsFocused)
        {
            HandleKeyboardFocusUpdate();
        }
#endif

        FocusUpdate?.Invoke(this);
    }

    public void OnGainFocus()
    {
    }

    public void LoseFocus()
    {
    }

    public void ReceiveInput()
    {
    }

    public void HandleKeyDown(Keys key, bool isShiftDown, bool isAltDown, bool isCtrlDown)
    {

    }

    public void HandleCharEntered(char character)
    {

    }

#endregion

    #region UpdateTo Methods

    private void UpdateToIsFocused()
    {
        UpdateState();

        if (isFocused)
        {
            if (InteractiveGue.CurrentInputReceiver != this)
            {
                InteractiveGue.CurrentInputReceiver = this;
            }
        }

        else if (!isFocused)
        {
            if (InteractiveGue.CurrentInputReceiver == this)
            {
                InteractiveGue.CurrentInputReceiver = null;
            }

            // Vic says - why do we need to deselect when it loses focus? It could stay selected
            //SelectionLength = 0;
        }
    }

    #endregion
}
