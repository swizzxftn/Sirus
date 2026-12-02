using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Sirius.Core.Common;

/// <summary>
/// Implémentation minimale et sans dépendance de INotifyPropertyChanged.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>
/// Point d'entrée unique pour les erreurs levées par les commandes de
/// l'interface. Sans ce garde-fou, une exception dans un gestionnaire de
/// commande remonte au Dispatcher et fait tomber l'application.
/// </summary>
public static class CommandErrors
{
    /// <summary>Appelé lorsqu'une commande lève une exception (jamais null check côté appelant).</summary>
    public static Action<Exception>? Handler { get; set; }

    internal static void Report(Exception exception)
    {
        try
        {
            Handler?.Invoke(exception);
        }
        catch
        {
            // Un gestionnaire d'erreur qui échoue ne doit pas masquer l'erreur d'origine.
        }
    }
}

/// <summary>
/// Commande synchrone pour le pattern MVVM.
/// </summary>
public sealed class RelayCommand : System.Windows.Input.ICommand
{
    private readonly Action<object?> _execute;
    private readonly Predicate<object?>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute())
    {
    }

    public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter)
    {
        try
        {
            return _canExecute?.Invoke(parameter) ?? true;
        }
        catch (Exception ex)
        {
            CommandErrors.Report(ex);
            return false;
        }
    }

    public void Execute(object? parameter)
    {
        try
        {
            _execute(parameter);
        }
        catch (Exception ex)
        {
            CommandErrors.Report(ex);
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// Commande asynchrone qui empêche les exécutions concurrentes.
/// </summary>
public sealed class AsyncRelayCommand : System.Windows.Input.ICommand
{
    private readonly Func<object?, Task> _execute;
    private readonly Predicate<object?>? _canExecute;
    private bool _isRunning;

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute())
    {
    }

    public AsyncRelayCommand(Func<object?, Task> execute, Predicate<object?>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter)
    {
        try
        {
            return !_isRunning && (_canExecute?.Invoke(parameter) ?? true);
        }
        catch (Exception ex)
        {
            CommandErrors.Report(ex);
            return false;
        }
    }

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
            return;

        _isRunning = true;
        RaiseCanExecuteChanged();

        try
        {
            await _execute(parameter).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // Une commande ne doit jamais faire tomber l'application : l'erreur
            // est journalisée puis présentée à l'utilisateur en français.
            CommandErrors.Report(ex);
        }
        finally
        {
            _isRunning = false;
            RaiseCanExecuteChanged();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}