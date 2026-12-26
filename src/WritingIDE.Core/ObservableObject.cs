using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WritingIDE.Core;

/// <summary>Minimal INotifyPropertyChanged base used by the model and view models.</summary>
public abstract class ObservableObject : INotifyPropertyChanged {
    private Dictionary<string, PropertyChangedEventHandler>? _childHandlers;

    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null) {
        if (EqualityComparer<T>.Default.Equals(storage, value)) {
            return false;
        }
        storage = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>
    /// Sets a property that holds another observable object, and from then on reports any change inside that object as
    /// a change of the property, so the owner (and through it the project) knows it was edited.
    /// </summary>
    protected bool SetChild<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null) where T : INotifyPropertyChanged? {
        if (ReferenceEquals(storage, value)) {
            return false;
        }
        string name = propertyName ?? "";
        _childHandlers ??= [];
        if (!_childHandlers.TryGetValue(name, out PropertyChangedEventHandler? handler)) {
            handler = (_, _) => OnPropertyChanged(name);
            _childHandlers[name] = handler;
        }
        if (storage is not null) {
            storage.PropertyChanged -= handler;
        }
        storage = value;
        if (value is not null) {
            value.PropertyChanged += handler;
        }
        OnPropertyChanged(name);
        return true;
    }

    /// <summary>Reports a change of <paramref name="propertyName"/> whenever the collection, or one of its items, changes.</summary>
    protected void Track<T>(ObservableCollection<T> collection, string propertyName) {
        PropertyChangedEventHandler onItemChanged = (_, _) => OnPropertyChanged(propertyName);
        collection.CollectionChanged += (_, e) => {
            if (e.OldItems is not null) {
                foreach (object? item in e.OldItems) {
                    if (item is INotifyPropertyChanged notifier) {
                        notifier.PropertyChanged -= onItemChanged;
                    }
                }
            }
            if (e.NewItems is not null) {
                foreach (object? item in e.NewItems) {
                    if (item is INotifyPropertyChanged notifier) {
                        notifier.PropertyChanged += onItemChanged;
                    }
                }
            }
            OnPropertyChanged(propertyName);
        };
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}