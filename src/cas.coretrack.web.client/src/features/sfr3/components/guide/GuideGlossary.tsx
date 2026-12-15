import type { ReactNode } from "react";
import { BAND_THRESHOLDS } from "@features/sfr3/lib/bands";
import { WATCHLIST_DROP_POINTS, WATCHLIST_RED_STREAK } from "@features/sfr3/lib/employees";
import type { GrainCopy } from "@features/sfr3/lib/grain";
import { DeltaBadge } from "@features/sfr3/components/charts/DeltaBadge";
import { GuideSection, GuideTerm, Lead } from "@features/sfr3/components/guide/GuideParts";

function DeltaKey({ badge, children }: { badge: ReactNode; children: ReactNode }) {
  return <span className="inline-flex items-center gap-1.5">{badge}<span>{children}</span></span>;
}

/**
 * The Guide's definitions and its list of easy misreadings (old GuideTab.jsx:280-455), adjusted to CoreTrack's rules:
 * the band is decided by the score alone (BR-SFR3-002), the watchlist shows every reason a person was flagged
 * (BR-SFR3-003), a re-import replaces the current copy (BR-SFR3-005) and names match ignoring case (BR-SFR3-004).
 * Every threshold is read from the constants, never typed here.
 */
export function GuideGlossary({ copy }: { copy: GrainCopy }) {
  const { green, yellow } = BAND_THRESHOLDS;
  return (
    <>
      <GuideSection kicker="Definitions" title="Metric glossary">
        <dl className="grid gap-x-6 gap-y-4 sm:grid-cols-2">
          <GuideTerm
            term="Org average score"
            meaning="The organisation's headline number for the selected period."
            how="The mean of every scored person's figure for that period. Anyone without a score is left out of it entirely."
          />
          <GuideTerm
            term="Healthy · Green and At risk · Red"
            meaning="The share of people sitting in the best and the worst band."
            how="Each is a percentage of the scored count rather than of headcount, so on a period that is not fully scored the two will not describe everybody."
          />
          <GuideTerm
            term="Scored coverage"
            meaning="How much of the period has actually been finalised."
            how="The number of scored people out of everyone who has a row for the period. The second figure includes people whose scorecard carries no number yet."
          />
          <GuideTerm
            term={`Delta (${copy.deltaAbbr})`}
            meaning="Movement against an earlier period, in points."
            how="For the organisation and for teams it is the difference against the previous period that has data. For an individual it is measured against that person's own last scored period, which may be further back."
          >
            <span className="mt-2 flex flex-wrap items-center gap-x-4 gap-y-1">
              <DeltaKey badge={<DeltaBadge delta={WATCHLIST_DROP_POINTS} />}>up on the comparison period</DeltaKey>
              <DeltaKey badge={<DeltaBadge delta={-WATCHLIST_DROP_POINTS} />}>down on it</DeltaKey>
              <DeltaKey badge={<DeltaBadge delta={0} />}>unchanged</DeltaKey>
              <DeltaKey badge={<DeltaBadge delta={null} />}>nothing to compare against</DeltaKey>
            </span>
          </GuideTerm>
          <GuideTerm
            term="Health bands"
            meaning="The status colour attached to a score."
            how={`By the score alone, using the thresholds in the colour key above, ${green} and ${yellow}. The colour imported with a scorecard row never overrides it.`}
          />
          <GuideTerm
            term="Volatility (σ)"
            meaning="How much a person's score swings about from one period to the next."
            how="The standard deviation of every monthly score they have. A low figure means steady, a high figure means erratic."
          />
          <GuideTerm
            term="Red streak"
            meaning="How long someone has been in the worst band without a break."
            how="Consecutive Red periods ending at the selected one, counted at the width you are viewing. A period where they were not Red, or had no scorecard row at all, ends the run."
          />
          <GuideTerm
            term="At-risk watchlist"
            meaning="The people the Employees tab flags for follow-up."
            how={`Anyone with a row in the selected period who is Red, or on a Red streak of ${WATCHLIST_RED_STREAK} periods or longer, or down ${WATCHLIST_DROP_POINTS} points or more against their last scored period. Meeting any one is enough, and each person's entry lists every reason that applies.`}
          />
          <GuideTerm
            term="Consistency map"
            meaning="Whether a person's score is dependable or erratic, at a glance."
            how="Each dot is one person: their all-time average across, their volatility up. Far right and low down is the best place to be. Only people with two or more scored months are plotted. On a keyboard, tab to the map and move between dots with the arrow keys."
          />
          <GuideTerm
            term="Native KPIs"
            meaning="A team's own operational measures, separate from the score."
            how="Derived from the Notes of the Performance Metric rows as name-and-number pairs, such as “PPH: 12.0”, then averaged. Only pairs whose value is a plain number are picked up (a % or $ sign is fine), so a note like “Late: 15 mins on 6/2” is left alone. When a person has a Monthly and a Weekly row for the same month, the Monthly one is used. They are only as good as what was typed into the notes, and they are not part of the SFR3 score."
          />
        </dl>
      </GuideSection>

      <GuideSection kicker="Common mix-ups" title="Read this carefully">
        <p>These behaviours are all deliberate, and all of them are easy to misread.</p>
        <div className="rounded-xl bg-card p-4 ring-1 ring-foreground/10">
          <ul className="list-disc space-y-3 pl-5">
            <li>
              <Lead>People without a score do not drag the average down.</Lead> They are left out of the average and out
              of the healthy and at-risk percentages. They still count in headcount and in scored coverage, and they
              still appear as the grey share of the health mix.
            </li>
            <li>
              <Lead>Delta is not measured the same way everywhere.</Lead> For the organisation and for teams it compares
              with the previous period that has data. For an individual it looks back to that person&apos;s own last
              scored period, so two people on the same row of a table can be measured over different stretches of time.
            </li>
            <li>
              <Lead>Volatility and a person&apos;s all-time average never change when you switch the reporting period.</Lead>{" "}
              Both are always built from months, because they describe the person rather than the dropdown.
            </li>
            <li>
              <Lead>A wider period&apos;s band comes from the average.</Lead> A person can be Red in one month and still
              sit in a higher band for the quarter around it.
            </li>
            <li>
              <Lead>Native KPI figures are averages, never totals.</Lead> That holds even for counts, so a quarter figure
              is an average month rather than a quarter sum, and will not add up to a source report that counts.
            </li>
            <li>
              <Lead>Deep Dives lists fewer teams than the rest of the dashboard.</Lead> It is built from the Performance
              Metric import, and a team appears only once its notes contain numeric values. A missing team has either
              no metric rows or notes written as prose.
            </li>
            <li>
              <Lead>A period can be only partly reported.</Lead> When the partial note shows under the reporting period,
              its figures cover only the months imported so far, and will move as the rest arrive.
            </li>
            <li>
              <Lead>Everything reflects the latest import.</Lead> When the same person, period and cadence is imported
              again, the new copy replaces the old one. The old copy is kept on record but never counted.
            </li>
            <li>
              <Lead>People are matched by their system name, ignoring letter case and outer spaces.</Lead> “Jane Doe” in
              one file and “JANE DOE” in the next are the same person.
            </li>
            <li>
              <Lead>A team with no scored members is left off the ranking bar.</Lead> A bar of no length would read as a
              rock-bottom score rather than as an absence. The team still appears in the heatmap as grey cells.
            </li>
            <li>
              <Lead>Scores keep their decimals on purpose.</Lead> A figure just under a threshold has to stay visibly
              under it: 79.999 rounded would print as 80 while tinted Yellow, and the cell would contradict its colour.
            </li>
          </ul>
        </div>
      </GuideSection>
    </>
  );
}
