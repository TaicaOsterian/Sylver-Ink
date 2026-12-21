using System.Reflection;

namespace SylverInk.Mvvm.Events;

internal sealed class Subscription(Delegate handler, bool marshalToUi)
{
    private readonly Type _delegateType = handler.GetType();
    private readonly MethodInfo _method = handler.Method;
    private readonly WeakReference? _targetRef = handler.Target is not null ? new WeakReference(handler.Target) : null;

    internal bool IsAlive => _targetRef is not null && _targetRef.IsAlive;
    internal bool MarshalToUI { get; } = marshalToUi;

    internal void Invoke<T>(T message)
    {
        object? target = _targetRef?.Target;
        if (_targetRef is not null && target is null)
            return;

        var action = (Action<T>)Delegate.CreateDelegate(_delegateType, target, _method);

        if (MarshalToUI)
            Concurrent(action, message);
        else
            action(message);
    }

    internal bool Matches(Delegate other) => _method == other.Method && Equals(_targetRef?.Target, other.Target);
}
