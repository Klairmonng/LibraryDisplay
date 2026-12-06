namespace LibraryDisplay.Core.Interaction;

/// <summary>Where the book interaction is (spec §3.6). Hover is a visual detail of <see cref="Idle"/>.</summary>
public enum InteractionState
{
    Idle,
    PullingOut,
    Inspecting,
    Opening,
    Open,
    Closing,
    PuttingBack,

    /// <summary>Search travel (spec §3.8): input is ignored until arrival.</summary>
    Travelling,
}

/// <summary>
/// The book interaction state machine (spec §3.6 and §3.8). The scene asks it before starting an animation and
/// reports when one finishes; the machine decides what may happen next. One book out at a time; clicking another
/// book while one is out puts the current one back first; a search trip puts a pulled-out book back first.
/// </summary>
public sealed class InteractionMachine
{
    /// <summary>Current state.</summary>
    public InteractionState State { get; private set; } = InteractionState.Idle;

    /// <summary>The book being pulled out, inspected, opened or put back; null when idle or travelling.</summary>
    public long? BookId { get; private set; }

    /// <summary>A book waiting to be pulled out once the current one is back on its shelf.</summary>
    public long? PendingBookId { get; private set; }

    /// <summary>True when a search trip waits for the current book to be put back.</summary>
    public bool TravelPending { get; private set; }

    /// <summary>True while an animation runs (clicks are ignored).</summary>
    public bool Busy => State is InteractionState.PullingOut or InteractionState.Opening or InteractionState.Closing
        or InteractionState.PuttingBack or InteractionState.Travelling;

    /// <summary>True while a book is out of its shelf (pulled out, inspected, open, or on its way back).</summary>
    public bool BookOut => BookId is not null;

    /// <summary>
    /// A plain click on a book on a shelf. Idle → pull it out. Inspecting/open → put the current one back and
    /// remember the clicked one (a click on the book already out does nothing). Returns the state change.
    /// </summary>
    public InteractionChange ClickBook(long bookId)
    {
        switch (State)
        {
            case InteractionState.Idle:
                return Go(InteractionState.PullingOut, bookId);
            case InteractionState.Inspecting or InteractionState.Open when bookId != BookId:
                PendingBookId = bookId;
                return Go(InteractionState.PuttingBack, BookId);
            default:
                return InteractionChange.None;
        }
    }

    /// <summary>[Put back], a click on empty space, right-click or Esc.</summary>
    public InteractionChange PutBack() =>
        State is InteractionState.Inspecting or InteractionState.Open
            ? Go(InteractionState.PuttingBack, BookId)
            : InteractionChange.None;

    /// <summary>[Open] while inspecting.</summary>
    public InteractionChange Open() =>
        State == InteractionState.Inspecting ? Go(InteractionState.Opening, BookId) : InteractionChange.None;

    /// <summary>[Close] while open.</summary>
    public InteractionChange Close() =>
        State == InteractionState.Open ? Go(InteractionState.Closing, BookId) : InteractionChange.None;

    /// <summary>
    /// A search pick. Idle → travel now. A book out (inspecting or open) → put it back first; the trip starts when
    /// <see cref="AnimationDone"/> reports it is back. Anything else (mid-animation, already travelling) → ignored.
    /// </summary>
    public InteractionChange StartTravel()
    {
        switch (State)
        {
            case InteractionState.Idle:
                return Go(InteractionState.Travelling, null);
            case InteractionState.Inspecting or InteractionState.Open:
                TravelPending = true;
                PendingBookId = null;
                return Go(InteractionState.PuttingBack, BookId);
            default:
                return InteractionChange.None;
        }
    }

    /// <summary>The trip arrived: a picked book is pulled out automatically, a picked genre leaves the scene idle.</summary>
    public InteractionChange Arrive(long? bookId) =>
        State != InteractionState.Travelling
            ? InteractionChange.None
            : bookId is { } id ? Go(InteractionState.PullingOut, id) : Go(InteractionState.Idle, null);

    /// <summary>The running animation finished; moves on to the resting state or the queued follow-up.</summary>
    public InteractionChange AnimationDone()
    {
        switch (State)
        {
            case InteractionState.PullingOut:
                return Go(InteractionState.Inspecting, BookId);
            case InteractionState.Opening:
                return Go(InteractionState.Open, BookId);
            case InteractionState.Closing:
                return Go(InteractionState.Inspecting, BookId);
            case InteractionState.PuttingBack:
                if (TravelPending)
                {
                    TravelPending = false;
                    return Go(InteractionState.Travelling, null);
                }

                if (PendingBookId is { } next)
                {
                    PendingBookId = null;
                    return Go(InteractionState.PullingOut, next);
                }

                return Go(InteractionState.Idle, null);
            default:
                return InteractionChange.None;
        }
    }

    private InteractionChange Go(InteractionState to, long? bookId)
    {
        var change = new InteractionChange(true, State, to, bookId);
        State = to;
        BookId = bookId;
        return change;
    }
}

/// <summary>What a request did: whether it was accepted, and the state before and after.</summary>
public readonly record struct InteractionChange(bool Accepted, InteractionState From, InteractionState To, long? BookId)
{
    public static InteractionChange None => default;
}
