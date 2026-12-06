import { apiClient } from "../../../services/http";
import {
  ApiError,
  type ProblemDetails,
  type ValidationProblemDetails,
} from "../../../shared/types/api";

export interface DownloadedCsvFile {
  blob: Blob;
  fileName: string;
}

function parseContentDispositionFileName(
  headerValue: unknown,
  fallback: string,
): string {
  if (typeof headerValue !== "string" || !headerValue.trim()) {
    return fallback;
  }

  const utf8Match = /filename\*=UTF-8''([^;\r\n]+)/i.exec(headerValue);
  if (utf8Match?.[1]) {
    try {
      const decoded = decodeURIComponent(
        utf8Match[1].trim().replace(/^"|"$/g, ""),
      );
      const sanitized = decoded.replace(/[\\/:*?"<>|]/g, "_").trim();
      if (sanitized) return sanitized;
    } catch {
      // Ignore malformed UTF-8 filename header
    }
  }

  const plainMatch = /filename="?([^";\r\n]+)"?/i.exec(headerValue);
  if (plainMatch?.[1]) {
    const sanitized = plainMatch[1].trim().replace(/[\\/:*?"<>|]/g, "_");
    if (sanitized) return sanitized;
  }

  return fallback;
}

async function parseBlobError(
  blob: Blob,
  status: number | null,
  fallbackMessage: string,
): Promise<ApiError> {
  try {
    const text = await blob.text();
    const parsed = JSON.parse(text) as ProblemDetails &
      ValidationProblemDetails & { message?: string };
    const message =
      parsed.detail || parsed.message || parsed.title || fallbackMessage;
    return new ApiError({
      message,
      status,
      errorCode: parsed.errorCode,
      title: parsed.title,
      detail: parsed.detail,
      fieldErrors: parsed.errors ?? {},
      traceId: parsed.traceId,
    });
  } catch {
    return new ApiError({
      message: fallbackMessage,
      status,
    });
  }
}

export async function downloadAuthenticatedCsv(
  url: string,
  fallbackFileName: string,
  params?: Record<string, string | number>,
  fallbackErrorMessage = "Could not download the CSV file.",
): Promise<DownloadedCsvFile> {
  const response = await apiClient.get<Blob>(url, {
    params,
    responseType: "blob",
  });

  const contentType =
    (response.headers["content-type"] as string | undefined) ||
    response.data.type ||
    "text/csv";

  if (contentType.includes("json") || contentType.includes("problem")) {
    throw await parseBlobError(
      response.data,
      response.status,
      fallbackErrorMessage,
    );
  }

  const fileName = parseContentDispositionFileName(
    response.headers["content-disposition"],
    fallbackFileName,
  );

  return {
    blob: response.data,
    fileName,
  };
}

export function triggerCsvBrowserDownload(file: DownloadedCsvFile): void {
  const objectUrl = URL.createObjectURL(file.blob);
  const anchor = document.createElement("a");
  anchor.href = objectUrl;
  anchor.download = file.fileName;
  anchor.rel = "noopener";
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
}
