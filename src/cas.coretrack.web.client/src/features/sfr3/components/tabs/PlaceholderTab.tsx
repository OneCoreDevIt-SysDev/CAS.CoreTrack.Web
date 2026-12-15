/** A tab whose content is still to come in this release (Plan 08 Tasks 5b and 5c replace each use). */
export function PlaceholderTab({ title }: { title: string }) {
  return (
    <div className="rounded-xl border border-dashed px-6 py-12 text-center">
      <p className="text-sm font-semibold">{title}</p>
      <p className="mt-1 text-xs text-muted-foreground">This view is not available yet.</p>
    </div>
  );
}
