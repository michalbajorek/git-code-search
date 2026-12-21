using GitCodeSearch.Utilities;
using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace GitCodeSearch.ViewModels;

/// <summary>
/// A command which runs again while it runs: the run before is cancelled, e.g. a new search stops the one before.
/// </summary>
internal class SelfCancelledCommand(Func<CancellationToken, Task> action, Func<bool>? canExecute = null)
    : RelayCommand(action, canExecute)
{
    public override bool CanExecute(object? parameter)
    {
        return canExecute_?.Invoke() != false;
    }

    public override void Execute(object? parameter)
    {
        if (IsRunning)
        {
            Cancel();
        }

        base.Execute(parameter);
    }
}

/// <summary>
/// Runs an action, which may be asynchronous: <see cref="Execute"/> returns when it awaits, and the UI goes on meanwhile.
/// An action which does not await is done when <see cref="Execute"/> returns. An error of the action is shown
/// (<see cref="ErrorReporter"/>), a cancelled action is not an error.
/// </summary>
internal class RelayCommand : CommandBase
{
    private readonly Func<CancellationToken, Task> _action;
    protected readonly Func<bool>? canExecute_;

    public RelayCommand(Action action, Func<bool>? canExecute = null)
        : this(_ =>
        {
            action();
            return Task.CompletedTask;
        }, canExecute, cancellable: false)
    {
    }

    public RelayCommand(Action<CancellationToken> action, Func<bool>? canExecute = null)
        : this(token =>
        {
            action(token);
            return token.IsCancellationRequested ? Task.FromCanceled(token) : Task.CompletedTask;
        }, canExecute, cancellable: true)
    {
    }

    public RelayCommand(Func<Task> action, Func<bool>? canExecute = null)
        : this(_ => action(), canExecute, cancellable: false)
    {
    }

    public RelayCommand(Func<CancellationToken, Task> action, Func<bool>? canExecute = null)
        : this(action, canExecute, cancellable: true)
    {
    }

    private RelayCommand(Func<CancellationToken, Task> action, Func<bool>? canExecute, bool cancellable) : base(cancellable)
    {
        _action = action;
        canExecute_ = canExecute;
    }

    public override bool CanExecute(object? parameter)
    {
        return !IsRunning && canExecute_?.Invoke() != false;
    }

    public override void Execute(object? parameter) => ExecuteAsync().Forget();

    /// <summary>
    /// Runs the action like <see cref="Execute"/>, for a caller which waits for its end; its error is thrown, not shown.
    /// </summary>
    public Task ExecuteAsync() => RunAsync(_action);
}

internal class RelayCommand<T> : CommandBase
{
    private readonly Func<T, CancellationToken, Task> _action;
    private readonly Func<T, bool>? _canExecute;

    public RelayCommand(Action<T> action, Func<T, bool>? canExecute = null)
        : this((param, _) =>
        {
            action(param);
            return Task.CompletedTask;
        }, canExecute, cancellable: false)
    {
    }

    public RelayCommand(Action<CancellationToken> action, Func<T, bool>? canExecute = null)
        : this((param, token) =>
        {
            action(token);
            return token.IsCancellationRequested ? Task.FromCanceled(token) : Task.CompletedTask;
        }, canExecute, cancellable: true)
    {
    }

    public RelayCommand(Func<T, Task> action, Func<T, bool>? canExecute = null)
        : this((param, _) => action(param), canExecute, cancellable: false)
    {
    }

    public RelayCommand(Func<T, CancellationToken, Task> action, Func<T, bool>? canExecute = null)
        : this(action, canExecute, cancellable: true)
    {
    }

    private RelayCommand(Func<T, CancellationToken, Task> action, Func<T, bool>? canExecute, bool cancellable) : base(cancellable)
    {
        _action = action;
        _canExecute = canExecute;
    }

    public override bool CanExecute(object? parameter)
    {
        return parameter is T value && !IsRunning && _canExecute?.Invoke(value) != false;
    }

    public override void Execute(object? parameter)
    {
        if (parameter is T value)
            ExecuteAsync(value).Forget();
    }

    /// <summary>
    /// Runs the action like <see cref="Execute"/>, for a caller which waits for its end; its error is thrown, not shown.
    /// </summary>
    public Task ExecuteAsync(T parameter) => RunAsync(token => _action(parameter, token));
}

/// <summary>
/// The runs of a command: each has its own cancellation, and the command runs until the latest run ends.
/// A run which ends after a newer one started (it was cancelled by <see cref="SelfCancelledCommand"/>) changes nothing,
/// and a run of one command never waits for a run of another, as it did when every run had a message loop of its own.
/// </summary>
internal abstract class CommandBase : ICommand, INotifyPropertyChanged
{
    /// <summary>
    /// The source of the latest run while it runs. Not disposed: Cancel may still be called on a source which already ended.
    /// </summary>
    private CancellationTokenSource? _latest;

    /// <param name="cancellable">Whether the action takes a cancellation token, then <see cref="CancelCommand"/> cancels it.</param>
    protected CommandBase(bool cancellable)
    {
        if (cancellable)
            CancelCommand = new RelayCommand(Cancel);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }

    /// <summary>
    /// True from the start of a run until the latest run ends.
    /// </summary>
    public bool IsRunning => _latest != null;

    public ICommand? CancelCommand { get; }

    /// <summary>
    /// Cancels the latest run; it is the only one which may still run, the ones before were cancelled when it started.
    /// </summary>
    public void Cancel() => _latest?.Cancel();

    public abstract bool CanExecute(object? parameter);

    public abstract void Execute(object? parameter);

    protected async Task RunAsync(Func<CancellationToken, Task> action)
    {
        var run = new CancellationTokenSource();
        _latest = run;
        RaiseIsRunningChanged();

        try
        {
            await action(run.Token)
                .ConfigureAwait(true);
        }
        finally
        {
            if (_latest == run)
            {
                _latest = null;
                RaiseIsRunningChanged();
            }
        }
    }

    private void RaiseIsRunningChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRunning)));
        CommandManager.InvalidateRequerySuggested();
    }
}
