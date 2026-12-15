/**
 * Upload rules per file purpose, mirrored from the server so the dropzone can say up front
 * what it accepts. MUST MATCH `src/CAS.CoreTrack.Application/Common/Files/FilePurposes.cs`
 * (`Extensions` and `DefaultMaxBytes`). These checks are UX only: the server re-checks the
 * extension, the size (its limit can be lowered in configuration) and the file's magic bytes.
 * Pure: no DOM beyond reading `File.name` / `File.size`.
 */

const MB = 1024 * 1024;

export interface FilePurposeRule {
  /** Lower-case extensions without the dot. */
  extensions: readonly string[];
  /** Server default limit in bytes. */
  maxBytes: number;
}

export const FILE_PURPOSES = {
  CoachingAttachment: { extensions: ["pdf"], maxBytes: 10 * MB },
  /** .docx only (Plan 06 R7): a binary .doc cannot be stamped. */
  PolicyDocument: { extensions: ["docx"], maxBytes: 10 * MB },
  /** Allowed types are data (fmg.AllowedFileTypes, Plan 06): pass them to FileDropzone's `accept`. */
  FileManager: { extensions: [], maxBytes: 10 * MB },
  Sfr3Import: { extensions: ["xlsx"], maxBytes: 20 * MB },
  /** No svg: an uploaded svg served back is stored XSS. */
  AnnouncementAsset: { extensions: ["png", "jpg", "jpeg", "gif", "webp"], maxBytes: 5 * MB },
} as const satisfies Record<string, FilePurposeRule>;

export type FilePurpose = keyof typeof FILE_PURPOSES;

/**
 * The text after the last dot of the last path segment, lower case, as the server's
 * `LocalFileStore.LastExtension` reads it: "" when there is none or it is not 1–5 letters/digits.
 *
 * @example
 * fileExtension("Report.Final.PDF") // → "pdf"
 * fileExtension(".pdf")             // → "pdf"
 * fileExtension("README")           // → ""
 * fileExtension("x.pdf.")           // → ""
 * fileExtension("x.pdf:evil")       // → ""
 */
export function fileExtension(name: string): string {
  const base = name.slice(Math.max(name.lastIndexOf("/"), name.lastIndexOf("\\")) + 1);
  const dot = base.lastIndexOf(".");
  if (dot < 0) return "";
  const extension = base.slice(dot + 1).toLowerCase();
  return /^[a-z0-9]{1,5}$/.test(extension) ? extension : "";
}

/**
 * Human size, binary units as the server counts them.
 *
 * @example
 * formatBytes(10 * 1024 * 1024) // → "10 MB"
 * formatBytes(1536)             // → "1.5 KB"
 * formatBytes(200)              // → "200 bytes"
 */
export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} bytes`;
  const units = ["KB", "MB", "GB"];
  let value = bytes / 1024;
  let unit = 0;
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit += 1;
  }
  return `${Number.isInteger(value) ? value : value.toFixed(1)} ${units[unit]}`;
}

/**
 * Extensions as the text users see.
 *
 * @example
 * describeExtensions(["docx", "doc"]) // → "DOCX, DOC"
 */
export function describeExtensions(extensions: readonly string[]): string {
  return extensions.map((extension) => extension.toUpperCase()).join(", ");
}

/**
 * The `<input accept>` value.
 *
 * @example
 * acceptAttribute(["pdf", "docx"]) // → ".pdf,.docx"
 */
export function acceptAttribute(extensions: readonly string[]): string {
  return extensions.map((extension) => `.${extension}`).join(",");
}

/**
 * Why `file` cannot be uploaded under `rule`, or null when it passes.
 *
 * @example
 * fileProblem({ name: "notes.docx", size: 10 }, FILE_PURPOSES.CoachingAttachment)
 * // → "“notes.docx” is not an accepted file type. Use PDF."
 * fileProblem({ name: "big.pdf", size: 11 * 1024 * 1024 }, FILE_PURPOSES.CoachingAttachment)
 * // → "“big.pdf” is larger than 10 MB."
 * fileProblem({ name: "ok.pdf", size: 2048 }, FILE_PURPOSES.CoachingAttachment) // → null
 */
export function fileProblem(file: Pick<File, "name" | "size">, rule: FilePurposeRule): string | null {
  if (rule.extensions.length === 0) return "No file types are allowed here yet.";
  if (!rule.extensions.includes(fileExtension(file.name))) {
    return `“${file.name}” is not an accepted file type. Use ${describeExtensions(rule.extensions)}.`;
  }
  if (file.size === 0) return `“${file.name}” is empty.`;
  if (file.size > rule.maxBytes) return `“${file.name}” is larger than ${formatBytes(rule.maxBytes)}.`;
  return null;
}
