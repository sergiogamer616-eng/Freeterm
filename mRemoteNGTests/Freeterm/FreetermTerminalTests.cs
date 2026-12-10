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
        Assert.That(KeyEncoder.Encode(Keys.C | Keys.Control, false), Is.Null);
    }
}
