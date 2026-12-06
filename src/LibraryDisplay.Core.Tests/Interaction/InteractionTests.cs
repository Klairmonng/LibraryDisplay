using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Interaction;

namespace LibraryDisplay.Core.Tests.Interaction;

public sealed class InteractionMachineTests
{
    private static InteractionMachine Inspecting(long bookId)
    {
        var machine = new InteractionMachine();
        machine.ClickBook(bookId);
        machine.AnimationDone();
        return machine;
    }

    [Fact]
    public void ClickBook_Idle_PullsOutThenInspects()
    {
        var machine = new InteractionMachine();

        var change = machine.ClickBook(7);

        Assert.True(change.Accepted);
        Assert.Equal(InteractionState.PullingOut, machine.State);
        Assert.Equal(7, machine.BookId);
        Assert.True(machine.Busy);
        machine.AnimationDone();
        Assert.Equal(InteractionState.Inspecting, machine.State);
        Assert.False(machine.Busy);
    }

    [Fact]
    public void ClickBook_WhilePullingOut_Ignored()
    {
        var machine = new InteractionMachine();
        machine.ClickBook(7);

        var change = machine.ClickBook(8);

        Assert.False(change.Accepted);
        Assert.Equal(7, machine.BookId);
    }

    [Fact]
    public void ClickBook_SameBookWhileInspecting_Ignored()
    {
        var machine = Inspecting(7);

        Assert.False(machine.ClickBook(7).Accepted);
        Assert.Equal(InteractionState.Inspecting, machine.State);
    }

    [Fact]
    public void ClickBook_OtherBookWhileInspecting_PutsBackThenPullsOutOther()
    {
        var machine = Inspecting(7);

        var change = machine.ClickBook(8);

        Assert.True(change.Accepted);
        Assert.Equal(InteractionState.PuttingBack, machine.State);
        Assert.Equal(7, machine.BookId);
        Assert.Equal(8, machine.PendingBookId);

        var next = machine.AnimationDone();
        Assert.Equal(InteractionState.PullingOut, next.To);
        Assert.Equal(8, machine.BookId);
        Assert.Null(machine.PendingBookId);
    }

    [Fact]
    public void OpenClose_FromInspecting_RoundTrips()
    {
        var machine = Inspecting(3);

        Assert.True(machine.Open().Accepted);
        Assert.Equal(InteractionState.Opening, machine.State);
        machine.AnimationDone();
        Assert.Equal(InteractionState.Open, machine.State);
        Assert.False(machine.Open().Accepted);
        Assert.True(machine.Close().Accepted);
        machine.AnimationDone();
        Assert.Equal(InteractionState.Inspecting, machine.State);
    }

    [Fact]
    public void PutBack_FromOpen_ReturnsToIdle()
    {
        var machine = Inspecting(3);
        machine.Open();
        machine.AnimationDone();

        Assert.True(machine.PutBack().Accepted);
        machine.AnimationDone();

        Assert.Equal(InteractionState.Idle, machine.State);
        Assert.Null(machine.BookId);
        Assert.False(machine.BookOut);
    }

    [Fact]
    public void PutBack_Idle_Ignored()
    {
        var machine = new InteractionMachine();

        Assert.False(machine.PutBack().Accepted);
        Assert.False(machine.Close().Accepted);
        Assert.False(machine.AnimationDone().Accepted);
    }

    [Fact]
    public void StartTravel_Idle_TravelsThenPullsOutPickedBook()
    {
        var machine = new InteractionMachine();

        Assert.True(machine.StartTravel().Accepted);
        Assert.Equal(InteractionState.Travelling, machine.State);
        Assert.False(machine.ClickBook(4).Accepted);

        var arrival = machine.Arrive(4);
        Assert.Equal(InteractionState.PullingOut, arrival.To);
        Assert.Equal(4, machine.BookId);
    }

    [Fact]
    public void StartTravel_BookOut_PutsBackFirst()
    {
        var machine = Inspecting(9);

        machine.StartTravel();
        Assert.Equal(InteractionState.PuttingBack, machine.State);
        Assert.True(machine.TravelPending);

        machine.AnimationDone();
        Assert.Equal(InteractionState.Travelling, machine.State);
        Assert.Null(machine.BookId);
        Assert.False(machine.TravelPending);
    }

    [Fact]
    public void StartTravel_CancelsQueuedBook()
    {
        var machine = Inspecting(9);
        machine.ClickBook(10);

        Assert.False(machine.StartTravel().Accepted); // mid put-back: ignored, no queued trips
        machine.AnimationDone();
        Assert.Equal(10, machine.BookId);
    }

    [Fact]
    public void Arrive_Genre_EndsIdle()
    {
        var machine = new InteractionMachine();
        machine.StartTravel();

        machine.Arrive(null);

        Assert.Equal(InteractionState.Idle, machine.State);
    }

    [Fact]
    public void Arrive_NotTravelling_Ignored()
    {
        var machine = new InteractionMachine();

        Assert.False(machine.Arrive(1).Accepted);
    }
}

public sealed class InspectTurnTests
{
    [Fact]
    public void Drag_Right_TurnsYawPositive()
    {
        var turn = InspectTurn.Facing.Drag(100, 0);

        Assert.Equal(45, turn.YawDegrees, 6);
        Assert.Equal(0, turn.PitchDegrees);
    }

    [Theory]
    [InlineData(1000, 35)]
    [InlineData(-1000, -35)]
    [InlineData(40, 18)]
    public void Drag_Vertical_PitchClampedTo35(double dy, double expected)
    {
        Assert.Equal(expected, InspectTurn.Facing.Drag(0, dy).PitchDegrees, 6);
    }

    [Fact]
    public void Drag_FullTurn_YawWraps()
    {
        var turn = new InspectTurn(170, 0).Drag(40, 0); // +18°

        Assert.Equal(-172, turn.YawDegrees, 6);
    }
}

public sealed class SummaryPageTests
{
    private static Book Make(string title, string authors, BookFormat format, string summary = "", int? pages = null, string? language = null) => new()
    {
        Title = title,
        Authors = authors,
        Format = format,
        Source = BookSource.Manual,
        SpineColor = new Rgb(10, 20, 30),
        GenreId = 1,
        Summary = summary,
        PageCount = pages,
        Language = language,
        AddedAt = DateTimeOffset.UnixEpoch,
    };

    [Fact]
    public void For_CyrillicBook_KeepsTextAndLanguage()
    {
        var page = SummaryPage.For(
            Make("Под игото", "Иван Вазов", BookFormat.Hardcover, "Роман за живота в Бяла черква.", 456, "bg"),
            "Класика");

        Assert.Equal("Под игото", page.Title);
        Assert.Equal("Иван Вазов", page.Authors);
        Assert.Equal("Hardcover · 456 pages · Класика", page.Details);
        Assert.Equal("Роман за живота в Бяла черква.", page.Summary);
        Assert.True(page.HasSummary);
        Assert.Equal("bg", page.Language);
    }

    [Fact]
    public void For_SeveralAuthors_JoinedWithCommas()
    {
        var page = SummaryPage.For(Make("Good Omens", "Terry Pratchett; Neil Gaiman", BookFormat.Paperback));

        Assert.Equal("Terry Pratchett, Neil Gaiman", page.Authors);
    }

    [Fact]
    public void For_NoSummary_ShowsHint()
    {
        var page = SummaryPage.For(Make("Mistborn", "Brandon Sanderson", BookFormat.Ebook, "   "));

        Assert.False(page.HasSummary);
        Assert.Equal(SummaryPage.NoSummary, page.Summary);
        Assert.Equal("Kindle / eBook", page.Details);
    }

    [Fact]
    public void For_Audiobook_OmitsPageCount()
    {
        var page = SummaryPage.For(Make("Анна Каренина", "Лев Толстой", BookFormat.Audiobook, pages: 800));

        Assert.Equal("Audiobook", page.Details);
    }

    [Fact]
    public void For_MessyWhitespaceAndControls_Cleaned()
    {
        var page = SummaryPage.For(Make("  Title\u0007 ", "", BookFormat.Paperback, "One  line\r\nstill\tone.\r\n\r\nSecond   paragraph."));

        Assert.Equal("Title", page.Title);
        Assert.Equal("Unknown author", page.Authors);
        Assert.Equal("One line still one.\n\nSecond paragraph.", page.Summary);
    }

    [Fact]
    public void For_LongSummary_CutAtWordWithEllipsis()
    {
        var words = string.Join(' ', Enumerable.Repeat("дума", 400)); // 1999 chars
        var page = SummaryPage.For(Make("Дълга", "Автор", BookFormat.Paperback, words));

        Assert.True(page.Summary.Length <= SummaryPage.MaxSummaryChars);
        Assert.EndsWith("дума…", page.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void For_ToBeReadBook_AppendsToBeReadAndKeepsRealGenre()
    {
        var book = Make("Железният светилник", "Димитър Талев", BookFormat.Hardcover, "Роман.", 420, "bg") with
        {
            ReadingStatus = ReadingStatus.ToBeRead,
        };

        var page = SummaryPage.For(book, "Класика");

        Assert.Equal("Hardcover · 420 pages · Класика · To Be Read", page.Details);
    }
}
