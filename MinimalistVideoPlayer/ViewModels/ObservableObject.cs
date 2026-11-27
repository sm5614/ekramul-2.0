using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace MinimalistVideoPlayer.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand : ICommand
{
    readonly Action<object?> _execute;
    public RelayCommand(Action execute) : this(_ => execute()) { }
    public RelayCommand(Action<object?> execute) { _execute = execute; }
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _execute(parameter);
}

/// <summary>One selectable audio/subtitle track row.</summary>
public sealed class TrackItem : ObservableObject
{
    public int Id { get; }
    public string Name { get; }
    public bool IsSelected { get; }
    public ICommand SelectCommand { get; }
    public TrackItem(int id, string name, bool selected, Action<int> select)
    {
        Id = id; Name = name; IsSelected = selected;
        SelectCommand = new RelayCommand(() => select(id));
    }
}

public sealed record InfoRow(string Label, string Value);
