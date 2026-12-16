import axios, { AxiosError, type AxiosRequestConfig } from "axios";
import { API_BASE_URL, IDENTITY_URL } from "@shared/config/api.config";
import { clearToken, getToken } from "@shared/lib/storage";
import { PREVIEW_HEADER, forgetPreview, readPreview } from "@shared/coretrack/lib/preview";
import type { ApiResponse } from "@shared/types/api.types";

/** Every failed call surfaces as this, so callers never branch on axios internals. */
export class ApiError extends Error {
  readonly status: number;
  readonly errors?: Record<string, string[]>;

  constructor(
    message: string,
    status: number,
    errors?: Record<string, string[]>,
  ) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.errors = errors;
  }

  /** True when the server returned a field-keyed validation envelope (400). */
  get isValidation(): boolean {
    return this.status === 400 && this.errors !== undefined;
  }
}

const httpClient = axios.create({
  baseURL: API_BASE_URL,
  timeout: 30_000,
  headers: { "Content-Type": "application/json" },
});

httpClient.interceptors.request.use((config) => {
  const token = getToken();
  if (token) config.headers.Authorization = `Bearer ${token}`;
  // Every call to this API carries the Admin preview while one is on, so lists, menus and
  // verify_token all answer as the previewed role. Only this API is called through this
  // client (sign-in goes to the identity server through its own fetch), so the header never
  // leaves it. The server honours it for Admins only.
  const preview = readPreview();
  if (preview) config.headers[PREVIEW_HEADER] = preview;
  // Let the browser set the multipart boundary itself.
  if (config.data instanceof FormData) delete config.headers["Content-Type"];
  return config;
});

/** A failed `responseType: "blob"` call carries its JSON envelope as a Blob; read it back. */
async function envelopeOf(data: unknown): Promise<ApiResponse | undefined> {
  if (!(data instanceof Blob)) return data as ApiResponse | undefined;
  try {
    return JSON.parse(await data.text()) as ApiResponse;
  } catch {
    return undefined;
  }
}

httpClient.interceptors.response.use(
  (response) => response,
  async (error: AxiosError<ApiResponse | Blob>) => {
    if (error.response) {
      const body = await envelopeOf(error.response.data);
      if (error.response.status === 401) {
        clearToken();
        // The next sign-in may be someone else; never carry a preview across it.
        forgetPreview();
        if (IDENTITY_URL) window.location.href = IDENTITY_URL;
      }
      return Promise.reject(
        new ApiError(body?.message || "Request failed", error.response.status, body?.errors),
      );
    }
    return Promise.reject(
      new ApiError(error.request ? "No response from server" : error.message, 0),
    );
  },
);

/**
 * The single place the ApiResponse envelope is opened. Callers receive `T`,
 * never `{ isSuccess, message, data }` — so no component reaches into res.data.data.
 */
export async function request<T>(config: AxiosRequestConfig): Promise<T> {
  const response = await httpClient.request<ApiResponse<T>>(config);
  // A success envelope with no `data` would otherwise be cast to T and handed to the
  // caller as `undefined` — the one place `strict` is defeated in the whole spine, and
  // a crash somewhere far from its cause. Every endpoint routed through `request<T>`
  // promises a payload; one that legitimately has none belongs in `requestVoid`.
  if (response.data.data === undefined) {
    throw new ApiError(
      response.data.message || "The server returned a success response with no data.",
      response.status,
    );
  }
  return response.data.data;
}

/** For endpoints that return ApiResponse with no payload (DELETE). */
export async function requestVoid(config: AxiosRequestConfig): Promise<void> {
  await httpClient.request<ApiResponse>(config);
}

/**
 * For a payload-less endpoint whose success message must reach the user: a 200 that carries a follow-up warning in
 * the envelope's message (e.g. "The e-mail could not be sent; use Resend to try again."). Resolves to that message
 * ("" when the server sent none); failures are the same `ApiError` as `request`.
 */
export async function requestMessage(config: AxiosRequestConfig): Promise<string> {
  const response = await httpClient.request<ApiResponse>(config);
  return response.data.message ?? "";
}

/** A file the server returned as bytes (no envelope), with the name it suggested. */
export interface FileDownload {
  blob: Blob;
  /** From Content-Disposition, or null when the header is absent or unreadable. */
  fileName: string | null;
}

/**
 * Reads a `Content-Disposition` file name; `filename*` (RFC 5987) wins over `filename`.
 *
 * @example
 * fileNameFromDisposition('attachment; filename="Cruz Juan - Scorecard.pdf"') // → "Cruz Juan - Scorecard.pdf"
 * fileNameFromDisposition("attachment; filename*=UTF-8''Pe%C3%B1a%20Ana.pdf")  // → "Peña Ana.pdf"
 * fileNameFromDisposition(undefined)                                          // → null
 */
export function fileNameFromDisposition(header: string | null | undefined): string | null {
  if (!header) return null;
  const encoded = /filename\*\s*=\s*(?:UTF-8|utf-8)''([^;]+)/.exec(header)?.[1];
  if (encoded) {
    try {
      return decodeURIComponent(encoded.trim());
    } catch {
      // fall through to the plain name
    }
  }
  return /filename\s*=\s*"?([^";]+)"?/i.exec(header)?.[1]?.trim() || null;
}

/**
 * For endpoints that return a file instead of the envelope (e.g. a PDF). Goes through this client,
 * so the token and the Admin preview header are sent and failures are the same `ApiError`; never
 * build a download URL with a token in it.
 */
export async function requestBlob(config: AxiosRequestConfig): Promise<FileDownload> {
  const response = await httpClient.request<Blob>({ ...config, responseType: "blob" });
  const disposition = response.headers["content-disposition"] as string | undefined;
  return { blob: response.data, fileName: fileNameFromDisposition(disposition) };
}

export default httpClient;
