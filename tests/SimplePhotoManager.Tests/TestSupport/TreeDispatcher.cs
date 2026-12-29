using Microsoft.Extensions.DependencyInjection;
using SimplePhotoManager.Imaging;
using SimplePhotoManager.Modules.Editing;
using SimplePhotoManager.Modules.Export;
using SimplePhotoManager.Modules.Import;
using SimplePhotoManager.Modules.Library;
using SimplePhotoManager.Modules.Presets;
using SimplePhotoManager.Platform.Common;
using SimplePhotoManager.Presentation;
using SimplePhotoManager.SharedKernel;
using SimplePhotoManager.Tests.Import;
using Xunit;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// An <see cref="IUiDispatcher"/> that runs actions at once, or keeps them while <see cref="Hold"/> is set.
/// </summary>
internal sealed class TreeDispatcher : IUiDispatcher
{
    private readonly object _lock = new();
    private readonly List<Action> _held = new();

    /// <summary>
    /// Gets the lock that every posted action runs under; tests take it too when they read the tree.
    /// </summary>
    /// <remarks>
    /// In the app all posted actions run on the one UI thread; here they may run on a background thread,
    /// so the test thread must not read the tree at the same time.
    /// </remarks>
    public static object Gate { get; } = new();

    /// <summary>
    /// Runs a read of the tree under <see cref="Gate"/>.
    /// </summary>
    /// <typeparam name="T">The type of the value read.</typeparam>
    /// <param name="read">The read to run.</param>
    /// <returns>The value that <paramref name="read"/> returned.</returns>
    public static T Read<T>(Func<T> read)
    {
        lock (Gate)
        {
            return read();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether posted actions wait until <see cref="Release"/>.
    /// </summary>
    public bool Hold { get; set; }

    /// <inheritdoc/>
    public void Post(Action action)
    {
        lock (_lock)
        {
            if (Hold)
            {
                _held.Add(action);
                return;
            }
        }

        lock (Gate)
        {
            action();
        }
    }

    /// <summary>
    /// Stops holding and runs the kept actions in the order they came.
    /// </summary>
    public void Release()
    {
        List<Action> run;
        lock (_lock)
        {
            Hold = false;
            run = _held.ToList();
            _held.Clear();
        }

        foreach (var action in run)
        {
            lock (Gate)
            {
                action();
            }
        }
    }
}
