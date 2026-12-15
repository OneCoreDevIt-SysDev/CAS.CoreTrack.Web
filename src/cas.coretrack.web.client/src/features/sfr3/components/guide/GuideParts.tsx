import type { ReactNode } from "react";
import { cn } from "@shared/lib/cn";
import { BAND_CELL_CLASSES, bandTone } from "@features/sfr3/lib/bands";
import type { Sfr3Band } from "@features/sfr3/types";

/** One Guide section: a small kicker, the heading, then the copy (old GuideTab.jsx:78-92). */
export function GuideSection({ kicker, title, children }: { kicker: string; title: string; children: ReactNode }) {
  return (
    <section>
      <p className="text-[11px] font-semibold tracking-wide text-primary uppercase dark:text-sidebar-primary">{kicker}</p>
      <h2 className="mt-1 text-base font-semibold">{title}</h2>
      <div className="mt-2 space-y-3 text-sm leading-relaxed text-muted-foreground">{children}</div>
    </section>
  );
}

/** A glossary entry: what the figure means, then how it is worked out (old GuideTab.jsx:94-103). */
export function GuideTerm({ term, meaning, how, children }: { term: string; meaning: string; how: string; children?: ReactNode }) {
  return (
    <div>
      <dt className="text-sm font-semibold text-foreground">{term}</dt>
      <dd className="mt-1 text-sm leading-relaxed text-muted-foreground">
        <span className="block">{meaning}</span>
        <span className="mt-1 block">How it is worked out: {how}</span>
        {children}
      </dd>
    </div>
  );
}

/** Bold lead-in for a list item. */
export function Lead({ children }: { children: ReactNode }) {
  return <span className="font-medium text-foreground">{children}</span>;
}

/** The colour key's swatch: the rule ("≥ 80") and the band word in the band's tint, so it never reads by colour alone. */
export function BandKey({ band, rule }: { band: Sfr3Band; rule?: string }) {
  return (
    <span className={cn("inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-xs font-semibold whitespace-nowrap", BAND_CELL_CLASSES[bandTone(band)])}>
      {rule ? <span className="tabular-nums">{rule}</span> : null}
      <span className={cn(rule && "font-medium opacity-80")}>{rule ? `· ${band}` : band}</span>
    </span>
  );
}
