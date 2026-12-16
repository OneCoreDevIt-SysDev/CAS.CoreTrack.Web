import { useId, useState } from "react";
import { Input } from "@shared/components/ui/input";
import { Skeleton } from "@shared/components/ui/skeleton";
import { cn } from "@shared/lib/cn";
import type { DropDownDto } from "@shared/types/api.types";

/** At most this many matches are listed; typing narrows the rest. */
const MAX_SHOWN = 50;

interface SearchSelectProps {
  label: string;
  /** The chosen id; 0 = the "none" choice. */
  value: number;
  options: readonly DropDownDto[] | undefined;
  onChange: (id: number) => void;
  /** The "none" choice's text, e.g. "None (the team's default lead applies)". */
  noneLabel: string;
  hint?: string;
  error?: string;
  loading?: boolean;
  disabled?: boolean;
  /** The list failed to load: its message, shown in place of the choices. */
  loadError?: string;
}

/**
 * One choice from a long list (every active employee, for a team lead): a search box over a radio group, so Tab
 * reaches it once, the arrow keys move the choice and a screen reader hears the group's label. The chosen entry stays
 * listed whatever the search; only the first 50 matches are listed at once.
 */
export function SearchSelect({
  label, value, options, onChange, noneLabel, hint, error, loading = false, disabled = false, loadError,
}: SearchSelectProps) {
  const baseId = useId();
  const [query, setQuery] = useState("");
  const list = options ?? [];
  const needle = query.trim().toLowerCase();
  const matches = needle ? list.filter((option) => option.name.toLowerCase().includes(needle)) : list;
  const chosen = list.find((option) => option.id === value);
  // The chosen entry first, then the matches.
  const shown = [...(chosen ? [chosen] : []), ...matches.filter((option) => option !== chosen).slice(0, MAX_SHOWN)];
  const describedBy = [hint ? `${baseId}-hint` : null, error ? `${baseId}-error` : null].filter(Boolean).join(" ") || undefined;

  const radio = (id: number, text: string) => (
    <li key={id}>
      <label
        htmlFor={`${baseId}-${id}`}
        className={cn("flex items-center gap-2 rounded-md px-2 py-1.5 text-sm", disabled ? "opacity-60" : "cursor-pointer hover:bg-muted")}
      >
        <input
          id={`${baseId}-${id}`} type="radio" name={baseId} value={id} checked={value === id} disabled={disabled}
          onChange={() => onChange(id)} className="size-4 shrink-0 accent-primary"
        />
        <span className={cn("min-w-0 break-words", id === 0 && "text-muted-foreground")}>{text}</span>
      </label>
    </li>
  );

  return (
    <fieldset className="min-w-0 space-y-1.5" aria-describedby={describedBy} aria-invalid={error ? true : undefined}>
      <legend className="text-sm font-medium">{label}</legend>
      <p className="text-sm">
        <span className="text-muted-foreground">Selected: </span>
        <span className="font-medium">{chosen?.name ?? noneLabel}</span>
      </p>
      <Input
        value={query} onChange={(event) => setQuery(event.target.value)} placeholder="Search by name…"
        aria-label={`Search ${label.toLowerCase()}`} disabled={disabled || loading || Boolean(loadError)} className="h-8"
        // Inside a form: Enter narrows the list, it must not submit.
        onKeyDown={(event) => { if (event.key === "Enter") event.preventDefault(); }}
      />
      <div className={cn("max-h-44 overflow-y-auto rounded-lg border bg-background p-1", error ? "border-destructive/60" : "border-border")}>
        {loadError ? (
          <p role="alert" className="p-2 text-sm text-destructive">{loadError}</p>
        ) : loading ? (
          <div className="space-y-2 p-2" aria-busy="true"><Skeleton className="h-4 w-2/3" /><Skeleton className="h-4 w-1/2" /></div>
        ) : (
          <ul className="space-y-0.5">
            {radio(0, noneLabel)}
            {shown.map((option) => radio(option.id, option.name))}
            {needle && matches.length === 0 ? <li className="px-2 py-1.5 text-sm text-muted-foreground">No matches.</li> : null}
          </ul>
        )}
      </div>
      {matches.length > MAX_SHOWN ? (
        <p className="text-xs text-muted-foreground" aria-live="polite">
          Showing {MAX_SHOWN} of {matches.length.toLocaleString()}. Type to narrow the list.
        </p>
      ) : null}
      {hint ? <p id={`${baseId}-hint`} className="text-xs text-muted-foreground">{hint}</p> : null}
      {error ? <p id={`${baseId}-error`} role="alert" className="text-sm text-destructive">{error}</p> : null}
    </fieldset>
  );
}
