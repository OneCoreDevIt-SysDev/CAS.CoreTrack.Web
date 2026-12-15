/** A muted team label in the employee tables (never band-coloured). */
export function TeamTag({ team }: { team?: string | null }) {
  return team ? (
    <span className="inline-flex max-w-40 truncate rounded border px-1.5 py-0.5 text-[11px] text-muted-foreground" title={team}>
      {team}
    </span>
  ) : null;
}
