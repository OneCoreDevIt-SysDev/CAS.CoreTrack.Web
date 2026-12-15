namespace CAS.CoreTrack.Application.Features.Sfr3;

/// <summary>
/// Ruling R26 (final security pass): ONE SFR3 import at a time in this process. An import reads a whole workbook into
/// memory (up to 20 MB packed, 50 MB unpacked, 100,000 rows), so two at once double the peak; a second import does not
/// queue behind the first but answers 409 at once with <see cref="BusyMessage"/>. A singleton (registered in
/// <c>DependencyInjection.AddApplication</c>), so the gate is per process: with more than one worker process (an IIS web
/// garden or a farm) each has its own.
/// </summary>
public sealed class Sfr3ImportGate
{
	public const string BusyMessage = "Another import is running; try again in a moment.";

	private readonly SemaphoreSlim _one = new(1, 1);

	/// <summary>The pass (dispose it to let the next import in), or null when another import holds the gate.</summary>
	public IDisposable? TryEnter() => _one.Wait(0) ? new Pass(_one) : null;

	private sealed class Pass(SemaphoreSlim one) : IDisposable
	{
		private int _released;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _released, 1) == 0) one.Release();
		}
	}
}
