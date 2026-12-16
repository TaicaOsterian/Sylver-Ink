using System.Collections.Concurrent;
using System.Threading;
using System.Windows.Threading;

namespace SylverInk.Mvvm;

/// <summary>
/// A globally thread-safe, weak-referenced controller for application-wide events.
/// </summary>
internal static class EventBus
{
    private static readonly Lock _lock = new();
    private static readonly ConcurrentDictionary<Type, List<Subscription>> _subscriptions = new();

    /// <summary>
    /// Broadcast an event to all active subscribers.
    /// </summary>
    internal static void Publish<T>(T message)
    {
        if (!_subscriptions.TryGetValue(typeof(T), out var list))
            return;

        List<Subscription> snapshot;
        lock (_lock)
        {
            list.RemoveAll(s => !s.IsAlive);
            snapshot = [.. list];
        }

        foreach (var sub in snapshot)
        {
            try
            {
                if (sub.MarshalToUI)
                    Concurrent(sub.Invoke, message);
                else
                    sub.Invoke(message);
            }
            catch (Exception ex)
            {
                App.LogException(ex);
            }
        }
    }

    /// <summary>
    /// Subscribe to a strongly-typed event.
    /// </summary>
    /// <param name="handler">The callback method to invoke.</param>
    /// <param name="onUiThread">If true, dispatch execution onto the UI thread.</param>
    internal static void Subscribe<T>(Action<T> handler, bool onUiThread = false)
    {
        ArgumentNullException.ThrowIfNull(handler);

        lock (_lock)
        {
            var list = _subscriptions.GetOrAdd(typeof(T), _ => []);
            list.Add(new Subscription(handler, onUiThread));
        }
    }

    /// <summary>
    /// Explicitly remove a subscription.
    /// </summary>
    internal static void Unsubscribe<T>(Action<T> handler)
    {
        if (!_subscriptions.TryGetValue(typeof(T), out var list))
            return;

        lock (_lock)
        {
            list.RemoveAll(s => !s.IsAlive || s.Matches(handler));
        }
    }
}
