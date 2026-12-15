namespace CAS.CoreTrack.Application.Common.Interfaces;

public interface IUnitOfWork
{
	/// <summary>A repository for any entity, with no per-entity class to write.</summary>
	IGenericRepository<T> Repository<T>() where T : class;

	/// <summary>Typed only where an entity needs queries the generic surface cannot express.</summary>
	IUserAccessRepository UserAccess { get; }

	Task<int> SaveChangesAsync(CancellationToken ct = default);

	/// <summary>Runs the action inside a retriable transaction and saves once at the end.</summary>
	Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken ct = default);

	/// <summary>
	/// Forgets every pending change and stops tracking every loaded entity, without touching the database. For a
	/// batch that saves item by item and must carry on after one item's save is refused (EVR detection saves one
	/// trainee at a time, BR-EVR-003): without it the refused item's changes would be sent again with the next item.
	/// Entities loaded before the call are detached; reload anything the batch still needs to change.
	/// </summary>
	void DiscardChanges();
}
