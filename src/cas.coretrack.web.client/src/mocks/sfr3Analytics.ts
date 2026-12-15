import type {
  Sfr3Band, Sfr3CoverageDto, Sfr3DashboardDto, Sfr3EmployeeDto, Sfr3EmployeeRankDto, Sfr3Grain, Sfr3HealthMixDto,
  Sfr3KpiTeamDto, Sfr3PeriodScoreDto, Sfr3SubTeamDto, Sfr3WatchTriggerDto, Sfr3WatchlistEntryDto,
} from "@features/sfr3/types";
import type { MockAggregate, MockMetric } from "./sfr3Data";

/**
 * A compact, DEV-ONLY stand-in for the server's pure `Sfr3Analytics.Build` (Plan 08 Task 4), so mock mode answers
 * GET api/sfr3/dashboard for any grain and period with internally consistent figures. It follows the formulas in
 * docs/modules/sfr3-analytics.md closely enough for UI work (bands, buckets, deltas, streaks, the watchlist with every
 * trigger, coverage) but is NOT the contract: the server's numbers are checked against the API, never against this.
 * The client itself never computes any of this; only the mock does.
 */

const MONTH_NAMES = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
const MONTHS_IN: Record<Sfr3Grain, number> = { Month: 1, Quarter: 3, Year: 12 };
const SOURCE_NOTE = "Derived from the Notes of the Performance Metric rows; not part of the SFR3 score.";

const round1 = (x: number) => Math.round(x * 10) / 10;
const byName = (a: string, b: string) => a.localeCompare(b, undefined, { sensitivity: "base" });
const opt = <T,>(value: T | null): T | undefined => (value === null ? undefined : value);

/** BR-SFR3-002: Green >= 80, Yellow >= 60, Red below, Grey = no score. */
function bandOf(score: number | null | undefined): Sfr3Band {
  if (score === null || score === undefined) return "Grey";
  return score >= 80 ? "Green" : score >= 60 ? "Yellow" : "Red";
}

/** `2026-10` → `2026-10` / `2026-Q4` / `2026`. */
function periodKeyOf(month: string, grain: Sfr3Grain): string {
  const [year, mm] = month.split("-");
  if (grain === "Year") return year;
  if (grain === "Quarter") return `${year}-Q${Math.ceil(Number(mm) / 3)}`;
  return `${year}-${mm}`;
}

function labelsOf(key: string, grain: Sfr3Grain): { label: string; shortLabel: string } {
  if (grain === "Year") return { label: key, shortLabel: key };
  const [year, part] = key.split("-");
  if (grain === "Quarter") return { label: `${part} ${year}`, shortLabel: part };
  const name = MONTH_NAMES[Number(part) - 1];
  return { label: `${name} ${year}`, shortLabel: name };
}

interface Person {
  key: string; name: string; team: string; subTeam?: string; employeeId?: number;
  /** yyyy-MM → the row of that month. */
  months: Map<string, { score: number | null; team: string; subTeam?: string }>;
}

interface At { hasRow: boolean; score: number | null; band: Sfr3Band; delta: number | null; consecutiveRed: number; team?: string; subTeam?: string }

interface Bucket { members: number; scored: number; sum: number; green: number; yellow: number; red: number; grey: number }

function mix(bucket: Bucket | undefined): Sfr3HealthMixDto {
  if (!bucket) return { members: 0, scored: 0, band: "Grey", green: 0, yellow: 0, red: 0, grey: 0 };
  const average = bucket.scored > 0 ? round1(bucket.sum / bucket.scored) : null;
  return {
    members: bucket.members, scored: bucket.scored, average: opt(average), band: bandOf(average),
    green: bucket.green, yellow: bucket.yellow, red: bucket.red, grey: bucket.grey,
  };
}

function add(map: Map<string, Bucket>, key: string, at: At) {
  const b = map.get(key) ?? { members: 0, scored: 0, sum: 0, green: 0, yellow: 0, red: 0, grey: 0 };
  b.members += 1;
  if (at.score !== null) { b.scored += 1; b.sum += at.score; }
  if (at.band === "Green") b.green += 1; else if (at.band === "Yellow") b.yellow += 1; else if (at.band === "Red") b.red += 1; else b.grey += 1;
  map.set(key, b);
}

function coverageOf(monthsWithData: number, grain: Sfr3Grain): Sfr3CoverageDto {
  const monthsInPeriod = MONTHS_IN[grain];
  const isPartial = monthsWithData < monthsInPeriod;
  return { monthsWithData, monthsInPeriod, isPartial, note: isPartial ? `${monthsWithData} of ${monthsInPeriod} months` : undefined };
}

export function buildDashboard(
  aggregates: readonly MockAggregate[], metrics: readonly MockMetric[], grain: Sfr3Grain, requested: string | undefined, today: Date,
): Sfr3DashboardDto {
  // BR-SFR3-005 current rows; one row per person + month, the highest id winning.
  const latest = new Map<string, MockAggregate>();
  for (const row of aggregates.filter((a) => a.isCurrent)) {
    const id = `${row.systemName.trim().toLowerCase()}|${row.month.slice(0, 7)}`;
    if ((latest.get(id)?.id ?? -1) < row.id) latest.set(id, row);
  }
  const rows = [...latest.values()].sort((a, b) => a.month.localeCompare(b.month) || a.id - b.id);

  const byKey = new Map<string, Person>();
  for (const row of rows) {
    const key = row.systemName.trim().toLowerCase();
    const person = byKey.get(key) ?? { key, name: row.systemName, team: row.team, months: new Map() };
    Object.assign(person, { name: row.systemName, team: row.team, subTeam: row.subTeam, employeeId: row.employeeId });
    person.months.set(row.month.slice(0, 7), { score: row.performanceScore ?? null, team: row.team, subTeam: row.subTeam });
    byKey.set(key, person);
  }
  const persons = [...byKey.values()].sort((a, b) => byName(a.name, b.name));
  const teams = [...new Set(rows.map((r) => r.team))].sort(byName);
  const months = [...new Set(rows.map((r) => r.month.slice(0, 7)))].sort();
  const periods = [...new Set(months.map((m) => periodKeyOf(m, grain)))].sort();
  const monthsOf = (period: string) => months.filter((m) => periodKeyOf(m, grain) === period);

  // One person at every period: the score (1 scored month = exact, more = 1-decimal average), delta, Red streak.
  const at = new Map<string, At[]>();
  for (const person of persons) {
    const series: At[] = periods.map((period) => {
      const inPeriod = monthsOf(period).flatMap((m) => (person.months.has(m) ? [person.months.get(m)!] : []));
      const scored = inPeriod.flatMap((r) => (r.score === null ? [] : [r.score]));
      const score = scored.length === 0 ? null : scored.length === 1 ? scored[0] : round1(scored.reduce((s, v) => s + v, 0) / scored.length);
      const last = inPeriod[inPeriod.length - 1];
      return { hasRow: inPeriod.length > 0, score, band: bandOf(score), delta: null, consecutiveRed: 0, team: last?.team, subTeam: last?.subTeam };
    });
    series.forEach((s, i) => {
      const before = series.slice(0, i).reverse().find((p) => p.score !== null);
      s.delta = s.score !== null && before ? round1(s.score - before.score!) : null;
      let streak = 0;
      for (let j = i; j >= 0 && series[j].hasRow && series[j].band === "Red"; j--) streak++;
      s.consecutiveRed = streak;
    });
    at.set(person.key, series);
  }

  const org = new Map<string, Bucket>();
  const team = new Map<string, Bucket>();
  const sub = new Map<string, Bucket>();
  persons.forEach((person) => at.get(person.key)!.forEach((a, i) => {
    if (!a.hasRow) return;
    add(org, periods[i], a);
    add(team, `${a.team}|${periods[i]}`, a);
    add(sub, `${a.team}|${periods[i]}|${a.subTeam ?? "—"}`, a);
  }));
  const teamAvg = (t: string, p: string | undefined) => (p === undefined ? undefined : mix(team.get(`${t}|${p}`)).average);

  // The period: the grain's key, or a month at any grain; else the latest period with data not after today.
  const nowKey = periodKeyOf(`${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, "0")}`, grain);
  const asked = requested && /^\d{4}-\d{2}$/.test(requested) && grain !== "Month" ? periodKeyOf(requested, grain) : requested;
  const period = asked && periods.includes(asked) ? asked : ([...periods].reverse().find((p) => p <= nowKey) ?? periods[periods.length - 1]);
  const index = period === undefined ? -1 : periods.indexOf(period);
  const previous = index > 0 ? periods[index - 1] : undefined;
  const atNow = (key: string) => (index < 0 ? undefined : at.get(key)![index]);

  const rank = (person: Person): Sfr3EmployeeRankDto => {
    const a = atNow(person.key);
    return {
      key: person.key, name: person.name, team: person.team, score: opt(a?.score ?? null), band: a?.band ?? "Grey",
      delta: opt(a?.delta ?? null), consecutiveRed: a?.consecutiveRed ?? 0,
    };
  };
  const present = persons.filter((p) => atNow(p.key)?.score !== null && atNow(p.key) !== undefined);
  const ranking = [...present].sort((a, b) => atNow(b.key)!.score! - atNow(a.key)!.score! || byName(a.name, b.name)).map(rank);
  const movers = present.filter((p) => atNow(p.key)!.delta !== null)
    .sort((a, b) => atNow(b.key)!.delta! - atNow(a.key)!.delta! || byName(a.name, b.name)).map(rank);
  const watchlist: Sfr3WatchlistEntryDto[] = persons.flatMap((person) => {
    const a = atNow(person.key);
    if (!a?.hasRow) return [];
    const triggers: Sfr3WatchTriggerDto[] = [];
    if (a.band === "Red") triggers.push({ code: "RedNow", label: "Red now" });
    if (a.consecutiveRed >= 2) triggers.push({ code: "RedStreak", label: "2 or more Red periods" });
    if (a.delta !== null && a.delta <= -10) triggers.push({ code: "Drop", label: "Drop of 10 or more" });
    return triggers.length > 0 ? [{ ...rank(person), triggers }] : [];
  }).sort((a, b) => b.consecutiveRed - a.consecutiveRed || (a.score ?? Infinity) - (b.score ?? Infinity) || byName(a.name, b.name));

  const monthly = (person: Person) => [...person.months.values()].flatMap((m) => (m.score === null ? [] : [m.score]));
  const stats = (person: Person) => {
    const values = monthly(person);
    if (values.length === 0) return { mean: undefined, volatility: undefined };
    const mean = values.reduce((s, v) => s + v, 0) / values.length;
    const variance = values.reduce((s, v) => s + (v - mean) ** 2, 0) / values.length;
    return { mean: round1(mean), volatility: round1(Math.sqrt(variance)) };
  };
  const point = (p: string, score: number | null | undefined): Sfr3PeriodScoreDto => ({ period: p, score: opt(score ?? null), band: bandOf(score) });
  const teamPoints = (t: string) => periods.map((p) => point(p, teamAvg(t, p)));

  const people: Sfr3EmployeeDto[] = persons.map((person) => {
    const a = atNow(person.key);
    const mates = present.filter((p) => p.team === person.team).sort((x, y) => atNow(y.key)!.score! - atNow(x.key)!.score! || byName(x.name, y.name));
    const scored = a?.score !== null && a !== undefined;
    return {
      ...rank(person), employeeId: person.employeeId, subTeam: person.subTeam,
      teamRank: scored ? mates.findIndex((m) => m.key === person.key) + 1 : undefined,
      teamScoredCount: scored ? mates.length : undefined,
      ...stats(person), monthsTracked: person.months.size, scoredMonths: monthly(person).length,
      history: periods.flatMap((p, i) => (at.get(person.key)![i].hasRow ? [point(p, at.get(person.key)![i].score)] : [])),
    };
  });

  const ranked = teams.filter((t) => period !== undefined && team.has(`${t}|${period}`))
    .sort((a, b) => (teamAvg(b, period) ?? -1) - (teamAvg(a, period) ?? -1) || byName(a, b));
  const teamMovers = previous === undefined ? [] : teams
    .flatMap((t) => { const now = teamAvg(t, period); const before = teamAvg(t, previous); return now !== undefined && before !== undefined ? [{ team: t, delta: round1(now - before) }] : []; })
    .sort((a, b) => b.delta - a.delta || byName(a.team, b.team));
  const subTeams = (t: string): Sfr3SubTeamDto[] => [...sub.entries()]
    .filter(([k]) => k.startsWith(`${t}|${period}|`))
    .map(([k, b]) => { const m = mix(b); return { subTeam: k.split("|")[2], members: m.members, average: m.average, band: m.band }; })
    .sort((a, b) => (b.average ?? -1) - (a.average ?? -1) || byName(a.subTeam, b.subTeam));

  const periodOptions = periods.map((p) => ({
    key: p, ...labelsOf(p, grain), lastMonthWithData: monthsOf(p)[monthsOf(p).length - 1], coverage: coverageOf(monthsOf(p).length, grain),
  }));
  const monthLabel = (m: string) => labelsOf(m, "Month").label;
  const cohortOrder = (a: Person, b: Person) => {
    const sa = atNow(a.key)?.score ?? null; const sb = atNow(b.key)?.score ?? null;
    return (sa === null ? 1 : 0) - (sb === null ? 1 : 0) || (sb ?? 0) - (sa ?? 0) || byName(a.name, b.name);
  };

  return {
    grain,
    period,
    periodLabel: period && labelsOf(period, grain).label,
    previousPeriod: previous,
    previousPeriodLabel: previous && labelsOf(previous, grain).label,
    coverage: period ? coverageOf(monthsOf(period).length, grain) : undefined,
    periods: periodOptions,
    summary: {
      employeeCount: persons.length, teams, scorecardRowCount: rows.length,
      metricRowCount: metrics.filter((m) => m.isCurrent).length,
      span: months.length > 0 ? `${monthLabel(months[0])} – ${monthLabel(months[months.length - 1])}` : "",
    },
    overview: {
      organisation: mix(period ? org.get(period) : undefined),
      previousOrganisation: previous ? mix(org.get(previous)) : undefined,
      organisationDelta: (() => { const n = mix(period ? org.get(period) : undefined).average; const b = previous ? mix(org.get(previous)).average : undefined; return n !== undefined && b !== undefined ? round1(n - b) : undefined; })(),
      organisationTrend: periods.map((p) => point(p, mix(org.get(p)).average)),
      teamRanking: ranked.map((t) => ({ ...mix(team.get(`${t}|${period}`)), team: t })),
      movers: teamMovers,
      topTeam: ranked.filter((t) => teamAvg(t, period) !== undefined).map((t) => ({ ...mix(team.get(`${t}|${period}`)), team: t }))[0],
      biggestMove: teamMovers.reduce<(typeof teamMovers)[number] | undefined>((best, m) => (!best || Math.abs(m.delta) > Math.abs(best.delta) ? m : best), undefined),
      heatmap: [...teams].sort((a, b) => (teamAvg(b, period) ?? -1) - (teamAvg(a, period) ?? -1) || byName(a, b)).map((t) => ({ team: t, cells: teamPoints(t) })),
    },
    teams: {
      teams: [...teams]
        .sort((a, b) => (teamAvg(a, period) === undefined ? 1 : 0) - (teamAvg(b, period) === undefined ? 1 : 0) || (teamAvg(b, period) ?? 0) - (teamAvg(a, period) ?? 0) || byName(a, b))
        .map((t) => {
          const now = teamAvg(t, period); const before = teamAvg(t, previous);
          return {
            team: t, current: mix(team.get(`${t}|${period}`)), previousAverage: before,
            delta: now !== undefined && before !== undefined ? round1(now - before) : undefined,
            history: periods.map((p) => ({ ...mix(team.get(`${t}|${p}`)), period: p })), subTeams: subTeams(t),
          };
        }),
    },
    employees: {
      people, watchlist, ranking, topPerformers: ranking.slice(0, 10), movers,
      mostImproved: movers.filter((m) => (m.delta ?? 0) > 0).slice(0, 5),
      steepestDeclines: movers.filter((m) => (m.delta ?? 0) < 0).slice(-5).reverse(),
      consistencyMap: persons.filter((p) => monthly(p).length >= 2).map((p) => ({
        key: p.key, name: p.name, team: p.team, mean: stats(p).mean!, volatility: stats(p).volatility!, band: atNow(p.key)?.hasRow ? atNow(p.key)!.band : "Grey",
      })),
    },
    trends: {
      organisationTrend: periods.map((p) => point(p, mix(org.get(p)).average)),
      teamTrajectories: teams.map((t) => ({ team: t, latestAverage: [...teamPoints(t)].reverse().find((p) => p.score !== undefined)?.score, points: teamPoints(t) })),
      periodOverPeriod: previous && period ? {
        period, previousPeriod: previous, teams: teams.map((t) => ({ team: t, previousAverage: teamAvg(t, previous), average: teamAvg(t, period) })),
      } : undefined,
      defaultCohortTeam: watchlist[0]?.team ?? teams[0],
      cohorts: teams.map((t) => ({
        team: t,
        members: persons.filter((p) => p.team === t).sort(cohortOrder).map((p) => ({
          key: p.key, name: p.name, cells: periods.map((pk, i) => point(pk, at.get(p.key)![i].hasRow ? at.get(p.key)![i].score : null)),
        })),
      })),
    },
    deepDives: deepDives(metrics.filter((m) => m.isCurrent), grain, teams.length, new Set(people.map((p) => p.key))),
  };
}

/** Notes KPIs (ruling R14), simplified: "Key: value" pairs, averaged per label and period, 1 decimal. */
function deepDives(metrics: readonly MockMetric[], grain: Sfr3Grain, scorecardTeams: number, scored: ReadonlySet<string>) {
  const parse = (notes: string | undefined) => (notes ?? "").split(/[|;\n]/).flatMap((part) => {
    const match = /^\s*([^:=]+?)\s*[:=]\s*(.+?)\s*$/.exec(part);
    const value = match ? Number(match[2].replace(/[%$,\s]/g, "")) : NaN;
    return match && Number.isFinite(value) ? [{ label: match[1], value }] : [];
  });
  const average = (values: number[]) => round1(values.reduce((s, v) => s + v, 0) / values.length);
  const byTeam = new Map<string, MockMetric[]>();
  for (const m of metrics) if (parse(m.notes).length > 0) byTeam.set(m.team, [...(byTeam.get(m.team) ?? []), m]);

  const teams: Sfr3KpiTeamDto[] = [...byTeam.entries()].sort(([a], [b]) => byName(a, b)).map(([team, rows]) => {
    const counts = new Map<string, number>();
    rows.forEach((r) => parse(r.notes).forEach((p) => counts.set(p.label, (counts.get(p.label) ?? 0) + 1)));
    const labels = [...counts.keys()].sort((a, b) => counts.get(b)! - counts.get(a)! || byName(a, b));
    const primary = labels[0];
    const ordered = [primary, ...labels.slice(1).sort(byName)];
    const periodOf = (r: MockMetric) => periodKeyOf(r.startOfPeriod.slice(0, 7), grain);
    const periodKeys = [...new Set(rows.map(periodOf))].sort();
    const valuesAt = (list: readonly MockMetric[], label: string) => {
      const monthlyRows = list.filter((r) => r.cadence === "Monthly");
      return (monthlyRows.length > 0 ? monthlyRows : list).flatMap((r) => parse(r.notes).filter((p) => p.label === label).map((p) => p.value));
    };
    const memberKeys = [...new Set(rows.map((r) => r.systemName.trim().toLowerCase()))];
    const members = memberKeys.map((key) => {
      const own = rows.filter((r) => r.systemName.trim().toLowerCase() === key);
      const last = own.map(periodOf).sort().pop()!;
      const inLast = own.filter((r) => periodOf(r) === last);
      return {
        key, name: own[own.length - 1].systemName, period: last, periodLabel: labelsOf(last, grain).label, hasScoreHistory: scored.has(key),
        values: ordered.flatMap((label) => { const v = valuesAt(inLast, label); return v.length > 0 ? [{ label, value: average(v) }] : []; }),
      };
    }).sort((a, b) => (b.values.find((v) => v.label === primary)?.value ?? -1) - (a.values.find((v) => v.label === primary)?.value ?? -1) || byName(a.name, b.name));
    return {
      team, primaryKpi: primary,
      periods: periodKeys.map((key) => ({ key, ...labelsOf(key, grain) })),
      kpis: ordered.map((label) => {
        const points = periodKeys.flatMap((p) => { const v = valuesAt(rows.filter((r) => periodOf(r) === p), label); return v.length > 0 ? [{ period: p, value: average(v) }] : []; });
        return { label, latest: points[points.length - 1]?.value, points };
      }),
      memberLabels: ordered,
      members,
    };
  });

  return { source: "Notes", sourceNote: SOURCE_NOTE, scorecardTeamCount: scorecardTeams, coveredTeamCount: teams.length, teams };
}
