using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Infrastructure.Persistence.DbContexts;
using CAS.CoreTrack.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CAS.CoreTrack.Infrastructure.Persistence.UnitOfWork;

public sealed class UnitOfWork(CurrentApplicationDbContext db, IUserAccessRepository userAccess, ILogger<UnitOfWork> logger)
	: IUnitOfWork
{
	/// <summary>The 409 for a save that lost a race on a concurrency token (e.g. scr.Scorecards.Status).</summary>
	public const string ConcurrencyMessage =
		"This record was changed by someone else at the same time, so your change was not saved. Reload it and try again.";

	private readonly Dictionary<Type, object> _repositories = [];

	public IUserAccessRepository UserAccess { get; } = userAccess;

	public IGenericRepository<T> Repository<T>() where T : class
	{
		if (_repositories.TryGetValue(typeof(T), out var existing))
			return (IGenericRepository<T>)existing;

		var repository = new GenericRepository<T>(db);
		_repositories[typeof(T)] = repository;
		return repository;
	}

	public async Task<int> SaveChangesAsync(CancellationToken ct = default)
	{
		try
		{
			return await db.SaveChangesAsync(ct);
		}
		catch (DbUpdateConcurrencyException ex)
		{
			// Application never sees EF (CONVENTIONS): a lost race on a visible record is a conflict with
			// its current state, the same 409 as any other refused action on it (ADR 0006). The whole save,
			// in EF's transaction, is rolled back.
			throw new ConflictException(ConcurrencyMessage, ex);
		}
		catch (DbUpdateException ex) when (UniqueViolations.TryRead(ex, out var constraint))
		{
			// Plan 06 R5/R6: a unique key or unique index refused the save (two requests raced past the service's
			// own check). A conflict with the current state (409), never a 500, for every module; the constraint name
			// goes to the module (which may rethrow its own text) and to the log, never to the client. A PRIMARY KEY
			// violation is not recognised (a bug, not a race): it stays a 500, logged at Error by the middleware.
			// Logged here because the middleware logs a 409 with its generic message only: the constraint is a schema
			// identifier (no personal data, no key values), so which one fired can be told from the log.
			logger.LogWarning(
				"A save was refused by the unique constraint {ConstraintName} ({ExceptionType}); answered 409.",
				constraint ?? "(unknown)", ex.InnerException?.GetType().Name ?? ex.GetType().Name);
			throw new UniqueConstraintException(constraint, ex);
		}
	}

	public void DiscardChanges() => db.ChangeTracker.Clear();

	public async Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken ct = default)
	{
		// The execution strategy owns the retry loop, so the transaction is opened
		// inside it — reopening on retry is the whole point.
		var strategy = db.Database.CreateExecutionStrategy();

		// The token-taking overload, so a cancelled request actually stops the retry
		// loop instead of running it to completion.
		await strategy.ExecuteAsync(async token =>
		{
			await using var transaction = await db.Database.BeginTransactionAsync(token);
			await action();
			await SaveChangesAsync(token);
			await transaction.CommitAsync(token);
		}, ct);
	}
}
