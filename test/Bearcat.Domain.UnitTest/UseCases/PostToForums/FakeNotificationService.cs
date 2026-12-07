using System.Linq.Expressions;
using Bearcat.Domain.Entities;
using Bearcat.Domain.Shared;
using Bearcat.Domain.ValueObjects;

namespace Bearcat.Domain.UnitTest.UseCases.PostToForums;

public sealed class FakeNotificationService : INotificationService
{
    private readonly Lock stateLock = new();

    public List<CreatedNotification> Created { get; } = [];

    public Task CreateAsync(
        NotificationKind kind,
        string message,
        CancellationToken cancellationToken
    )
    {
        AddCreated(kind, message);

        return Task.CompletedTask;
    }

    public Task CreateAsync<TEntity>(
        NotificationKind kind,
        string message,
        TEntity entity,
        Expression<Func<Notification, TEntity?>> selector,
        CancellationToken cancellationToken
    )
    {
        AddCreated(kind, message);

        return Task.CompletedTask;
    }

    public Task ResolveAsync(int notificationId, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task ResolveAllAsync(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task ResolveAllOfKindAsync(NotificationKind kind, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public void Create(NotificationKind kind, string message)
    {
        AddCreated(kind, message);
    }

    public void Create<TEntity>(
        NotificationKind kind,
        string message,
        TEntity entity,
        Expression<Func<Notification, TEntity?>> selector
    )
    {
        AddCreated(kind, message);
    }

    private void AddCreated(NotificationKind kind, string message)
    {
        lock (stateLock)
        {
            Created.Add(new CreatedNotification(kind, message));
        }
    }
}
