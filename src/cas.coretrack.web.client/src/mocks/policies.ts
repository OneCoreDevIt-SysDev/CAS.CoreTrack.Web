import { HttpResponse, http } from "msw";
import type { DataTableResponse, DropDownDto } from "@shared/types/api.types";
import { PREVIEW_HEADER } from "@shared/coretrack/lib/preview";
import { signatureProblem } from "@shared/coretrack/lib/signatureImage";
import type {
  PolicyDocumentHeaderDto, PolicyEmployeeStatusDto, PolicyListItemDto, PolicyManagementRoleDto, PolicyMineItemDto,
  PolicySignerDto, PolicySummaryDto, PolicyTableRequest,
} from "@features/policies/types";
import { MOCK_ROLE, mockUser } from "./fixtures";
import { buildPolicyDocx, type MockStamp } from "./policyDocx";
import { DEPARTMENTS, PEOPLE, SFR3, manilaNow, nameOf, person } from "./scorecards";

/**
 * Mirrors PoliciesController for UI work: the DTO shapes, the envelope, the 400 keys, 404 out of reach, the 409
 * texts, the per-viewer flags, the required set worked out at query time (R4) and HR's lack of any policy
 * permission (403, decision D2). Shape only: the real access rules, the stamping and the contract are the server's.
 *
 * Dev walk-throughs only: `sessionStorage["coretrack.mock.policyActAs"]` makes these handlers answer as another
 * caller, so one browser can play each part: `"dl"` = a Department Lead of Operations - Customer Support (manage
 * reach = documents with a row for that department, ruling R1); an employee id such as `"2001"` = that employee with
 * no manage reach (an Agent). Unset = the fixture Admin (manage reach = every document). The client's own signed-in
 * user does not change.
 */
const ADMIN = mockUser.referenceId;
const SUPPORT = 7;
const base = "/api/policies";

type Persona = { me: number; manage: "all" | "none" | number };
function persona(request: Request): Persona {
  if (request.headers.get(PREVIEW_HEADER) === "AGENT") return { me: ADMIN, manage: "none" };
  const actAs = sessionStorage.getItem("coretrack.mock.policyActAs");
  if (actAs === "dl") return { me: 2003, manage: SUPPORT };
  return Number(actAs) > 0 ? { me: Number(actAs), manage: "none" } : { me: ADMIN, manage: "all" };
}

/**
 * ISS-010: Policies teams are Team Roster teams. Their ids (5xx/6xx) are deliberately unlike the HRIS team ids the
 * shared people carry (191/192/71), and membership crosses them (Juan is HRIS Team Alpha but on roster team 502), so
 * a screen or handler reading the wrong source shows the wrong people. Keyed by the roster team's department.
 */
const ROSTER_TEAMS: Record<number, DropDownDto[]> = {
  [SFR3]: [{ id: 501, name: "Recovery - Prevention Saves" }, { id: 502, name: "Collections - Early Stage" }],
  [SUPPORT]: [{ id: 601, name: "Inbound Care" }],
};
/** Each employee's current active roster team (ADR 0011 decision 6); absent = unrostered. */
const ROSTER_OF: Record<number, number> = { [ADMIN]: 501, 2001: 502, 2002: 501, 2003: 601 };
const rosterDepartment = (teamId: number) => Number(Object.entries(ROSTER_TEAMS).find(([, list]) => list.some((t) => t.id === teamId))?.[0]) || undefined;

const ROLES: PolicyManagementRoleDto[] = [
  { managementRoleId: 1, roleCode: "Management", roleLabel: "Management", templatePlaceholder: "{ManagementSignature}", displayOrder: 1 },
  { managementRoleId: 2, roleCode: "HR_MANAGER", roleLabel: "HR Manager", templatePlaceholder: "{HRManagerSignature}", displayOrder: 2 },
];

interface Row { departmentId: number; teamId?: number; employeeId?: number }
interface Signature { signature: string; by: number; at: string }
interface StoredDocument {
  id: number; name: string; rows: Row[]; roleIds: number[]; fileAvailable: boolean; createdAt: string;
  acks: Map<number, Signature>; management: Map<number, Signature>; copies: Map<number, Signature>;
}

const TINY_PNG = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAADAAAAAQCAIAAADfzGvmAAAAKklEQVR42mNYLG9KEpImEdwkETCMOmjUQaMOGnXQqINGHTTqoFEH0ddBAM6X0y5MCo2lAAAAAElFTkSuQmCC";
const signed = (by: number, at: string): Signature => ({ signature: TINY_PNG, by, at });

function doc(id: number, name: string, rows: Row[], extra: Partial<StoredDocument> = {}): StoredDocument {
  return {
    id, name, rows, roleIds: [], fileAvailable: true, createdAt: `2026-11-${String(10 + id).padStart(2, "0")}T09:00:00`,
    acks: new Map(), management: new Map(), copies: new Map(), ...extra,
  };
}

// 5: whole company, the Admin acknowledged; 4: migrated, no file yet (preview 409); 3: one Support employee;
// 2: roster team 502 (Juan), two signer roles (Management signed, HR Manager not), Juan acknowledged and his copy signed;
// 1: SFR3, Ana acknowledged. The DL (Support) manages 3, 4 and 5 only.
let documents: StoredDocument[] = [
  doc(5, "Information Security Awareness", [{ departmentId: SFR3 }, { departmentId: SUPPORT }], { acks: new Map([[ADMIN, signed(ADMIN, "2026-11-20T10:00:00")]]) }),
  doc(4, "Attendance Policy (2024)", [{ departmentId: SUPPORT }], { fileAvailable: false }),
  doc(3, "Remote Work Guidelines", [{ departmentId: SUPPORT, teamId: 601, employeeId: 2003 }]),
  doc(2, "Data Privacy Policy", [{ departmentId: SFR3, teamId: 502 }], {
    roleIds: [1, 2],
    acks: new Map([[2001, signed(2001, "2026-11-18T14:20:00")]]),
    management: new Map([[1, signed(ADMIN, "2026-11-13T08:00:00")]]),
    copies: new Map([[2001, signed(ADMIN, "2026-11-19T08:00:00")]]),
  }),
  doc(1, "Code of Conduct", [{ departmentId: SFR3 }], { acks: new Map([[2002, signed(2002, "2026-11-16T11:05:00")]]) }),
];
let nextId = 6;

const ok = <T,>(data?: T, message = "") => HttpResponse.json({ isSuccess: true, message, data });
const fail = (status: number, message: string, errors?: Record<string, string[]>) => HttpResponse.json({ isSuccess: false, message, errors }, { status });
const notFound = (id: unknown) => fail(404, `PolicyDocument with id ${String(id)} was not found.`);
const invalid = (errors: Record<string, string[]>) => fail(400, "One or more validation errors occurred.", errors);
const isHr = (request: Request) => MOCK_ROLE === "hr" || (mockUser.canPreview && request.headers.get(PREVIEW_HEADER) === "HR_PERSONNEL");
const find = (id: unknown) => documents.find((d) => d.id === Number(id));
const deptName = (id: number) => DEPARTMENTS.find((d) => d.id === id)?.name ?? `Department ${id}`;
const teamName = (id?: number) => Object.values(ROSTER_TEAMS).flat().find((t) => t.id === id)?.name;

/** R4 (ISS-010): employee row = the id; Business Unit row = roster membership only; department row = HRIS department. */
const required = (d: StoredDocument) =>
  PEOPLE.filter((p) => d.rows.some((r) => (r.employeeId ? r.employeeId === p.id : r.teamId ? ROSTER_OF[p.id] === r.teamId : p.departmentId === r.departmentId)));
const managed = (d: StoredDocument, who: Persona) => who.manage === "all" || (typeof who.manage === "number" && d.rows.some((r) => r.departmentId === who.manage));
/** Final fix wave (M2): a Department Lead reaches the employees of their own department only; the others, everyone. */
const inReach = (who: Persona, employeeId: number) => who.manage === "all" || (typeof who.manage === "number" && person(employeeId)?.departmentId === who.manage);
/** Final fix wave (M2): delete and management signatures need every row in a Department Lead's department. */
const wholly = (d: StoredDocument, who: Persona) => who.manage === "all" || d.rows.every((r) => r.departmentId === who.manage);
const COVERS_OTHERS = "This document also covers other departments. Ask an administrator.";
const mine = (d: StoredDocument, me: number) => required(d).some((p) => p.id === me) || d.acks.has(me);
const signers = (d: StoredDocument) => ROLES.filter((r) => (d.roleIds.length ? d.roleIds.includes(r.managementRoleId) : r.roleCode === "Management"));

/** R3: Department over Business Unit over Specific Employees, with the names at that level. */
function level(d: StoredDocument, who: Persona): { label: string; targets: string[] } {
  // An employee row may have no team (unrostered, ISS-010), so a department row is one with neither id.
  if (d.rows.some((r) => !r.teamId && !r.employeeId)) return { label: "Department", targets: [...new Set(d.rows.filter((r) => !r.teamId && !r.employeeId).map((r) => deptName(r.departmentId)))] };
  if (d.rows.some((r) => !r.employeeId)) return { label: "Business Unit", targets: [...new Set(d.rows.filter((r) => !r.employeeId).map((r) => teamName(r.teamId) ?? `Business Unit ${r.teamId}`))] };
  return { label: "Specific Employees", targets: d.rows.filter((r) => inReach(who, r.employeeId!)).map((r) => (person(r.employeeId!) ? nameOf(person(r.employeeId!)!) : `Employee ${r.employeeId}`)) };
}

function figures(d: StoredDocument, who: Persona) {
  const people = required(d).filter((p) => inReach(who, p.id));
  const acknowledged = people.filter((p) => d.acks.has(p.id)).length;
  return {
    required: people.length, acknowledged, pending: people.length - acknowledged,
    progress: people.length ? Math.round((acknowledged * 100) / people.length) : 0,
    managementSigned: signers(d).every((r) => d.management.has(r.managementRoleId)),
  };
}

const listItem = (d: StoredDocument, who: Persona): PolicyListItemDto => ({
  id: d.id, documentName: d.name, assignmentLevel: level(d, who).label, targets: level(d, who).targets, ...figures(d, who),
  fileAvailable: d.fileAvailable, createdAt: d.createdAt, canDelete: managed(d, who) && wholly(d, who),
});

const SORT: Record<string, (a: PolicyListItemDto, b: PolicyListItemDto) => number> = {
  Id: (a, b) => a.id - b.id,
  DocumentName: (a, b) => a.documentName.localeCompare(b.documentName),
  CreatedAt: (a, b) => a.createdAt.localeCompare(b.createdAt),
};

function table(body: PolicyTableRequest, who: Persona): DataTableResponse<PolicyListItemDto> {
  const scoped = documents.filter((d) => managed(d, who) && (!body.departmentId || d.rows.some((r) => r.departmentId === body.departmentId)));
  const needle = body.search?.trim().toLowerCase();
  const filtered = scoped.filter((d) => !needle || d.name.toLowerCase().includes(needle)).map((d) => listItem(d, who));
  const compare = SORT[body.sortColumn ?? ""] ?? SORT.Id;
  const sorted = [...filtered].sort((a, b) => compare(a, b) * (body.sortDirection === "desc" ? -1 : 1));
  const length = body.length > 0 ? Math.min(body.length, 500) : 10;
  return { draw: body.draw, recordsTotal: scoped.length, recordsFiltered: filtered.length, data: sorted.slice(body.start, body.start + length) };
}

function summary(d: StoredDocument, who: Persona, status: string, search: string): PolicySummaryDto {
  const people = required(d).filter((p) => inReach(who, p.id));
  const former = [...d.acks.keys()].filter((id) => inReach(who, id) && !people.some((p) => p.id === id)).map((id) => person(id)).filter((p) => p !== undefined);
  const employees: PolicyEmployeeStatusDto[] = [...people, ...former].map((p) => {
    const ack = d.acks.get(p.id);
    const copy = d.copies.get(p.id);
    return {
      employeeId: p.id, employeeName: nameOf(p), departmentName: deptName(p.departmentId), businessUnit: teamName(ROSTER_OF[p.id]),
      status: ack ? "Acknowledged" : "Pending", acknowledgedAt: ack?.at, isRequired: people.includes(p),
      copySigned: !!copy, copySignedBy: copy ? nameOf(person(copy.by) ?? PEOPLE[0]) : undefined, copySignedAt: copy?.at,
      canSignCopy: !!ack, canDownload: !!ack,
    };
  }).filter((e) => (status === "all" || e.status.toLowerCase() === status) && (!search || e.employeeName!.toLowerCase().includes(search.toLowerCase())))
    .sort((a, b) => a.employeeName!.localeCompare(b.employeeName!));
  const roles: PolicySignerDto[] = signers(d).map((r) => {
    const s = d.management.get(r.managementRoleId);
    return { managementRoleId: r.managementRoleId, roleLabel: r.roleLabel, signed: !!s, signerName: s ? nameOf(person(s.by) ?? PEOPLE[0]) : undefined, signedAt: s?.at, canSign: wholly(d, who) };
  });
  return {
    documentId: d.id, documentName: d.name, assignmentLevel: level(d, who).label, targets: level(d, who).targets, createdAt: d.createdAt,
    fileAvailable: d.fileAvailable, ...figures(d, who), canAddEmployees: true, canDelete: managed(d, who) && wholly(d, who), signers: roles, employees,
  };
}

const stampOf = (s: Signature | undefined): MockStamp | null =>
  s ? { signature: s.signature, caption: `${person(s.by) ? nameOf(person(s.by)!) : "Template Developer"} / ${s.at.replace("T", " ")}` } : null;

/** R7: the owner's copy (their acknowledgement, the copy signature in place of Management), else the document. */
function file(d: StoredDocument, owner: number | null, fileName: string) {
  const management = (owner !== null && d.copies.get(owner)) || d.management.get(1);
  const blob = buildPolicyDocx(d.name, stampOf(owner !== null ? d.acks.get(owner) : undefined), stampOf(management || undefined));
  return new HttpResponse(blob, {
    headers: {
      "Content-Type": "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
      "Content-Disposition": `attachment; filename="${fileName}"`, "X-Content-Type-Options": "nosniff", "Cache-Control": "no-store",
    },
  });
}

function signatureErrors(signature: unknown, key: string, message: string): Record<string, string[]> {
  const problem = typeof signature === "string" && signature ? signatureProblem(signature) : message;
  return problem ? { [key]: [problem] } : {};
}

const ids = (form: FormData, key: string) => form.getAll(key).map(Number).filter((n) => n > 0);

export const policyHandlers = [
  http.all(`${base}*`, ({ request }) => (isHr(request) ? fail(403, "You do not have permission to perform this action.") : undefined)),
  http.post(`${base}/table`, async ({ request }) => ok(table((await request.json()) as PolicyTableRequest, persona(request)))),
  http.get(`${base}/mine`, ({ request }) => {
    const { me } = persona(request);
    return ok<PolicyMineItemDto[]>(documents.filter((d) => mine(d, me)).map((d) => ({
      documentId: d.id, documentName: d.name, status: d.acks.has(me) ? "Acknowledged" : "Pending", acknowledgedAt: d.acks.get(me)?.at,
      createdAt: d.createdAt, fileAvailable: d.fileAvailable,
    })));
  }),
  http.get(`${base}/management-roles`, () => ok(ROLES)),
  http.get(`${base}/dropdowns/departments`, ({ request }) => {
    const { manage } = persona(request);
    return ok(typeof manage === "number" ? DEPARTMENTS.filter((d) => d.id === manage) : DEPARTMENTS);
  }),
  http.get(`${base}/dropdowns/business-units`, ({ request }) => {
    const { manage } = persona(request);
    const department = Number(new URL(request.url).searchParams.get("departmentId"));
    return ok(typeof manage === "number" && department !== manage ? [] : ROSTER_TEAMS[department] ?? []);
  }),
  // ISS-010: both ids are required ints on the server (400 without businessUnitId); the roster team's members in
  // reach, never the caller.
  http.get(`${base}/dropdowns/employees`, ({ request }) => {
    const who = persona(request);
    const params = new URL(request.url).searchParams;
    const missing = ["departmentId", "businessUnitId"].filter((key) => !(Number(params.get(key)) > 0));
    if (missing.length > 0) return invalid(Object.fromEntries(missing.map((key) => [key, [`The ${key} field is required.`]])));
    const department = Number(params.get("departmentId"));
    const team = Number(params.get("businessUnitId"));
    if (rosterDepartment(team) !== department) return ok<DropDownDto[]>([]);
    return ok<DropDownDto[]>(PEOPLE.filter((p) => p.id !== who.me && ROSTER_OF[p.id] === team && inReach(who, p.id)).map((p) => ({ id: p.id, name: nameOf(p) })));
  }),
  http.get(`${base}/:id/summary`, ({ request, params }) => {
    const d = find(params.id);
    const who = persona(request);
    if (!d || !managed(d, who)) return notFound(params.id);
    const query = new URL(request.url).searchParams;
    const status = (query.get("status") ?? "all").toLowerCase();
    if (!["all", "acknowledged", "pending"].includes(status)) return invalid({ Status: ["Status must be all, acknowledged or pending."] });
    return ok(summary(d, who, status, query.get("search") ?? ""));
  }),
  http.get(`${base}/:id/preview`, ({ request, params }) => {
    const d = find(params.id);
    const who = persona(request);
    if (!d || !(managed(d, who) || mine(d, who.me))) return notFound(params.id);
    if (!d.fileAvailable) return fail(409, "This document's file is not available yet (migrated).");
    return file(d, mine(d, who.me) ? who.me : null, `${d.name}.docx`);
  }),
  http.get(`${base}/:id/download`, ({ request, params }) => {
    const d = find(params.id);
    const who = persona(request);
    const owner = Number(new URL(request.url).searchParams.get("employeeId")) || who.me;
    if (!d) return notFound(params.id);
    const own = owner === who.me && mine(d, who.me);
    if (!own && !managed(d, who)) return notFound(params.id);
    if (!own && !inReach(who, owner)) return fail(404, `Employee with id ${owner} was not found.`);
    if (!d.fileAvailable) return fail(409, "This document's file is not available yet (migrated).");
    if (!own && !d.acks.has(owner)) return fail(409, "This employee has not acknowledged the document.");
    const p = person(owner);
    return file(d, owner, p ? `${d.name}_${p.first}_${p.last}.docx` : `${d.name}.docx`);
  }),
  http.get(`${base}/:id`, ({ request, params }) => {
    const d = find(params.id);
    const who = persona(request);
    if (!d || !(managed(d, who) || mine(d, who.me))) return notFound(params.id);
    const assigned = required(d).some((p) => p.id === who.me);
    return ok<PolicyDocumentHeaderDto>({
      documentId: d.id, documentName: d.name, acknowledgedAt: d.acks.get(who.me)?.at, isAssigned: assigned,
      canAcknowledge: assigned && !d.acks.has(who.me) && d.fileAvailable, fileAvailable: d.fileAvailable,
    });
  }),
  http.post(base, async ({ request }) => {
    const who = persona(request);
    const form = await request.formData();
    const name = String(form.get("DocumentName") ?? "").trim();
    const [departments, units, employees, roleIds] = [ids(form, "DepartmentIds"), ids(form, "BusinessUnitIds"), ids(form, "EmployeeIds"), ids(form, "ManagementRoleIds")];
    const errors: Record<string, string[]> = {};
    if (!name) errors.DocumentName = ["Document name is required."];
    else if (name.length > 550) errors.DocumentName = ["Document name must be 550 characters or fewer."];
    if ([departments, units, employees].filter((l) => l.length > 0).length !== 1) errors.AssignmentLevel = ["Choose exactly one assignment level: departments, business units or specific employees."];
    const upload = form.get("file");
    if (!(upload instanceof File)) errors.File = ["Upload the policy document (.docx)."];
    else if (!upload.name.toLowerCase().endsWith(".docx")) errors.File = [`“${upload.name}” is not an accepted file type. Use DOCX.`];
    // ISS-010: Business Unit targets are roster team ids; an HRIS team id (191, 71, …) is refused.
    if (units.some((id) => rosterDepartment(id) === undefined)) errors.BusinessUnitIds = ["One or more business units are not available. Choose them from the list."];
    if (roleIds.some((id) => !ROLES.some((r) => r.managementRoleId === id))) errors.ManagementRoleIds = ["One or more signer roles are not available. Choose them from the list."];
    // R2: a Department Lead publishes only into their own department.
    if (typeof who.manage === "number") {
      if (departments.some((id) => id !== who.manage)) errors.DepartmentIds = ["You can publish only to your own department."];
      if (units.some((id) => rosterDepartment(id) !== who.manage)) errors.BusinessUnitIds = ["You can publish only to business units of your own department."];
      if (employees.some((id) => person(id)?.departmentId !== who.manage)) errors.EmployeeIds = ["You can publish only to employees of your own department."];
    }
    if (Object.keys(errors).length > 0) return invalid(errors);
    if (who.manage === "none") return fail(409, "Your access does not allow publishing policy documents.");
    const rows: Row[] = departments.length
      ? departments.map((departmentId) => ({ departmentId }))
      : units.length
        ? units.map((teamId) => ({ departmentId: rosterDepartment(teamId)!, teamId }))
        : employees.map((id) => ({ departmentId: person(id)!.departmentId, teamId: ROSTER_OF[id], employeeId: id }));
    const created = { ...doc(nextId++, name, rows, { roleIds }), createdAt: manilaNow() };
    documents = [created, ...documents];
    return ok(listItem(created, who), "Document submitted successfully!");
  }),
  http.post(`${base}/:id/employees`, async ({ request, params }) => {
    const d = find(params.id);
    const who = persona(request);
    if (!d || !managed(d, who)) return notFound(params.id);
    const body = (await request.json()) as { employeeIds?: number[] };
    const list = [...new Set(body.employeeIds ?? [])];
    if (list.length === 0) return invalid({ EmployeeIds: ["Select at least one employee."] });
    const added: number[] = [];
    const skipped: { employeeId: number; reason: string }[] = [];
    for (const id of list) {
      const p = person(id);
      if (!p) skipped.push({ employeeId: id, reason: "not_found" });
      else if (d.acks.has(id)) skipped.push({ employeeId: id, reason: "already_acknowledged" });
      else if (required(d).includes(p)) skipped.push({ employeeId: id, reason: "already_assigned" });
      else if (typeof who.manage === "number" && p.departmentId !== who.manage) skipped.push({ employeeId: id, reason: "outside_department" });
      else {
        d.rows.push({ departmentId: p.departmentId, teamId: ROSTER_OF[id], employeeId: id });
        added.push(id);
      }
    }
    return ok({ added, skipped }, added.length ? `${added.length} employee(s) added successfully.` : "No new employees were added.");
  }),
  http.post(`${base}/:id/management-signatures`, async ({ request, params }) => {
    const d = find(params.id);
    const who = persona(request);
    if (!d || !managed(d, who)) return notFound(params.id);
    const body = (await request.json()) as { managementRoleId?: number; signature?: string };
    const errors = signatureErrors(body.signature, "Signature", "A valid signature is required.");
    if (!signers(d).some((r) => r.managementRoleId === body.managementRoleId)) errors.ManagementRoleId = ["This role does not sign this document."];
    if (Object.keys(errors).length > 0) return invalid(errors);
    if (!wholly(d, who)) return fail(409, COVERS_OTHERS);
    d.management.set(body.managementRoleId!, { signature: body.signature!, by: who.me, at: manilaNow() });
    return ok(undefined, "Management signature submitted successfully!");
  }),
  http.post(`${base}/:id/employees/:employeeId/copy-signature`, async ({ request, params }) => {
    const d = find(params.id);
    const who = persona(request);
    if (!d || !managed(d, who)) return notFound(params.id);
    const body = (await request.json()) as { signature?: string };
    const errors = signatureErrors(body.signature, "Signature", "A valid signature is required.");
    if (Object.keys(errors).length > 0) return invalid(errors);
    const employeeId = Number(params.employeeId);
    if (!inReach(who, employeeId)) return fail(404, `Employee with id ${employeeId} was not found.`);
    if (!d.acks.has(employeeId)) return fail(409, "This employee has not acknowledged the document yet.");
    d.copies.set(employeeId, { signature: body.signature!, by: who.me, at: manilaNow() });
    return ok(undefined, "Signature submitted successfully!");
  }),
  http.post(`${base}/:id/acknowledge`, async ({ request, params }) => {
    const d = find(params.id);
    const who = persona(request);
    if (!d || !(managed(d, who) || mine(d, who.me))) return notFound(params.id);
    const body = (await request.json()) as { signature?: string };
    const errors = signatureErrors(body.signature, "Signature", "Employee signature is required.");
    if (Object.keys(errors).length > 0) return invalid(errors);
    if (d.acks.has(who.me)) return fail(409, "You have already acknowledged this document.");
    if (!required(d).some((p) => p.id === who.me)) return fail(409, "This document is not assigned to you.");
    if (!d.fileAvailable) return fail(409, "This document's file is not available yet (migrated).");
    d.acks.set(who.me, { signature: body.signature!, by: who.me, at: manilaNow() });
    return ok(undefined, "Document acknowledged successfully!");
  }),
  http.delete(`${base}/:id`, ({ request, params }) => {
    const d = find(params.id);
    const who = persona(request);
    if (!d || !managed(d, who)) return notFound(params.id);
    if (!wholly(d, who)) return fail(409, COVERS_OTHERS);
    documents = documents.filter((x) => x.id !== d.id);
    return ok(undefined, "Policy document removed successfully!");
  }),
];
