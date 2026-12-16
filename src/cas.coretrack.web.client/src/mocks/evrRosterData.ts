import type { DropDownDto } from "@shared/types/api.types";
import type { EvrEmployeeRosterDto, EvrRosterRowDto, EvrRosterTeamDto } from "@features/trainee-attendance/types";
import { DEPARTMENTS, ROSTER, TEAMS, addDays } from "./evrData";

/**
 * Team Roster fixtures (Task 4a) on top of 3a's: the four teams plus Orion (no members, so it can be deleted), one
 * assignment per rostered operations employee (two with a lead of their own), a leaver who still holds an assignment,
 * and the active HRIS employees offered as team leads (more than 50, so the picker narrows). Mutable: the Team Roster
 * writes change them until the page reloads. Shapes only: the rules are the server's (EvrRosterRules).
 */

export interface MockTeam {
  teamId: number;
  teamName: string;
  departmentId: number | null;
  defaultTeamLeadId: number | null;
  isActive: boolean;
}

export interface MockAssignment {
  employeeRosterId: number;
  employeeId: number;
  teamId: number;
  teamLeadId: number | null;
  isActive: boolean;
}

export const rosterTeams: MockTeam[] = [
  ...TEAMS.map((t) => ({ teamId: t.teamId, teamName: t.teamName, departmentId: t.departmentId ?? null, defaultTeamLeadId: t.defaultTeamLeadId ?? null, isActive: true })),
  { teamId: 202, teamName: "Orion", departmentId: 12, defaultTeamLeadId: null, isActive: true },
];

const FIRST = ["Andrea", "Rafael", "Bea", "Carlo", "Dina", "Enzo", "Faye", "Gino", "Hana", "Ivan", "Joy", "Kiko", "Lara", "Migs"];
const LAST = ["Lim", "Torres", "Aguilar", "Bautista", "Cabrera", "Dela Cruz", "Estrada", "Flores"];

/** Active HRIS employees (GET team-lead-candidates): the team leads, two more leads, the operations employees, others. */
export const leadCandidates: DropDownDto[] = [
  ...TEAMS.map((t) => ({ id: t.defaultTeamLeadId as number, name: t.defaultTeamLeadName as string })),
  ...ROSTER.map((e) => ({ id: e.employeeId, name: e.name })),
  ...FIRST.flatMap((first, i) => LAST.slice(0, 5).map((last, j) => ({ id: 3000 + i * 10 + j, name: `${first} ${last}` }))),
].sort((a, b) => a.name.localeCompare(b.name));

/** A leaver: no longer active in HRIS, still assigned to Bravo, so the Employees tab lists them to be fixed. */
export const LEAVER = { employeeId: 5901, name: "Marco Diaz", departmentId: 11 };

let nextAssignmentId = 1;
export const assignments: MockAssignment[] = [
  ...ROSTER.filter((e) => e.teamId).map((e) => ({
    employeeRosterId: nextAssignmentId++, employeeId: e.employeeId, teamId: e.teamId as number,
    // Andrea Lim leads Carla Mendoza, Rafael Torres leads Isabel Torres; everyone else follows the team default.
    teamLeadId: e.employeeId === 5003 ? 3000 : e.employeeId === 5009 ? 3011 : null,
    isActive: true,
  })),
  { employeeRosterId: nextAssignmentId++, employeeId: LEAVER.employeeId, teamId: 102, teamLeadId: null, isActive: true },
];

export const newAssignmentId = () => nextAssignmentId++;

export const leadName = (id: number | null | undefined) => (id ? leadCandidates.find((c) => c.id === id)?.name : undefined);
const departmentName = (id: number | null | undefined) => DEPARTMENTS.find((d) => d.id === id)?.name;
export const activeTeam = (id: number) => rosterTeams.find((t) => t.teamId === id && t.isActive);
export const activeAssignmentOf = (employeeId: number) => assignments.find((a) => a.employeeId === employeeId && a.isActive);

export function teamDto(team: MockTeam): EvrRosterTeamDto {
  return {
    teamId: team.teamId, teamName: team.teamName, departmentId: team.departmentId, departmentName: departmentName(team.departmentId),
    defaultTeamLeadId: team.defaultTeamLeadId, defaultTeamLeadName: leadName(team.defaultTeamLeadId),
    memberCount: assignments.filter((a) => a.isActive && a.teamId === team.teamId).length,
  };
}

/** One Employees tab row: an operations employee (or the leaver) and their active assignment. */
export function employeeRosterDto(employeeId: number): EvrEmployeeRosterDto {
  const employee = ROSTER.find((e) => e.employeeId === employeeId);
  const assignment = activeAssignmentOf(employeeId);
  const team = assignment ? rosterTeams.find((t) => t.teamId === assignment.teamId) : undefined;
  const effective = assignment ? assignment.teamLeadId ?? team?.defaultTeamLeadId ?? null : null;
  return {
    employeeRosterId: assignment?.employeeRosterId,
    employeeId,
    employeeName: employee?.name ?? LEAVER.name,
    position: employee ? "Customer Service Representative" : "Team Member",
    departmentId: employee?.departmentId ?? LEAVER.departmentId,
    departmentName: departmentName(employee?.departmentId ?? LEAVER.departmentId),
    isActiveEmployee: Boolean(employee),
    teamId: team?.teamId, teamName: team?.teamName,
    teamLeadId: assignment?.teamLeadId ?? undefined, teamLeadName: leadName(assignment?.teamLeadId),
    effectiveTeamLeadId: effective ?? undefined, effectiveTeamLeadName: leadName(effective),
  };
}

/** Every operations employee, plus anyone else holding an active assignment (the leaver), sorted by name. */
export function employeeRosterRows(): EvrEmployeeRosterDto[] {
  const ids = new Set([...ROSTER.map((e) => e.employeeId), ...assignments.filter((a) => a.isActive).map((a) => a.employeeId)]);
  return [...ids].map(employeeRosterDto).sort((a, b) => a.employeeName.localeCompare(b.employeeName));
}

/**
 * The Roster page rows: 3a's operations employees with their CURRENT Team Roster team, and a regularization date for
 * most (hire + 6 months: recent hires read "expected", the long-serving staff are regular already; none for a few, as
 * HRIS placeholders are hidden).
 */
export function rosterRows(): EvrRosterRowDto[] {
  return ROSTER.map((e, i) => {
    const assignment = activeAssignmentOf(e.employeeId);
    const team = assignment ? activeTeam(assignment.teamId) : undefined;
    return {
      ...e,
      teamId: team?.teamId, teamName: team?.teamName,
      regularizationDate: i % 4 === 3 ? undefined : addDays(e.dateHired, 180),
    };
  });
}
