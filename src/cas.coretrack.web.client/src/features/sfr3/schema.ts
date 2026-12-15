import * as yup from "yup";
import { FILE_PURPOSES, fileExtension, formatBytes } from "@shared/coretrack/lib/filePurposes";

/**
 * Immediate feedback that mirrors the server's checks; the server checks everything again. The upload's 400 comes back
 * keyed `File` (Sfr3ImportService: no file, not .xlsx, too large, unreadable, missing columns, no rows) and the link's
 * keyed `EmployeeId` / `Type` (LinkSfr3RowRequest validator), so `applyServerErrors` lands them on these fields.
 */

export const SFR3_MESSAGES = {
  fileRequired: "Choose the .xlsx file to import.",
  fileType: "Only .xlsx files can be imported.",
  fileSize: `The file is larger than ${formatBytes(FILE_PURPOSES.Sfr3Import.maxBytes)}.`,
  employeeRequired: "Choose the employee to link this row to.",
} as const;

export const sfr3UploadSchema = yup.object({
  file: yup
    .mixed<File>()
    .nullable()
    .test("required", SFR3_MESSAGES.fileRequired, (value) => value instanceof File)
    // Ruling R5: the import reads .xlsx only (the shared Sfr3Import purpose still lists csv for file storage).
    .test("type", SFR3_MESSAGES.fileType, (value) => !(value instanceof File) || fileExtension(value.name) === "xlsx")
    .test("size", SFR3_MESSAGES.fileSize, (value) => !(value instanceof File) || value.size <= FILE_PURPOSES.Sfr3Import.maxBytes),
});

export type Sfr3UploadValues = yup.InferType<typeof sfr3UploadSchema>;

export const sfr3UploadDefaults: Sfr3UploadValues = { file: null };

/** BR-SFR3-004: the employee the row is linked to; the type comes from the row itself. */
export const sfr3LinkSchema = yup.object({
  employeeId: yup.number().defined().min(1, SFR3_MESSAGES.employeeRequired),
});

export type Sfr3LinkValues = yup.InferType<typeof sfr3LinkSchema>;

export const sfr3LinkDefaults: Sfr3LinkValues = { employeeId: 0 };
