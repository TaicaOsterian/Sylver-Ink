namespace SylverInk.Mvvm.Events;

/// <summary>
/// Raised when network status changes (Connected, Disconnected, Serving, Inactive).
/// </summary>
internal readonly record struct NetworkStatusChangedEvent(Database Database, NetworkUtils.IndicatorStatus Status);

/// <summary>
/// Raised when network status changes (Connected, Disconnected, Serving, Inactive).
/// </summary>
internal readonly record struct NetworkMessageReceivedEvent(Database Database, System.Net.Sockets.TcpClient Client);

/// <summary>
/// Raised whenever notes are added, edited, deleted, or reordered.
/// </summary>
internal readonly record struct NotesChangedEvent(Database? SourceDatabase = null);

/// <summary>
/// Requests that a tooltip be displayed to the user.
/// </summary>
internal readonly record struct NotificationRequestedEvent(string Message);

/// <summary>
/// Raised when a note is deleted or reverted, signaling open StickyNotes/NoteTabs to close.
/// </summary>
internal readonly record struct RecordClosedOrDeletedEvent(NoteRecord Record);
