import { createCrudApi } from "@shared/api/crudFactory";
import { request, requestBlob, requestVoid } from "@shared/api/httpClient";
import type { DataTableResponse, DropDownDto } from "@shared/types/api.types";
import { toCreateFormData } from "@features/policies/lib/formData";
import type {
  AddPolicyEmployeesResultDto,
  CreatePolicyInput,
  PolicyDocumentHeaderDto,
  PolicyListItemDto,
  PolicyManagementRoleDto,
  PolicyMineItemDto,
  PolicySummaryDto,
  PolicySummaryRequest,
  PolicyTableRequest,
  SignPolicyRequest,
} from "@features/policies/types";

const base = "/api/policies";

/**
 * `PoliciesController` (`api/policies`). The factory covers `getById` (GET /{id}, the employee page header) and
 * `remove` (DELETE /{id}, soft); its create/update payloads are `never`, so the query factory's JSON `useCreate` /
 * `useUpdate` cannot be called. Publishing is the multipart `create` below (the .docx travels with it; it answers
 * the new table row). There is no update. The factory's `getAll`, `getDropDown` and `getTable` are NOT endpoints:
 * use `getPolicyTable`.
 */
export const policiesCrud = createCrudApi<PolicyDocumentHeaderDto, never, never>("policies");

export const policiesApi = {
  ...policiesCrud,

  /** POST / (multipart): name, exactly one target level, optional signer roles, and the .docx in `file`. */
  create: (input: CreatePolicyInput) =>
    request<PolicyListItemDto>({ url: base, method: "POST", data: toCreateFormData(input) }),

  /** POST /table: the dashboard (cards and table), documents in the caller's manage reach only (ruling R10). */
  getPolicyTable: (body: PolicyTableRequest) =>
    request<DataTableResponse<PolicyListItemDto>>({ url: `${base}/table`, method: "POST", data: body }),

  /** GET /{id}/summary?status=&search=: signers and each employee's status (manage reach). */
  getSummary: (id: number, params: PolicySummaryRequest) =>
    request<PolicySummaryDto>({ url: `${base}/${id}/summary`, method: "GET", params }),

  /** GET /mine: live documents assigned to me (or acknowledged by me), newest first. */
  getMine: () => request<PolicyMineItemDto[]>({ url: `${base}/mine`, method: "GET" }),

  /** GET /management-roles (policy.create): the upload dialog's signer picker. */
  getManagementRoles: () => request<PolicyManagementRoleDto[]>({ url: `${base}/management-roles`, method: "GET" }),

  /** POST /{id}/employees: answers `added` and `skipped` with reasons (ruling R9). */
  addEmployees: (id: number, employeeIds: readonly number[]) =>
    request<AddPolicyEmployeesResultDto>({ url: `${base}/${id}/employees`, method: "POST", data: { employeeIds } }),

  /** POST /{id}/management-signatures: Sign / Re-sign as one required role (ruling R6). */
  signManagement: (id: number, body: SignPolicyRequest) =>
    requestVoid({ url: `${base}/${id}/management-signatures`, method: "POST", data: body }),

  /** POST /{id}/employees/{employeeId}/copy-signature: Sign Copy / Re-sign Copy of an acknowledged copy. */
  signCopy: (id: number, employeeId: number, signature: string) =>
    requestVoid({ url: `${base}/${id}/employees/${employeeId}/copy-signature`, method: "POST", data: { signature } }),

  /** POST /{id}/acknowledge: acknowledge and sign, once (BR-POL-005). */
  acknowledge: (id: number, signature: string) =>
    requestVoid({ url: `${base}/${id}/acknowledge`, method: "POST", data: { signature } }),

  /**
   * GET /{id}/preview: the stamped .docx as a Blob through the authenticated client (never a URL with a token):
   * my own copy when the document is mine, else (a manager) the document with management signatures.
   */
  preview: (id: number) => requestBlob({ url: `${base}/${id}/preview`, method: "GET" }),

  /** GET /{id}/download?employeeId=: an acknowledged employee's copy (manager), or my own (no id). */
  download: (id: number, employeeId?: number) =>
    requestBlob({ url: `${base}/${id}/download`, method: "GET", params: employeeId ? { employeeId } : undefined }),

  /** GET /dropdowns/departments: the Team Roster departments in the caller's reach (ISS-010, ADR 0011 decision 1). */
  getDepartments: () => request<DropDownDto[]>({ url: `${base}/dropdowns/departments`, method: "GET" }),

  /**
   * GET /dropdowns/business-units?departmentId=: the active roster teams of that department in reach (ADR 0011
   * decision 2). These ids are roster team ids, and they are what the Business Unit level sends on create.
   */
  getBusinessUnits: (departmentId: number) =>
    request<DropDownDto[]>({ url: `${base}/dropdowns/business-units`, method: "GET", params: { departmentId } }),

  /**
   * GET /dropdowns/employees?departmentId=&businessUnitId=: BOTH required (400 without `businessUnitId`); the
   * members of that roster team in reach, never the caller (ADR 0011 decision 3).
   */
  getEmployees: (departmentId: number, businessUnitId: number) =>
    request<DropDownDto[]>({ url: `${base}/dropdowns/employees`, method: "GET", params: { departmentId, businessUnitId } }),
};
