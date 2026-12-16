import type {
  EvrCertificationDetailDto, EvrDayClassification, EvrLevelEventDto, EvrRosterRowDto, EvrRosterTeamDto, EvrRuleLevelDto,
  EvrRuleSetDto, EvrTraineeDayDto, EvrTraineeDetailDto, EvrTraineeExtensionDto, EvrTraineeRemarkDto, EvrTraineeReportDto,
  EvrTraineeRowDto,
} from "@features/trainee-attendance/types";

/**
 * Trainee Attendance fixtures (Plan 09) for the mocked API: every level (0 to 4), stage (1-30, 31-60, 61-90, 91+) and
 * Tracker status (Active, Finalising, Completed, Excluded), three departments and four Team Roster teams, one trainee
 * with no team. Dates are relative to today in Manila, so the day numbers stay true. Rule set v1 is the seeded one
 * (EVR_Attendance_Schema.sql). Shapes only: the counting, levels and scores are the server's.
 */

const DAY_MS = 86_400_000;
export const today = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Manila" }).format(new Date());
export const addDays = (iso: string, days: number) => {
  const [y, m, d] = iso.split("-").map(Number);
  return new Date(Date.UTC(y, m - 1, d) + days * DAY_MS).toISOString().slice(0, 10);
};
/** Manila wall-clock time without an offset, as the server sends it (ADR 0009). */
export const nowStamp = () => new Date(Date.now() + 8 * 3_600_000).toISOString().slice(0, 19);

export const DEPARTMENTS = [
  { id: 11, name: "HCV Support" },
  { id: 12, name: "Telco Sales" },
  { id: 13, name: "Retail Care" },
];

export const TEAMS: EvrRosterTeamDto[] = [
  { teamId: 101, teamName: "Alpha", departmentId: 11, departmentName: "HCV Support", defaultTeamLeadId: 2001, defaultTeamLeadName: "Maria Santos", memberCount: 6 },
  { teamId: 102, teamName: "Bravo", departmentId: 11, departmentName: "HCV Support", defaultTeamLeadId: 2002, defaultTeamLeadName: "Jose Ramos", memberCount: 4 },
  { teamId: 201, teamName: "Phoenix", departmentId: 12, departmentName: "Telco Sales", defaultTeamLeadId: 2003, defaultTeamLeadName: "Liza Cruz", memberCount: 5 },
  { teamId: 301, teamName: "Nova", departmentId: 13, departmentName: "Retail Care", defaultTeamLeadId: 2004, defaultTeamLeadName: "Paolo Reyes", memberCount: 3 },
];

export const RULE_LEVELS: EvrRuleLevelDto[] = [
  { level: 1, minAbsences: 1, minLateCount: 1, minLateMinutesExclusive: 0, scorePercent: 100, sanctionName: "Verbal Warning", certificationEffectText: "Employees remain eligible for certification. Attendance expectations are reinforced and documented." },
  { level: 2, minAbsences: 2, minLateCount: 4, minLateMinutesExclusive: 60, scorePercent: 90, sanctionName: "Written Warning", certificationEffectText: "Employees remain eligible but are placed under formal attendance monitoring." },
  { level: 3, minAbsences: 3, minLateCount: 7, minLateMinutesExclusive: 120, scorePercent: 80, sanctionName: "Final Written Warning", certificationEffectText: "Employees are at the maximum allowable attendance threshold for certification. Any succeeding occurrence may result in non-certification." },
  { level: 4, minAbsences: 5, minLateCount: 10, minLateMinutesExclusive: 180, scorePercent: null, sanctionName: "End of Probationary Employment / Non-Certification", certificationEffectText: "Employee exceeds the allowable attendance threshold. Subject to formal review which may result in non-certification." },
];

export const RULE_SET_V1: EvrRuleSetDto = {
  ruleSetId: 1, version: 1, effectiveDate: "2026-01-01", graceMinutes: 0, settlementDays: 2, scoreWeightPercent: 40,
  draftOnSameLevelOccurrence: false, isActive: true, createdAt: "2026-01-01T08:00:00", departmentIds: [], levels: RULE_LEVELS,
};

interface Spec {
  id: number; employeeId: number; eid: string; name: string; dept: number; team?: number;
  day: number; windowDays?: number; status: "Active" | "Finalising" | "Completed" | "Excluded"; level: number;
  abs: number; late: number; lateMin: number; source?: "Auto" | "Manual"; evaluated?: boolean; endReason?: string;
}

const SPECS: Spec[] = [
  { id: 1, employeeId: 5001, eid: "OPS-5001", name: "Ana Reyes", dept: 11, team: 101, day: 12, status: "Active", level: 0, abs: 0, late: 0, lateMin: 0 },
  { id: 2, employeeId: 5002, eid: "OPS-5002", name: "Ben Cruz", dept: 11, team: 101, day: 25, status: "Active", level: 1, abs: 1, late: 2, lateMin: 18 },
  { id: 3, employeeId: 5003, eid: "OPS-5003", name: "Carla Mendoza", dept: 11, team: 102, day: 41, status: "Active", level: 2, abs: 2, late: 3, lateMin: 44 },
  { id: 4, employeeId: 5004, eid: "OPS-5004", name: "Dan Villanueva", dept: 12, team: 201, day: 58, status: "Active", level: 3, abs: 3, late: 5, lateMin: 97 },
  { id: 5, employeeId: 5005, eid: "OPS-5005", name: "Elena Garcia", dept: 12, team: 201, day: 73, status: "Active", level: 4, abs: 5, late: 9, lateMin: 162 },
  { id: 6, employeeId: 5006, eid: "OPS-5006", name: "Felix Navarro", dept: 13, team: 301, day: 66, status: "Active", level: 1, abs: 0, late: 1, lateMin: 6, source: "Manual" },
  { id: 7, employeeId: 5007, eid: "OPS-5007", name: "Grace Aquino", dept: 13, day: 3, status: "Active", level: 0, abs: 0, late: 0, lateMin: 0, evaluated: false },
  { id: 8, employeeId: 5008, eid: "OPS-5008", name: "Hector Lim", dept: 11, team: 102, day: 95, windowDays: 104, status: "Active", level: 2, abs: 2, late: 4, lateMin: 61 },
  { id: 9, employeeId: 5009, eid: "OPS-5009", name: "Isabel Torres", dept: 12, team: 201, day: 33, status: "Active", level: 0, abs: 0, late: 0, lateMin: 0 },
  { id: 10, employeeId: 5010, eid: "OPS-5010", name: "Jun Bautista", dept: 11, team: 101, day: 88, status: "Active", level: 3, abs: 3, late: 7, lateMin: 130 },
  { id: 11, employeeId: 5011, eid: "OPS-5011", name: "Karen Dizon", dept: 13, team: 301, day: 90, status: "Finalising", level: 1, abs: 1, late: 0, lateMin: 0 },
  { id: 12, employeeId: 5012, eid: "OPS-5012", name: "Leo Santos", dept: 11, team: 102, day: 90, status: "Finalising", level: 0, abs: 0, late: 0, lateMin: 0 },
  { id: 13, employeeId: 5013, eid: "OPS-5013", name: "Mia Ramos", dept: 12, team: 201, day: 90, status: "Completed", level: 2, abs: 2, late: 5, lateMin: 70 },
  { id: 14, employeeId: 5014, eid: "OPS-5014", name: "Noel Castro", dept: 11, team: 101, day: 47, status: "Completed", level: 1, abs: 1, late: 1, lateMin: 9, endReason: "Resigned" },
  { id: 15, employeeId: 5015, eid: "OPS-5015", name: "Olivia Pascual", dept: 13, team: 301, day: 20, status: "Excluded", level: 0, abs: 0, late: 1, lateMin: 4 },
  { id: 16, employeeId: 5016, eid: "OPS-5016", name: "Paolo Fernandez", dept: 12, day: 61, status: "Excluded", level: 2, abs: 2, late: 2, lateMin: 33, source: "Manual" },
];

const SCORE: Record<number, number | null> = { 0: 100, 1: 100, 2: 90, 3: 80, 4: null };
const deptName = (id: number) => DEPARTMENTS.find((d) => d.id === id)?.name;
const teamName = (id?: number) => TEAMS.find((t) => t.teamId === id)?.teamName;

function row(s: Spec): EvrTraineeRowDto {
  const windowDays = s.windowDays ?? 90;
  const daysAgo = s.status === "Completed" || s.status === "Excluded" ? 30 : s.status === "Finalising" ? 1 : 0;
  const windowStart = addDays(today, -(s.day - 1) - daysAgo);
  const evaluated = s.evaluated ?? true;
  const score = SCORE[s.level];
  const reference = s.level > 0 ? `EVR-2026-${String(40 + s.id).padStart(4, "0")}` : undefined;
  return {
    enrolmentId: s.id, employeeId: s.employeeId, eid: s.eid, employeeName: s.name,
    departmentId: s.dept, departmentName: deptName(s.dept), teamId: s.team, teamName: teamName(s.team),
    dateHired: windowStart, windowStart, windowEnd: addDays(windowStart, windowDays - 1),
    periodEndDate: s.endReason ? addDays(windowStart, s.day - 1) : undefined, endReason: s.endReason,
    dayNumber: s.day, windowDays,
    enrolmentStatus: s.status === "Finalising" ? "Active" : s.status, trackerStatus: s.status,
    source: s.source ?? "Auto", hasBeenEvaluated: evaluated,
    absenceCount: s.abs, lateCount: s.late, lateMinutesTotal: s.lateMin, currentLevel: s.level,
    scorePercent: evaluated ? score : undefined, scorePoints: evaluated && score !== null ? (score * 40) / 100 : undefined,
    evaluatedThroughDate: evaluated ? addDays(today, -2 - daysAgo) : undefined,
    latestEventLevel: s.level > 0 ? s.level : undefined, latestEventStatus: s.level > 0 ? "Consumed" : undefined,
    latestEvrId: reference ? s.id * 10 : undefined, latestEvrReference: reference,
    latestEvrLevel: reference ? s.level : undefined,
    latestEvrStatus: reference ? (["Draft Ready", "Approved", "Issued", "Signed"][s.id % 4]) : undefined,
  };
}

/** The mutable Tracker: Add trainee, Remove and Extend change it until the page reloads. */
export const trainees: EvrTraineeRowDto[] = SPECS.map(row);

export const remarks = new Map<number, EvrTraineeRemarkDto[]>([
  [2, [{ traineeRemarkId: 1, remark: "Called in sick on the 2nd week; medical certificate pending.", createdBy: 2001, createdByName: "Maria Santos", createdAt: `${addDays(today, -14)}T10:15:00` }]],
  [5, [
    { traineeRemarkId: 2, remark: "Discussed the Level 3 memo with the trainee. Commute issues; agreed on an earlier shift trial.", createdBy: 2003, createdByName: "Liza Cruz", createdAt: `${addDays(today, -9)}T16:40:00` },
    { traineeRemarkId: 3, remark: "Second absence this month. Escalating to the OM.", createdBy: 2003, createdByName: "Liza Cruz", createdAt: `${addDays(today, -3)}T09:05:00` },
  ]],
]);

export const extensions = new Map<number, EvrTraineeExtensionDto[]>([
  [8, [{
    days: 14, reason: "Missed two weeks of nesting for a hospital stay.", previousEnd: addDays(trainees[7].windowStart, 89),
    newEnd: trainees[7].windowEnd, performedBy: 1001, performedByName: "Template Developer", performedAt: `${addDays(today, -6)}T11:20:00`,
  }]],
]);

function events(t: EvrTraineeRowDto): EvrLevelEventDto[] {
  return Array.from({ length: t.currentLevel }, (_, i) => {
    const level = i + 1;
    const rule = RULE_LEVELS[i];
    return {
      levelEventId: t.enrolmentId * 10 + level, level, previousLevel: i, triggerCounters: rule.minAbsences && t.absenceCount >= rule.minAbsences ? "Absences" : "Late count",
      absenceCount: Math.min(t.absenceCount, rule.minAbsences ?? 0), lateCount: Math.min(t.lateCount, rule.minLateCount ?? 0),
      lateMinutesTotal: Math.min(t.lateMinutesTotal, (rule.minLateMinutesExclusive ?? 0) + 1),
      status: level === t.currentLevel && t.trackerStatus === "Excluded" ? "Withdrawn" : level === t.currentLevel && t.enrolmentId === 10 ? "NeedsReview" : "Consumed",
      createdAt: `${addDays(t.windowStart, Math.round(((level) / (t.currentLevel + 1)) * t.dayNumber))}T06:00:00`,
      alertSentAt: level === 4 ? `${addDays(today, -1)}T06:02:00` : undefined,
    };
  });
}

function reports(t: EvrTraineeRowDto, list: EvrLevelEventDto[]): EvrTraineeReportDto[] {
  const states = ["Draft Ready", "Approved", "Issued", "Signed"] as const;
  return list.map((e, i) => {
    const status = t.enrolmentId === 3 && i === 0 ? "Cancelled" : states[(t.enrolmentId + i) % 4];
    return {
      reportId: e.levelEventId, referenceCode: status === "Draft Ready" ? `DRAFT-2026-${String(e.levelEventId).padStart(4, "0")}` : `EVR-2026-${String(e.levelEventId).padStart(4, "0")}`,
      level: e.level, effectiveSanction: RULE_LEVELS[e.level - 1].sanctionName, status, memoStatus: status === "Draft Ready" ? "None" : "Generated",
      needsReview: e.status === "NeedsReview", isManual: false,
      cancelReason: status === "Cancelled" ? "Superseded by Level 2" : undefined,
      signingState: status === "Issued" ? "Awaiting head" : status === "Signed" ? "Signed" : status === "Approved" ? "Not sent" : undefined,
      createdAt: e.createdAt,
    };
  }).reverse();
}

/** Recomputes made in this session (Task 4a's Certification Summary), per enrolment, oldest first. */
export const recomputes = new Map<number, { at: string; reason: string }[]>();

function certification(t: EvrTraineeRowDto): EvrCertificationDetailDto | undefined {
  if (t.trackerStatus !== "Completed") return undefined;
  const periodEnd = t.periodEndDate ?? t.windowEnd;
  const extra = recomputes.get(t.enrolmentId) ?? [];
  const seeded = t.enrolmentId === 13
    ? [{ at: `${addDays(periodEnd, 5)}T14:30:00`, reason: "HR corrected two clock-ins." }] : [];
  const last = [...seeded, ...extra].at(-1);
  const counts = { FinalLevel: t.currentLevel, ScorePercent: t.scorePercent, AbsenceCount: t.absenceCount, LateCount: t.lateCount, LateMinutesTotal: t.lateMinutesTotal };
  return {
    lastRecomputedAt: last?.at, lastRecomputeReason: last?.reason,
    certificationSummaryId: t.enrolmentId, enrolmentId: t.enrolmentId, employeeId: t.employeeId, eid: t.eid, traineeName: t.employeeName,
    departmentId: t.departmentId, departmentName: t.departmentName, teamId: t.teamId, teamName: t.teamName, position: "Customer Service Representative",
    dateHired: t.dateHired, windowStart: t.windowStart, windowEnd: t.windowEnd, periodEnd, dayNumber: t.dayNumber, windowDays: t.windowDays,
    endType: t.endReason ? "Ended early" : "Completed", endReason: t.endReason, ruleSetVersion: 1, finalLevel: t.currentLevel,
    sanctionName: t.currentLevel > 0 ? RULE_LEVELS[t.currentLevel - 1].sanctionName : undefined,
    scorePercent: t.scorePercent, scorePoints: t.scorePoints, absenceCount: t.absenceCount, lateCount: t.lateCount, lateMinutesTotal: t.lateMinutesTotal,
    isFinalised: true, hasBeenEvaluated: true, evaluatedThrough: periodEnd, finalisedAt: `${addDays(periodEnd, 3)}T06:00:00`,
    recomputeCount: seeded.length + extra.length, evrsIssued: t.currentLevel, evrsSigned: Math.max(0, t.currentLevel - 1), evrsOpen: t.currentLevel > 0 ? 1 : 0, evrsCancelled: 0,
    highestLevelIssued: t.currentLevel || undefined,
    history: [
      ...(t.endReason ? [{ action: "PeriodEndedEarly", detail: JSON.stringify({ PeriodEndDate: periodEnd, reason: t.endReason }), performedAt: `${addDays(periodEnd, 1)}T06:00:00` }] : []),
      { action: "Finalised", detail: "{}", performedAt: `${addDays(periodEnd, 3)}T06:00:00` },
      ...(t.enrolmentId === 13 ? [{
        action: "SummaryRecomputed", performedBy: 1001, performedAt: `${addDays(periodEnd, 5)}T14:30:00`,
        detail: JSON.stringify({ reason: "HR corrected two clock-ins.", before: { FinalLevel: 2, ScorePercent: 90, AbsenceCount: 2, LateCount: 6, LateMinutesTotal: 81 }, after: { FinalLevel: 2, ScorePercent: 90, AbsenceCount: 2, LateCount: 5, LateMinutesTotal: 70 } }),
      }] : []),
      ...extra.map((r) => ({
        action: "SummaryRecomputed", performedBy: 1001, performedAt: r.at, detail: JSON.stringify({ reason: r.reason, before: counts, after: counts }),
      })),
    ],
  };
}

export function detailOf(t: EvrTraineeRowDto): EvrTraineeDetailDto {
  const list = events(t);
  const bound = (value: number, key: "minAbsences" | "minLateCount" | "minLateMinutesExclusive", exclusive = false) =>
    RULE_LEVELS.map((l) => l[key]).find((b): b is number => b !== null && b !== undefined && (exclusive ? b >= value : b > value)) ?? null;
  return {
    trainee: t,
    finaliseOn: t.trackerStatus === "Finalising" ? addDays(t.windowEnd, 3) : undefined,
    ruleSetId: 1, ruleSetVersion: 1, levels: RULE_LEVELS,
    nextAbsenceBound: bound(t.absenceCount, "minAbsences") ?? undefined,
    nextLateCountBound: bound(t.lateCount, "minLateCount") ?? undefined,
    nextLateMinutesBound: bound(t.lateMinutesTotal, "minLateMinutesExclusive", true) ?? undefined,
    events: list, reports: reports(t, list), remarks: remarks.get(t.enrolmentId) ?? [], extensions: extensions.get(t.enrolmentId) ?? [],
    certification: certification(t),
  };
}

export const certificationOf = certification;

/** Every shift date of the window up to today: weekends off, the counted absences and lates spread over it. */
export function daysOf(t: EvrTraineeRowDto): EvrTraineeDayDto[] {
  const last = t.trackerStatus === "Active" || t.trackerStatus === "Finalising" ? today : (t.periodEndDate ?? t.windowEnd);
  const cutoff = addDays(today, -2);
  const days: EvrTraineeDayDto[] = [];
  let absences = t.absenceCount;
  let lates = t.lateCount;
  for (let d = t.windowStart, i = 0; d <= last && d <= t.windowEnd; d = addDays(d, 1), i++) {
    const weekday = new Date(`${d}T00:00:00Z`).getUTCDay();
    const settled = d <= cutoff;
    let classification: EvrDayClassification = weekday === 0 || weekday === 6 ? "NoShift" : "OnTime";
    let minutesLate: number | undefined;
    if (classification === "OnTime" && i % 7 === 2 && absences > 0) { classification = "Absence"; absences--; }
    else if (classification === "OnTime" && i % 5 === 1 && lates > 0) { classification = "Late"; minutesLate = Math.max(1, Math.round(t.lateMinutesTotal / Math.max(t.lateCount, 1))); lates--; }
    else if (classification === "OnTime" && i % 23 === 4) classification = "Excused";
    const shift = classification === "NoShift" ? {} : {
      scheduledStart: `${d}T08:00:00`, effectiveStart: `${d}T08:00:00`,
      actualClockIn: classification === "Absence" || classification === "Excused" ? undefined : `${d}T08:${String(minutesLate ?? 0).padStart(2, "0").slice(-2)}:00`,
    };
    days.push({
      shiftDate: d, mnlShiftDate: d, ...shift, minutesLate, classification,
      scheduleTagName: classification === "Excused" ? "Approved leave" : undefined,
      isSettled: settled, counted: settled && (classification === "Absence" || classification === "Late"),
    });
  }
  return days;
}

/** Active operations employees for Add trainee (GET api/evr/roster): two not yet on the Tracker per department. */
export const ROSTER: EvrRosterRowDto[] = [
  ...trainees.map((t) => ({
    employeeId: t.employeeId, eid: t.eid, name: t.employeeName, sortName: t.employeeName.split(" ").reverse().join(", "),
    position: "Customer Service Representative", departmentId: t.departmentId, departmentName: t.departmentName,
    teamId: t.teamId, teamName: t.teamName, dateHired: t.dateHired,
  })),
  ...[
    [5101, "Quinn Herrera", 11, 101], [5102, "Rosa Valdez", 11, 102], [5103, "Sam Ocampo", 12, 201],
    [5104, "Tina Morales", 12, undefined], [5105, "Uriel Domingo", 13, 301], [5106, "Vera Salazar", 13, undefined],
  ].map(([id, name, dept, team], i) => ({
    employeeId: id as number, eid: `OPS-${id as number}`, name: name as string, sortName: (name as string).split(" ").reverse().join(", "),
    position: "Customer Service Representative", departmentId: dept as number, departmentName: deptName(dept as number),
    teamId: team as number | undefined, teamName: teamName(team as number | undefined), dateHired: addDays(today, -(5 + i * 3)),
  })),
  // Long-serving staff (Task 4a's Roster page: regular already). Add trainee answers 409: their window has ended.
  ...[
    [5201, "Nina Velasco", 11, 101, "Senior Customer Service Representative", -720], [5202, "Oscar Pineda", 12, 201, "Quality Analyst", -540],
    [5203, "Pia Robles", 13, 301, "Senior Customer Service Representative", -410],
  ].map(([id, name, dept, team, position, hired]) => ({
    employeeId: id as number, eid: `OPS-${id as number}`, name: name as string, sortName: (name as string).split(" ").reverse().join(", "),
    position: position as string, departmentId: dept as number, departmentName: deptName(dept as number),
    teamId: team as number, teamName: teamName(team as number), dateHired: addDays(today, hired as number),
  })),
];
