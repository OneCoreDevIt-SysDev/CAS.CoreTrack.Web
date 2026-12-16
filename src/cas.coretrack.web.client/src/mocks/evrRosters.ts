import { delay, http } from "msw";
import type {
  AssignEvrEmployeeRosterRequest, SaveEvrRosterTeamRequest, UpdateEvrEmployeeRosterRequest,
} from "@features/trainee-attendance/types";
import { DEPARTMENTS, ROSTER } from "./evrData";
import {
  activeAssignmentOf, activeTeam, assignments, employeeRosterDto, employeeRosterRows, leadCandidates, newAssignmentId,
  rosterRows, rosterTeams, teamDto,
} from "./evrRosterData";
import { fail, invalid, ok, refused } from "./traineeAttendance";

/**
 * Mirrors the roster controllers (Task 2d; EvrRosterController, EvrRosterTeamsController, EvrEmployeeRostersController):
 * every route needs evr.roster (a TL gets "Missing permission 'evr.roster'.", ruling R27), then reach All; the 400 keys
 * and messages of EvrRosterValidators.cs, the 404s of NotFoundException.For, and the 409 texts of EvrRosterRules
 * (taken name, a team with members, a deleted team, already assigned, and the R29 guards). Writes are soft: a removed
 * assignment or deleted team stays with IsActive false. Switches, in sessionStorage:
 * - `coretrack.mock.evrRosterReach = "none"`: the caller holds evr.roster but no type that reaches every trainee, so
 *   every roster call answers the server's 403.
 * - `coretrack.mock.evrRosterGuard = "employee" | "lead" | "department" | "team"`: the matching R29 guard refuses the
 *   next writes with its 409 (as if HRIS changed after the lists loaded).
 */
const evr = "/api/evr";

const MESSAGES = {
  managementOnly: "This Trainee Attendance action is for Administrators, Operations Managers and Business Process Managers only.",
  teamNameRequired: "Team name is required.",
  teamNameTooLong: "Team name must be 100 characters or fewer.",
  employeeRequired: "Employee is required.",
  teamRequired: "Team is required.",
  ownTeamLead: "An employee cannot be their own team lead.",
  teamMissing: "The selected team does not exist or has been deleted.",
  alreadyAssigned: "This employee is already assigned to a team. Edit their existing assignment instead.",
  employeeNotEligible: "Only active operations employees can be assigned to a team.",
  teamLeadNotActive: "The selected team lead is not an active employee.",
  departmentMissing: "The selected department does not exist or is inactive.",
} as const;

const guard = () => sessionStorage.getItem("coretrack.mock.evrRosterGuard");

/** [HasPermission(evr.roster)] then `EnsureReachesAllAsync`: null when allowed. */
function rosterRefused(request: Request) {
  const denied = refused(request, "evr.roster");
  if (denied) return denied;
  return sessionStorage.getItem("coretrack.mock.evrRosterReach") === "none" ? fail(403, MESSAGES.managementOnly) : null;
}

const isLead = (id: number) => guard() !== "lead" && leadCandidates.some((c) => c.id === id);

/** `SaveEvrRosterTeamRequestValidator`, the taken-name check and the R29 guards (a changed value only on edit). */
function checkTeam(body: SaveEvrRosterTeamRequest, current?: { teamId: number; departmentId: number | null; defaultTeamLeadId: number | null }) {
  const name = (body.teamName ?? "").trim();
  if (!name) return invalid({ TeamName: [MESSAGES.teamNameRequired] });
  if (name.length > 100) return invalid({ TeamName: [MESSAGES.teamNameTooLong] });
  if (rosterTeams.some((t) => t.isActive && t.teamId !== current?.teamId && t.teamName.toLowerCase() === name.toLowerCase())) {
    return fail(409, `A team named "${name}" already exists.`);
  }
  const department = body.departmentId;
  if (department && department !== current?.departmentId && (guard() === "department" || !DEPARTMENTS.some((d) => d.id === department))) {
    return fail(409, MESSAGES.departmentMissing);
  }
  const lead = body.defaultTeamLeadId;
  if (lead && lead !== current?.defaultTeamLeadId && !isLead(lead)) return fail(409, MESSAGES.teamLeadNotActive);
  return null;
}

export const evrRosterHandlers = [
  // ---- Roster page and the lookups Add trainee / Run detection use ------------------------------------------------
  http.get(`${evr}/roster`, async ({ request }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    await delay(200);
    const q = new URL(request.url).searchParams;
    const term = (q.get("search") ?? "").trim().toLowerCase();
    return ok(rosterRows().filter((e) =>
      (!q.get("departmentId") || e.departmentId === Number(q.get("departmentId")))
      && (!q.get("teamId") || e.teamId === Number(q.get("teamId")))
      && (!term || e.name.toLowerCase().includes(term) || (e.eid ?? "").toLowerCase().includes(term)))
      .sort((a, b) => a.sortName.localeCompare(b.sortName)));
  }),

  http.get(`${evr}/roster-teams/departments`, ({ request }) => rosterRefused(request) ?? ok(DEPARTMENTS)),

  // ---- Teams (EvrRosterTeamsController) ---------------------------------------------------------------------------
  http.get(`${evr}/roster-teams`, async ({ request }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    await delay(150);
    return ok(rosterTeams.filter((t) => t.isActive).map(teamDto).sort((a, b) => a.teamName.localeCompare(b.teamName)));
  }),

  http.get(`${evr}/roster-teams/:id`, ({ request, params }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    const team = activeTeam(Number(params.id));
    return team ? ok(teamDto(team)) : fail(404, `Team with id ${String(params.id)} was not found.`);
  }),

  http.post(`${evr}/roster-teams`, async ({ request }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    const body = (await request.json()) as SaveEvrRosterTeamRequest;
    await delay(300);
    const refusal = checkTeam(body);
    if (refusal) return refusal;
    const team = {
      teamId: Math.max(...rosterTeams.map((t) => t.teamId)) + 1, teamName: body.teamName.trim(),
      departmentId: body.departmentId ?? null, defaultTeamLeadId: body.defaultTeamLeadId ?? null, isActive: true,
    };
    rosterTeams.push(team);
    return ok(teamDto(team), "Team added successfully.");
  }),

  http.put(`${evr}/roster-teams/:id`, async ({ request, params }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    const body = (await request.json()) as SaveEvrRosterTeamRequest;
    await delay(300);
    const team = activeTeam(Number(params.id));
    if (!team) return fail(404, `Team with id ${String(params.id)} was not found.`);
    const refusal = checkTeam(body, team);
    if (refusal) return refusal;
    Object.assign(team, { teamName: body.teamName.trim(), departmentId: body.departmentId ?? null, defaultTeamLeadId: body.defaultTeamLeadId ?? null });
    return ok(teamDto(team), "Team updated successfully.");
  }),

  // Soft delete; 409 while the team has active members (EvrRosterRules.DeleteBlocker).
  http.delete(`${evr}/roster-teams/:id`, async ({ request, params }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    await delay(300);
    const team = activeTeam(Number(params.id));
    if (!team) return fail(404, `Team with id ${String(params.id)} was not found.`);
    const members = teamDto(team).memberCount;
    if (members > 0) return fail(409, `This team still has ${members} member(s). Move or remove them before deleting the team.`);
    team.isActive = false;
    return ok(undefined, "Team deleted successfully.");
  }),

  // ---- Assignments (EvrEmployeeRostersController) -----------------------------------------------------------------
  http.get(`${evr}/employee-rosters/team-lead-candidates`, ({ request }) => rosterRefused(request) ?? ok(leadCandidates)),

  http.get(`${evr}/employee-rosters`, async ({ request }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    await delay(200);
    return ok(employeeRosterRows());
  }),

  http.get(`${evr}/employee-rosters/:id`, ({ request, params }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    const row = assignments.find((a) => a.employeeRosterId === Number(params.id) && a.isActive);
    return row ? ok(employeeRosterDto(row.employeeId)) : fail(404, `Team Roster assignment with id ${String(params.id)} was not found.`);
  }),

  http.post(`${evr}/employee-rosters`, async ({ request }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    const body = (await request.json()) as AssignEvrEmployeeRosterRequest;
    await delay(300);
    const errors: Record<string, string[]> = {};
    if (!(body.employeeId > 0)) errors.EmployeeId = [MESSAGES.employeeRequired];
    if (!(body.teamId > 0)) errors.TeamId = [MESSAGES.teamRequired];
    if (body.teamLeadId && body.teamLeadId === body.employeeId) errors.TeamLeadId = [MESSAGES.ownTeamLead];
    if (Object.keys(errors).length > 0) return invalid(errors);
    if (guard() === "team" || !activeTeam(body.teamId)) return fail(409, MESSAGES.teamMissing);
    if (activeAssignmentOf(body.employeeId)) return fail(409, MESSAGES.alreadyAssigned);
    if (guard() === "employee" || !ROSTER.some((e) => e.employeeId === body.employeeId)) return fail(409, MESSAGES.employeeNotEligible);
    if (body.teamLeadId && !isLead(body.teamLeadId)) return fail(409, MESSAGES.teamLeadNotActive);
    // R28: the server carries the employee's SFR3 system name over from their last removed row; nothing to mock here.
    assignments.push({ employeeRosterId: newAssignmentId(), employeeId: body.employeeId, teamId: body.teamId, teamLeadId: body.teamLeadId ?? null, isActive: true });
    return ok(employeeRosterDto(body.employeeId), "Employee assigned successfully.");
  }),

  http.put(`${evr}/employee-rosters/:id`, async ({ request, params }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    const body = (await request.json()) as UpdateEvrEmployeeRosterRequest;
    await delay(300);
    if (!(body.teamId > 0)) return invalid({ TeamId: [MESSAGES.teamRequired] });
    const row = assignments.find((a) => a.employeeRosterId === Number(params.id) && a.isActive);
    if (!row) return fail(404, `Team Roster assignment with id ${String(params.id)} was not found.`);
    if (body.teamLeadId === row.employeeId) return invalid({ TeamLeadId: [MESSAGES.ownTeamLead] });
    if (guard() === "team" || !activeTeam(body.teamId)) return fail(409, MESSAGES.teamMissing);
    if (body.teamLeadId && body.teamLeadId !== row.teamLeadId && !isLead(body.teamLeadId)) return fail(409, MESSAGES.teamLeadNotActive);
    Object.assign(row, { teamId: body.teamId, teamLeadId: body.teamLeadId ?? null });
    return ok(employeeRosterDto(row.employeeId), "Assignment updated successfully.");
  }),

  // Remove from Team: soft (IsActive false); the row stays.
  http.delete(`${evr}/employee-rosters/:id`, async ({ request, params }) => {
    const denied = rosterRefused(request);
    if (denied) return denied;
    await delay(300);
    const row = assignments.find((a) => a.employeeRosterId === Number(params.id) && a.isActive);
    if (!row) return fail(404, `Team Roster assignment with id ${String(params.id)} was not found.`);
    row.isActive = false;
    return ok(undefined, "Assignment removed successfully.");
  }),
];

