using log4net;
using log4net.Appender;
using log4net.Repository.Hierarchy;
using System;
using System.Linq;

namespace Nabda.Api.Tests;

/// <summary>Collects what the application logs until it is disposed.</summary>
public sealed class LogCapture : IDisposable
{
    private readonly MemoryAppender _appender = new();
    private readonly Hierarchy[] _repositories = LogManager.GetAllRepositories().OfType<Hierarchy>().ToArray();

    public LogCapture()
    {
        _appender.ActivateOptions();
        foreach (var repository in _repositories)
        {
            repository.Root.AddAppender(_appender);
        }
    }

    public string Text => string.Join("\n", _appender.GetEvents()
        .Select(e => e.RenderedMessage + " " + e.GetExceptionString()));

    public void Dispose()
    {
        foreach (var repository in _repositories)
        {
            repository.Root.RemoveAppender(_appender);
        }
    }
}
