using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;
using mRemoteNG.Freeterm.Terminal;
using NUnit.Framework;

namespace mRemoteNGTests.Freeterm;

public class FreetermTerminalTests
{
    private const string Esc = "\u001b";
    private TerminalScreen _screen;
    private AnsiParser _parser;
    private List<string> _replies;

    [SetUp]
    public void Setup()
    {
        _screen = new TerminalScreen(20, 5);
        _parser = new AnsiParser(_screen);
        _replies = new List<string>();
        _parser.Reply += _replies.Add;
    }

    [Test]
    public void PlainTextAndNewLines()
    {
        _parser.Feed("hello\r\nworld");
        Assert.That(_screen.LineText(0), Is.EqualTo("hello"));
        Assert.That(_screen.LineText(1), Is.EqualTo("world"));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((5, 1)));
    }

    [Test]
    public void TextWrapsAtTheRightEdgeOnlyWhenMoreArrives()
    {
        _parser.Feed(new string('a', 20));
        Assert.That(_screen.CursorY, Is.EqualTo(0), "a full line does not move down by itself");
        _parser.Feed("b");
        Assert.That(_screen.LineText(1), Is.EqualTo("b"));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((1, 1)));
    }

    [Test]
    public void CursorAddressingAndErasing()
    {
        _parser.Feed("0123456789");
        _parser.Feed(Esc + "[1;4H" + Esc + "[K");
        Assert.That(_screen.LineText(0), Is.EqualTo("012"));
        _parser.Feed(Esc + "[3;2Hxy" + Esc + "[1D" + Esc + "[1Az");
        Assert.That(_screen.LineText(2), Is.EqualTo(" xy"));
        Assert.That(_screen.Line(1)[2].Char, Is.EqualTo('z'));
        _parser.Feed(Esc + "[2J");
        Assert.That(_screen.LineText(2), Is.Empty);
    }

    [Test]
    public void ColoursFromTheServerAreKept()
    {
        _parser.Feed(Esc + "[31mR" + Esc + "[1;92;44mG" + Esc + "[38;5;200mP" + Esc + "[38;2;1;2;3mT" + Esc + "[0mN");
        TerminalCell[] line = _screen.Line(0);
        Assert.That(line[0].Foreground, Is.EqualTo(1));
        Assert.That(line[1].Foreground, Is.EqualTo(10));
        Assert.That(line[1].Background, Is.EqualTo(4));
        Assert.That(line[1].Flags & CellFlags.Bold, Is.EqualTo(CellFlags.Bold));
        Assert.That(line[2].Foreground, Is.EqualTo(200));
        Assert.That(TerminalColors.ToRgb(line[3].Foreground), Is.EqualTo((1, 2, 3)));
        Assert.That(line[4].Foreground, Is.EqualTo(TerminalColors.Default));
        Assert.That(line[4].Flags, Is.EqualTo(CellFlags.None));
    }

    [Test]
    public void PaletteColours()
    {
        Assert.That(TerminalColors.ToRgb(16), Is.EqualTo((0, 0, 0)));
        Assert.That(TerminalColors.ToRgb(231), Is.EqualTo((255, 255, 255)));
        Assert.That(TerminalColors.ToRgb(196), Is.EqualTo((255, 0, 0)));
        Assert.That(TerminalColors.ToRgb(232), Is.EqualTo((8, 8, 8)));
        Assert.That(TerminalColors.IsRgb(TerminalColors.Rgb(0, 0, 0)), Is.True);
    }

    [Test]
    public void LinesThatScrollOffGoToTheHistory()
    {
        for (int i = 1; i <= 8; i++) _parser.Feed("line" + i + (i < 8 ? "\r\n" : ""));
        Assert.That(_screen.HistoryCount, Is.EqualTo(3));
        Assert.That(TerminalScreen.TextOf(_screen.HistoryLine(0)), Is.EqualTo("line1"));
        Assert.That(_screen.LineText(0), Is.EqualTo("line4"));
        Assert.That(_screen.LineText(4), Is.EqualTo("line8"));
        Assert.That(TerminalScreen.TextOf(_screen.ViewLine(0, 3)), Is.EqualTo("line1"));
        Assert.That(TerminalScreen.TextOf(_screen.ViewLine(4, 3)), Is.EqualTo("line5"));
        Assert.That(_screen.ViewLine(0, 4), Is.Null);
    }

    [Test]
    public void TheAlternateScreenGivesTheMainOneBack()
    {
        _parser.Feed("shell$ vi");
        _parser.Feed(Esc + "[?1049h" + Esc + "[2;2Heditor");
        Assert.That(_screen.AlternateActive, Is.True);
        Assert.That(_screen.LineText(0), Is.Empty);
        Assert.That(_screen.LineText(1), Is.EqualTo(" editor"));
        for (int i = 0; i < 10; i++) _parser.Feed("\r\n");
        Assert.That(_screen.HistoryCount, Is.EqualTo(0), "a full-screen program leaves no history");
        _parser.Feed(Esc + "[?1049l");
        Assert.That(_screen.AlternateActive, Is.False);
        Assert.That(_screen.LineText(0), Is.EqualTo("shell$ vi"));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((9, 0)));
    }

    [Test]
    public void ScrollRegionKeepsTheLinesOutsideIt()
    {
        _parser.Feed("top\r\na\r\nb\r\nc\r\nbottom");
        _parser.Feed(Esc + "[2;4r" + Esc + "[4;1H\n");
        Assert.That(_screen.LineText(0), Is.EqualTo("top"));
        Assert.That(_screen.LineText(1), Is.EqualTo("b"));
        Assert.That(_screen.LineText(2), Is.EqualTo("c"));
        Assert.That(_screen.LineText(3), Is.Empty);
        Assert.That(_screen.LineText(4), Is.EqualTo("bottom"));
        Assert.That(_screen.HistoryCount, Is.EqualTo(0));
        _parser.Feed(Esc + "[2;1H" + Esc + "[L");
        Assert.That(_screen.LineText(1), Is.Empty);
        Assert.That(_screen.LineText(2), Is.EqualTo("b"));
        Assert.That(_screen.LineText(4), Is.EqualTo("bottom"));
        _parser.Feed(Esc + "[M");
        Assert.That(_screen.LineText(1), Is.EqualTo("b"));
    }

    [Test]
    public void InsertingAndDeletingCharacters()
    {
        _parser.Feed("abcdef" + Esc + "[1;3H" + Esc + "[2@");
        Assert.That(_screen.LineText(0), Is.EqualTo("ab  cdef"));
        _parser.Feed(Esc + "[3P");
        Assert.That(_screen.LineText(0), Is.EqualTo("abdef"));
        _parser.Feed(Esc + "[2X");
        Assert.That(_screen.LineText(0), Is.EqualTo("ab  f"));
    }

    [Test]
    public void TheTerminalAnswersWhereTheCursorIs()
    {
        _parser.Feed("abc\r\nde" + Esc + "[6n");
        Assert.That(_replies, Is.EqualTo(new[] { Esc + "[2;3R" }));
    }

    [Test]
    public void Utf8SplitBetweenTwoPacketsIsOneCharacter()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("año €");
        _parser.Feed(bytes, 0, 2);          // "a" and the first byte of "ñ"
        _parser.Feed(bytes, 2, bytes.Length - 2);
        Assert.That(_screen.LineText(0), Is.EqualTo("año €"));
    }

    [Test]
    public void TitlesAndUnknownSequencesNeverReachTheScreen()
    {
        _parser.Feed(Esc + "]0;my title\u0007" + "a" + Esc + "]2;other" + Esc + "\\" + "b");
        _parser.Feed(Esc + "[?2004h" + Esc + "[>c" + Esc + "P+q544e" + Esc + "\\" + Esc + "[4 q" + Esc + "=" + Esc + "#8" + "c");
        Assert.That(_screen.Title, Is.EqualTo("other"));
        Assert.That(_screen.LineText(0), Is.EqualTo("abc"));
        Assert.That(_screen.BracketedPaste, Is.True);
    }

    [Test]
    public void LineDrawingCharacters()
    {
        _parser.Feed(Esc + "(0lqk" + Esc + "(Blqk");
        Assert.That(_screen.LineText(0), Is.EqualTo("┌─┐lqk"));
    }

    [Test]
    public void ResizingKeepsTheTextAndMovesWhatNoLongerFitsToTheHistory()
    {
        _parser.Feed("one\r\ntwo\r\nthree\r\nfour\r\nfive");
        _screen.Resize(10, 3);
        Assert.That(_screen.HistoryCount, Is.EqualTo(2));
        Assert.That(_screen.LineText(0), Is.EqualTo("three"));
        Assert.That(_screen.LineText(2), Is.EqualTo("five"));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((4, 2)));
        _screen.Resize(30, 6);
        Assert.That(_screen.LineText(0), Is.EqualTo("three"));
        Assert.That(_screen.Columns, Is.EqualTo(30));
        _parser.Feed("!");
        Assert.That(_screen.LineText(2), Is.EqualTo("five!"));
    }

    [Test]
    public void ANarrowerScreenWrapsTheTextInsteadOfLosingIt()
    {
        _parser.Feed("first\r\nabcdefghijklmnopqr\r\nlast");   // 20 columns, 5 rows
        _screen.Resize(8, 5);
        Assert.That(_screen.LineText(0), Is.EqualTo("first"));
        Assert.That(_screen.LineText(1), Is.EqualTo("abcdefgh"));
        Assert.That(_screen.LineText(2), Is.EqualTo("ijklmnop"));
        Assert.That(_screen.LineText(3), Is.EqualTo("qr"));
        Assert.That(_screen.LineText(4), Is.EqualTo("last"));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((4, 4)));

        // Wider again: the pieces join up and nothing is left behind.
        _screen.Resize(20, 5);
        Assert.That(_screen.LineText(1), Is.EqualTo("abcdefghijklmnopqr"));
        Assert.That(_screen.LineText(2), Is.EqualTo("last"));
        Assert.That(_screen.LineText(3), Is.EqualTo(string.Empty));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((4, 2)));
        Assert.That(_screen.HistoryCount, Is.EqualTo(0));
    }

    [Test]
    public void WrappedTextThatNoLongerFitsOnTheScreenGoesToTheHistoryWhole()
    {
        _parser.Feed("abcdefghijklmnopqr\r\ntwo\r\nthree\r\n$ ");
        _screen.Resize(6, 4);
        // abcdef / ghijkl / mnopqr / two / three / "$ " are six lines for four rows.
        Assert.That(_screen.HistoryCount, Is.EqualTo(2));
        Assert.That(TerminalScreen.TextOf(_screen.HistoryLine(0)), Is.EqualTo("abcdef"));
        Assert.That(TerminalScreen.TextOf(_screen.HistoryLine(1)), Is.EqualTo("ghijkl"));
        Assert.That(_screen.LineText(0), Is.EqualTo("mnopqr"));
        Assert.That(_screen.LineText(3), Is.EqualTo("$"));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((2, 3)));

        _screen.Resize(20, 4);
        Assert.That(_screen.HistoryCount, Is.EqualTo(0));
        Assert.That(_screen.LineText(0), Is.EqualTo("abcdefghijklmnopqr"));
        Assert.That(_screen.LineText(3), Is.EqualTo("$"));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((2, 3)));
    }

    [Test]
    public void ALineTheTerminalWrappedItselfJoinsUpOnAWiderScreen()
    {
        _parser.Feed("abcdefghijklmnopqrstuvwxyz");   // wraps after 20 characters
        Assert.That(_screen.LineText(1), Is.EqualTo("uvwxyz"));
        _screen.Resize(30, 5);
        Assert.That(_screen.LineText(0), Is.EqualTo("abcdefghijklmnopqrstuvwxyz"));
        Assert.That(_screen.LineText(1), Is.EqualTo(string.Empty));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((26, 0)));
    }

    [Test]
    public void TypingGoesOnAfterTheTextWhenAFullLineIsResized()
    {
        _parser.Feed("abcdefghijklmnopqrst");   // exactly 20: the cursor waits at the edge
        _screen.Resize(10, 5);
        _parser.Feed("u");
        Assert.That(_screen.LineText(0), Is.EqualTo("abcdefghij"));
        Assert.That(_screen.LineText(1), Is.EqualTo("klmnopqrst"));
        Assert.That(_screen.LineText(2), Is.EqualTo("u"));
        _screen.Resize(30, 5);
        _parser.Feed("v");
        Assert.That(_screen.LineText(0), Is.EqualTo("abcdefghijklmnopqrstuv"));
    }

    [Test]
    public void AFullScreenProgramGetsItsMainScreenBackLaidOutForTheNewWidth()
    {
        _parser.Feed("abcdefghijklmnopqr\r\n$ ");
        _parser.Feed(Esc + "[?1049h" + Esc + "[H" + "editor");
        _screen.Resize(8, 5);
        Assert.That(_screen.LineText(0), Is.EqualTo("editor"));
        _parser.Feed(Esc + "[?1049l");
        Assert.That(_screen.LineText(0), Is.EqualTo("abcdefgh"));
        Assert.That(_screen.LineText(1), Is.EqualTo("ijklmnop"));
        Assert.That(_screen.LineText(2), Is.EqualTo("qr"));
        Assert.That(_screen.LineText(3), Is.EqualTo("$"));
        Assert.That((_screen.CursorX, _screen.CursorY), Is.EqualTo((2, 3)));
    }

    private static string Marked(string line)
    {
        // The line with each highlighted stretch wrapped as [colour:text].
        StringBuilder text = new();
        int at = 0;
        foreach (HighlightSpan span in OutputHighlighter.Find(line))
        {
            text.Append(line, at, span.Start - at).Append('[').Append(span.Color).Append(':').Append(line, span.Start, span.Length).Append(']');
            at = span.Start + span.Length;
        }

        return text.Append(line, at, line.Length - at).ToString();
    }

    [Test]
    public void ErrorsWarningsInformationAndSuccessesAreHighlighted()
    {
        Assert.That(Marked("ERROR: disk failed"), Is.EqualTo("[9:ERROR]: disk [9:failed]"));
        Assert.That(Marked("Warning: deprecated option"), Is.EqualTo("[11:Warning]: [11:deprecated] option"));
        Assert.That(Marked("[INFO] service started"), Is.EqualTo("[[12:INFO]] service started"));
        Assert.That(Marked("status: OK, enabled=True debug=False"), Is.EqualTo("status: [10:OK], [10:enabled]=[10:True] debug=[9:False]"));
        Assert.That(Marked("Permission denied (publickey)"), Is.EqualTo("Permission [9:denied] (publickey)"));
    }

    [Test]
    public void WordsInsideOtherWordsAreLeftAlone()
    {
        Assert.That(Marked("informative terror okay booking falsehood"), Is.EqualTo("informative terror okay booking falsehood"));
        Assert.That(Marked("plain text with nothing special"), Is.EqualTo("plain text with nothing special"));
        Assert.That(OutputHighlighter.ColorsFor("plain text"), Is.Null);
        Assert.That(OutputHighlighter.Find(""), Is.Empty);
    }

    [Test]
    public void NetworkAddressesAreHighlighted()
    {
        Assert.That(Marked("inet 10.95.1.20/24 brd 10.95.1.255"), Is.EqualTo("inet [13:10.95.1.20/24] brd [13:10.95.1.255]"));
        Assert.That(Marked("ether 00:1a:2B:3c:4D:5e txqueuelen"), Is.EqualTo("ether [13:00:1a:2B:3c:4D:5e] txqueuelen"));
        Assert.That(Marked("from 192.168.0.1: ok"), Is.EqualTo("from [13:192.168.0.1]: [10:ok]"));
        Assert.That(Marked("version 1.2.3.4.5 and 300.1.1.1 and 12:34:56"), Is.EqualTo("version 1.2.3.4.5 and 300.1.1.1 and 12:34:56"));
    }

    [Test]
    public void ColoursPerColumnFollowTheSpans()
    {
        int[] colors = OutputHighlighter.ColorsFor("x error y");
        Assert.That(colors, Is.EqualTo(new[] { -1, -1, 9, 9, 9, 9, 9, -1, -1 }));
    }

    [Test]
    public void ZoomChangesTheLetterSizeWithinLimits()
    {
        Assert.That(mRemoteNG.UI.Freeterm.Terminal.TerminalControl.ZoomedSize(10f, 0), Is.EqualTo(10f));
        Assert.That(mRemoteNG.UI.Freeterm.Terminal.TerminalControl.ZoomedSize(10f, 3), Is.EqualTo(13f));
        Assert.That(mRemoteNG.UI.Freeterm.Terminal.TerminalControl.ZoomedSize(10f, -2), Is.EqualTo(8f));
        Assert.That(mRemoteNG.UI.Freeterm.Terminal.TerminalControl.ZoomedSize(10f, -50), Is.EqualTo(5f));
        Assert.That(mRemoteNG.UI.Freeterm.Terminal.TerminalControl.ZoomedSize(10f, 500), Is.EqualTo(72f));
    }

    [Test]
    public void SpecialKeysAreEncodedAsXtermDoes()
    {
        Assert.That(KeyEncoder.Encode(Keys.Up, false), Is.EqualTo(Esc + "[A"));
        Assert.That(KeyEncoder.Encode(Keys.Up, true), Is.EqualTo(Esc + "OA"));
        Assert.That(KeyEncoder.Encode(Keys.Left | Keys.Control, true), Is.EqualTo(Esc + "[1;5D"));
        Assert.That(KeyEncoder.Encode(Keys.Home, false), Is.EqualTo(Esc + "[H"));
        Assert.That(KeyEncoder.Encode(Keys.Delete, false), Is.EqualTo(Esc + "[3~"));
        Assert.That(KeyEncoder.Encode(Keys.F1, false), Is.EqualTo(Esc + "OP"));
        Assert.That(KeyEncoder.Encode(Keys.F5, false), Is.EqualTo(Esc + "[15~"));
        Assert.That(KeyEncoder.Encode(Keys.F12 | Keys.Shift, false), Is.EqualTo(Esc + "[24;2~"));
        Assert.That(KeyEncoder.Encode(Keys.Enter, false), Is.EqualTo("\r"));
        Assert.That(KeyEncoder.Encode(Keys.Back, false), Is.EqualTo("\u007f"));
        Assert.That(KeyEncoder.Encode(Keys.Tab | Keys.Shift, false), Is.EqualTo(Esc + "[Z"));
        Assert.That(KeyEncoder.Encode(Keys.A, false), Is.Null);
    }

    [Test]
    public void ControlAndALetterIsItsControlCharacter()
    {
        Assert.That(KeyEncoder.Encode(Keys.C | Keys.Control, false), Is.EqualTo("\u0003"));
        Assert.That(KeyEncoder.Encode(Keys.O | Keys.Control, false), Is.EqualTo("\u000f"));
        Assert.That(KeyEncoder.Encode(Keys.Z | Keys.Control, false), Is.EqualTo("\u001a"));
        Assert.That(KeyEncoder.Encode(Keys.A | Keys.Control, true), Is.EqualTo("\u0001"));
        // AltGr is Control + Alt and writes a character (the euro sign on E): not a control character.
        Assert.That(KeyEncoder.Encode(Keys.E | Keys.Control | Keys.Alt, false), Is.Null);
    }

    [Test]
    public void TheTerminalKeepsTheKeysThatMenusAlsoUse()
    {
        // Shortcuts of Freeterm's menus that a program in the terminal needs.
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.O | Keys.Control), Is.False);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.S | Keys.Control), Is.False);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.N | Keys.Control), Is.False);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.C | Keys.Control), Is.False);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.Z | Keys.Control), Is.False);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.Left | Keys.Control), Is.False);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.F1), Is.False);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.Tab), Is.False);
        // What stays with Freeterm.
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.Tab | Keys.Control), Is.True);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.Tab | Keys.Control | Keys.Shift), Is.True);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.PageDown | Keys.Control), Is.True);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.D3 | Keys.Control), Is.True);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.F4 | Keys.Alt), Is.True);
        Assert.That(KeyEncoder.IsFreetermShortcut(Keys.F11), Is.True);
    }

    [Test]
    public void ALinkIsFoundUnderTheMouse()
    {
        const string line = "see https://example.com/a?b=1, or (www.example.org/x). bye";
        Assert.That(TextPicker.LinkAt(line, 4), Is.EqualTo((4, 28, "https://example.com/a?b=1")));
        Assert.That(TextPicker.LinkAt(line, 28), Is.EqualTo((4, 28, "https://example.com/a?b=1")));
        Assert.That(TextPicker.LinkAt(line, 29), Is.Null);   // the comma after it
        Assert.That(TextPicker.LinkAt(line, 0), Is.Null);
        Assert.That(TextPicker.LinkAt(line, 40), Is.EqualTo((35, 51, "http://www.example.org/x")));
        Assert.That(TextPicker.LinkAt("https://en.wikipedia.org/wiki/A_(b)", 30)?.Url, Is.EqualTo("https://en.wikipedia.org/wiki/A_(b)"));
        Assert.That(TextPicker.LinkAt("ftp://example.com file:///c:/x", 3), Is.Null);
        Assert.That(TextPicker.LinkAt("", 0), Is.Null);
        Assert.That(TextPicker.LinkAt("https://example.com", 99), Is.Null);
    }

    [Test]
    public void ADoubleClickPicksTheWholeWord()
    {
        const string line = "cat /var/log/app-1.log: user@10.95.1.20 (done). x=1";
        Assert.That(TextPicker.WordAt(line, 1), Is.EqualTo((0, 2)));       // cat
        Assert.That(TextPicker.WordAt(line, 10), Is.EqualTo((4, 21)));     // /var/log/app-1.log without the colon
        Assert.That(TextPicker.WordAt(line, 30), Is.EqualTo((24, 38)));    // user@10.95.1.20
        Assert.That(TextPicker.WordAt(line, 42), Is.EqualTo((41, 44)));    // done, without bracket or full stop
        Assert.That(TextPicker.WordAt(line, 40), Is.EqualTo((40, 40)));    // the bracket alone
        Assert.That(TextPicker.WordAt(line, 3), Is.EqualTo((0, -1)));      // a space: nothing
        Assert.That(TextPicker.WordAt(line, 200), Is.EqualTo((0, -1)));
        Assert.That(TextPicker.WordAt("open https://example.com/a?b=1&c=2 now", 20), Is.EqualTo((5, 33)));
    }

    [Test]
    public void ATripleClickPicksTheLineWithoutItsPadding()
    {
        Assert.That(TextPicker.LineSpan("  ls -la   "), Is.EqualTo((0, 7)));
        Assert.That(TextPicker.LineSpan("     "), Is.EqualTo((0, -1)));
        Assert.That(TextPicker.LineSpan(null), Is.EqualTo((0, -1)));
    }
}
