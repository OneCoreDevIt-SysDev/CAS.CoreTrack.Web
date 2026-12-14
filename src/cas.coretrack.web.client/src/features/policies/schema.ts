/**
 * The Upload Document form, mirroring `CreatePolicyRequestValidator` (PolicyValidators.cs) with its messages
 * verbatim where the server has one. UX only: the server validates every request again (and the lookups, the DL's
 * own-department rule and the file content), and its 400 keys map back onto these fields by name
 * (`DocumentName`, `AssignmentLevel`, `DepartmentIds`, `BusinessUnitIds`, `EmployeeIds`, `ManagementRoleIds`, `File`).
 */
import * as yup from "yup";
import type { CreatePolicyInput } from "@features/policies/types";

/** pol.Documents.DocumentName NVARCHAR(550) (PolicyRules.MaxDocumentNameLength). */
export const MAX_DOCUMENT_NAME = 550;

/** The old dialog's radio values and labels (OP§1). */
export type AssignmentLevel = "department" | "business_unit" | "employee";
export const ASSIGNMENT_LEVELS: readonly { value: AssignmentLevel; label: string }[] = [
  { value: "department", label: "Department Only" },
  { value: "business_unit", label: "Business Unit" },
  { value: "employee", label: "Specific Employees" },
];

export const POLICY_MESSAGES = {
  documentNameRequired: "Document name is required.",
  documentNameTooLong: "Document name must be 550 characters or fewer.",
  fileRequired: "Upload the policy document (.docx).",
  // Client-only: the server's text for a missing level is the general ChooseOneLevel, keyed AssignmentLevel.
  departmentsRequired: "Select at least one department.",
  businessUnitsRequired: "Select at least one business unit.",
  employeesRequired: "Select at least one employee.",
} as const;

const ids = yup.array(yup.number().required()).required();

export const uploadPolicySchema = yup.object({
  documentName: yup.string().trim()
    .required(POLICY_MESSAGES.documentNameRequired)
    .max(MAX_DOCUMENT_NAME, POLICY_MESSAGES.documentNameTooLong),
  assignmentLevel: yup.mixed<AssignmentLevel>().oneOf(["department", "business_unit", "employee"]).required(),
  // Department Only and Business Unit start from ticked departments (the level itself, or what its teams load
  // from). Specific Employees picks from the Team Roster picker, whose department is a browse filter (ISS-010).
  departmentIds: ids.when("assignmentLevel", {
    is: (value: AssignmentLevel) => value !== "employee",
    then: (schema) => schema.min(1, POLICY_MESSAGES.departmentsRequired),
  }),
  businessUnitIds: ids.when("assignmentLevel", {
    is: "business_unit",
    then: (schema) => schema.min(1, POLICY_MESSAGES.businessUnitsRequired),
  }),
  employeeIds: ids.when("assignmentLevel", {
    is: "employee",
    then: (schema) => schema.min(1, POLICY_MESSAGES.employeesRequired),
  }),
  managementRoleIds: ids,
  file: yup.mixed<File>().nullable().test("file", POLICY_MESSAGES.fileRequired, (value) => value instanceof File),
});

export type UploadPolicyValues = yup.InferType<typeof uploadPolicySchema>;

export const uploadPolicyDefaults: UploadPolicyValues = {
  documentName: "",
  assignmentLevel: "department",
  departmentIds: [],
  businessUnitIds: [],
  employeeIds: [],
  managementRoleIds: [],
  file: null,
};

/**
 * The request: exactly ONE non-empty target list, the chosen level's (BR-POL-002); the other lists of the cascade
 * are filters only and are never sent.
 *
 * @example
 * toCreateInput({ ...uploadPolicyDefaults, documentName: " Code ", assignmentLevel: "business_unit",
 *   departmentIds: [19], businessUnitIds: [501], file })
 * // → { documentName: "Code", businessUnitIds: [501], managementRoleIds: [], file }
 */
export function toCreateInput(values: UploadPolicyValues): CreatePolicyInput {
  const level = values.assignmentLevel;
  return {
    documentName: values.documentName.trim(),
    ...(level === "department" ? { departmentIds: values.departmentIds } : {}),
    ...(level === "business_unit" ? { businessUnitIds: values.businessUnitIds } : {}),
    ...(level === "employee" ? { employeeIds: values.employeeIds } : {}),
    managementRoleIds: values.managementRoleIds,
    file: values.file as File,
  };
}
