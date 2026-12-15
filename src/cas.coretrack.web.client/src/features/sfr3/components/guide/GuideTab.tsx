import { BAND_THRESHOLDS } from "@features/sfr3/lib/bands";
import { GRAINS, grainCopy } from "@features/sfr3/lib/grain";
import { SFR3_TAB_LABELS, type Sfr3Tab } from "@features/sfr3/lib/tabs";
import { GuideGlossary } from "@features/sfr3/components/guide/GuideGlossary";
import { BandKey, GuideSection, Lead } from "@features/sfr3/components/guide/GuideParts";
import type { Sfr3Band, Sfr3DashboardDto } from "@features/sfr3/types";

const { green, yellow } = BAND_THRESHOLDS;

/** The colour key: the rule itself is the pill's text, so the key cannot disagree with the thresholds. */
const BAND_RULES: readonly { band: Sfr3Band; rule?: string; text: string }[] = [
  { band: "Green", rule: `≥ ${green}`, text: `A score of ${green} or above.` },
  { band: "Yellow", rule: `≥ ${yellow}`, text: `A score from ${yellow} up to just under ${green}.` },
  { band: "Red", rule: `< ${yellow}`, text: `A score below ${yellow}.` },
  { band: "Grey", text: "No score for the period." },
];

/** What each tab answers (old TAB_HELP), headed by the tab bar's own labels. */
const TAB_HELP: readonly { tabs: readonly Sfr3Tab[]; text: string }[] = [
  { tabs: ["overview"], text: "How the organisation is doing in the selected period. Read the cards along the top for the headline, the ranking bar for which teams are ahead, then the heatmap for how each team has moved over time. Select a team name for detail." },
  { tabs: ["teams"], text: "Which teams are ahead and which are behind. One tile per team with its average, its health mix and its trend. Select a tile to see its health mix over time, its average trend and its sub-teams." },
  { tabs: ["employees"], text: "Who needs attention now. Search or filter by team, then work down the At-risk watchlist, which shows every reason a person was flagged. Select a row, or a dot on the consistency map, to open that person's own history." },
  { tabs: ["trends"], text: "Whether things are getting better or worse. Whole-history charts for the organisation and for each team, every team against the previous period, and a per-member grid for one team at a time." },
  { tabs: ["deep-dives"], text: "How a team's own operational measures are doing, separately from the score. Pick a team at the top; the figures are derived from the Notes of the Performance Metric rows." },
  { tabs: ["guide"], text: "This page: the rules, thresholds and definitions behind every figure." },
  { tabs: ["performance-metrics", "scorecard-aggregate"], text: "The imported rows themselves, read-only. New files are imported here; each import's result, with every row that failed, stays in Import history. Unmatched names lists the rows imported with no employee, and each can be linked to the right person." },
];

/**
 * Guide (old GuideTab.jsx): the written explanation of the dashboard, for stakeholders. Static copy adjusted to
 * CoreTrack's rules: the band is decided by the score alone and the imported colour never overrides it (BR-SFR3-002);
 * the watchlist shows every trigger that fired (BR-SFR3-003); only Admin, OM and BPM use this page (BR-SFR3-001).
 * `dashboard` is optional: the Guide also shows under the error and empty states, where there is none. It explains the
 * rules, not the selected period.
 */
export function GuideTab({ dashboard }: { dashboard?: Sfr3DashboardDto }) {
  const copy = grainCopy(dashboard?.grain);
  const summary = dashboard?.summary;
  const month = grainCopy("Month");
  const quarter = grainCopy("Quarter");

  return (
    <div className="mx-auto max-w-[720px] space-y-8 py-2">
      <GuideSection kicker="About" title="What this dashboard shows">
        <p>
          This dashboard holds no data of its own. Every figure is worked out each time the page loads, from the current
          Scorecard Aggregate and Performance Metric imports, so there is nothing to fill in, save or submit here.
        </p>
        <p>
          A figure that looks wrong is almost always a question about the imported file rather than about the dashboard.
          Imported rows are never edited by hand: correct the row in the SFR3 export and import the file again. The new
          copy replaces the old one, and the number here follows.
        </p>
        {summary?.span ? (
          <p>
            At the moment it covers {summary.employeeCount} employees across {summary.teams.length} teams, spanning{" "}
            {summary.span}. The same summary sits under the page title.
          </p>
        ) : null}
        <p>
          SFR3 Analytics is for Administrators, Operations Managers and Business Process Managers. Team Leads and
          everyone else see SFR3 numbers only inside the Scorecards and Performance Evaluations they can open.
        </p>
      </GuideSection>

      <GuideSection kicker="Getting started" title="Start here">
        <ol className="list-decimal space-y-2 pl-5">
          <li>
            <Lead>Set the reporting period.</Lead> The controls sit at the top right of the page (under the title on a
            phone). Choose how wide a window you want first, then the period itself.
          </li>
          <li>
            <Lead>Scan the {SFR3_TAB_LABELS.overview} tab.</Lead> The cards give the headline, the ranking bar shows
            which teams are ahead, and the heatmap shows how each team has moved across the whole history.
          </li>
          <li>
            <Lead>Select a team or a person.</Lead> Team names and team tiles open a team panel; any employee row opens
            that person&apos;s own history, score by score.
          </li>
        </ol>
      </GuideSection>

      <GuideSection kicker="Filters" title="Reporting period">
        <p>The reporting period has two parts: how wide a window each figure covers, and which window you are looking at.</p>
        <ul className="list-disc space-y-2 pl-5">
          {GRAINS.map((g) => {
            const words = grainCopy(g.value);
            return (
              <li key={g.value}>
                <Lead>{g.label}</Lead>: one {words.noun} at a time
                {words.monthsPerPeriod > 1 ? `, covering ${words.monthsPerPeriod} months` : ""}. Movement is labelled{" "}
                {words.deltaAbbr} and compares with the {words.previous} that has data.
              </li>
            );
          })}
        </ul>
        <p>
          The list holds only periods with scorecard data. Switching the width regroups every number on the page rather
          than relabelling it, so a {quarter.noun} average will rarely match any single {month.noun} inside it.
        </p>
        <p>
          A note under the period, such as &quot;Partial {quarter.noun}: 1 of {quarter.monthsPerPeriod} months&quot;,
          means that period has only been partly imported. Its figures are real, but they cover only the months present.
          At {month.noun} view the note never appears.
        </p>
      </GuideSection>

      <GuideSection kicker="Colour key" title="Health bands">
        <p>Every score carries one of four bands. The same colours are used on the pills, the heatmap cells and the mix bars.</p>
        <dl className="grid gap-x-6 gap-y-3 sm:grid-cols-2">
          {BAND_RULES.map((b) => (
            <div key={b.band} className="flex items-start gap-2">
              <dt className="shrink-0 pt-0.5"><BandKey band={b.band} rule={b.rule} /></dt>
              <dd>{b.text}</dd>
            </div>
          ))}
        </dl>
        <ul className="list-disc space-y-2 pl-5">
          <li>
            <Lead>The band comes from the score alone.</Lead> The colour imported with a Scorecard Aggregate row never
            changes it; you can still see that colour in the {SFR3_TAB_LABELS["scorecard-aggregate"]} tab.
          </li>
          <li>A score is compared as stored (to 3 decimals), never rounded further: 79.999 is Yellow, not Green.</li>
          <li>
            At the wider views a person&apos;s score is the average of their scored months in the period, to one decimal,
            and the band is the band of that average. Someone with rows but no score in the period is Grey.
          </li>
          <li>Team and organisation figures are always banded by their average, at every width.</li>
        </ul>
      </GuideSection>

      <GuideSection kicker="Navigation" title="What each tab shows">
        <dl className="space-y-3">
          {TAB_HELP.map((entry) => (
            <div key={entry.tabs[0]}>
              <dt className="text-sm font-semibold text-foreground">{entry.tabs.map((t) => SFR3_TAB_LABELS[t]).join(" and ")}</dt>
              <dd className="mt-1">{entry.text}</dd>
            </div>
          ))}
        </dl>
      </GuideSection>

      <GuideGlossary copy={copy} />
    </div>
  );
}
