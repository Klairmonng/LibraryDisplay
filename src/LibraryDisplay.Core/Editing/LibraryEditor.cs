using System.Globalization;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibraryDisplay.Core.Editing;

/// <summary>
/// Saves the Manager's changes (spec §4.1 step 6, §4.5): book rows plus their cover files in <c>covers\</c>.
/// Cover files get a new name on every change (<c>{id}-{timestamp}.jpg</c>) so a running Display never shows a stale
/// cached image and a half-written file is never live; the old file is removed after the row points at the new one.
/// </summary>
public sealed partial class LibraryEditor
{
    private readonly AppPaths _paths;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly ShelfOrderRepository _shelfOrder;

    public LibraryEditor(LibraryDatabase database, AppPaths paths, TimeProvider? clock = null, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(paths);
        _paths = paths;
        _clock = clock ?? TimeProvider.System;
        _logger = logger ?? NullLogger.Instance;
        Books = new BookRepository(database);
        Genres = new GenreRepository(database);
        _shelfOrder = new ShelfOrderRepository(database);
    }

    public BookRepository Books { get; }
    public GenreRepository Genres { get; }
    public ShelfOrderRepository ShelfOrder => _shelfOrder;

    /// <summary>Books already in the library with the same ISBN-13 and format (spec §4.1 duplicate check).</summary>
    public IReadOnlyList<Book> FindDuplicates(BookDraft draft, long? exceptId = null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft.Isbn13 is { } isbn
            ? Books.FindByIsbn13AndFormat(isbn, draft.Format).Where(b => b.Id != exceptId).ToList()
            : [];
    }

    /// <summary>Stores a new book and its cover (already re-encoded JPEG, or null for a generated cover). Returns it with its id.</summary>
    public Book Add(BookDraft draft, byte[]? coverJpeg)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var book = draft.ToBook(_clock.GetUtcNow());
        var id = Books.Insert(book);
        book = book with { Id = id };
        if (coverJpeg is not null)
        {
            var file = WriteCover(id, coverJpeg);
            Books.SetCoverFile(id, file);
            book = book with { CoverFile = file };
        }

        LogAdded(_logger, id, book.Format, book.Source);
        return book;
    }

    /// <summary>
    /// Saves edits. <paramref name="cover"/> null keeps the current cover; <see cref="CoverUpdate.Remove"/> switches
    /// to a generated cover; otherwise the new JPEG replaces it.
    /// </summary>
    public Book Update(long id, BookDraft draft, CoverUpdate? cover = null)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var existing = Books.Get(id) ?? throw new KeyNotFoundException($"Book {id} does not exist.");
        var book = draft.ToBook(_clock.GetUtcNow(), existing);
        string? obsoleteCover = null;
        if (cover is not null)
        {
            obsoleteCover = existing.CoverFile;
            book = book with { CoverFile = cover.Jpeg is null ? null : WriteCover(id, cover.Jpeg) };
        }

        Books.Update(book);
        if (existing.GenreId != book.GenreId || existing.ReadingStatus != book.ReadingStatus)
        {
            _shelfOrder.RemoveBook(id);
        }

        if (obsoleteCover is not null && obsoleteCover != book.CoverFile)
        {
            DeleteCoverFile(obsoleteCover);
        }

        LogUpdated(_logger, id);
        return book;
    }

    /// <summary>Moves a book between Owned and To Be Read; clears its manual shelf slot if status changed.</summary>
    public Book SetReadingStatus(long id, ReadingStatus status)
    {
        var existing = Books.Get(id) ?? throw new KeyNotFoundException($"Book {id} does not exist.");
        if (existing.ReadingStatus == status)
        {
            return existing;
        }

        Books.SetReadingStatus(id, status);
        _shelfOrder.RemoveBook(id);
        LogUpdated(_logger, id);
        return existing with { ReadingStatus = status };
    }

    /// <summary>Deletes the book (its shelf slot goes with it) and its cover file. False when it did not exist.</summary>
    public bool Delete(long id)
    {
        var existing = Books.Get(id);
        if (existing is null || !Books.Delete(id))
        {
            return false;
        }

        if (existing.CoverFile is not null)
        {
            DeleteCoverFile(existing.CoverFile);
        }

        LogDeleted(_logger, id);
        return true;
    }

    /// <summary>Absolute path of a stored cover, or null.</summary>
    public string? CoverPath(Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        return _paths.CoverPath(book.CoverFile);
    }

    private string WriteCover(long id, byte[] jpeg)
    {
        if (CoverRules.Sniff(jpeg) != ImageKind.Jpeg)
        {
            throw new ArgumentException("Covers are stored as JPEG.", nameof(jpeg));
        }

        Directory.CreateDirectory(_paths.Covers);
        var stamp = _clock.GetUtcNow().UtcDateTime.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        var name = string.Create(CultureInfo.InvariantCulture, $"{id}-{stamp}.jpg");
        var path = Path.Combine(_paths.Covers, name);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, jpeg);
        File.Move(temp, path, overwrite: true);
        return name;
    }

    private void DeleteCoverFile(string coverFile)
    {
        if (_paths.CoverPath(coverFile) is not { } path)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (IOException ex)
        {
            LogCoverDeleteFailed(_logger, coverFile, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            LogCoverDeleteFailed(_logger, coverFile, ex.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Book {Id} added ({Format}, from {Source})")]
    private static partial void LogAdded(ILogger logger, long id, BookFormat format, BookSource source);

    [LoggerMessage(Level = LogLevel.Information, Message = "Book {Id} updated")]
    private static partial void LogUpdated(ILogger logger, long id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Book {Id} deleted")]
    private static partial void LogDeleted(ILogger logger, long id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Old cover {File} could not be deleted: {Error}")]
    private static partial void LogCoverDeleteFailed(ILogger logger, string file, string error);
}

/// <summary>A cover change when editing: a new JPEG, or <see cref="Remove"/> for a generated cover.</summary>
public sealed record CoverUpdate(byte[]? Jpeg)
{
    public static CoverUpdate Remove { get; } = new((byte[]?)null);
}
