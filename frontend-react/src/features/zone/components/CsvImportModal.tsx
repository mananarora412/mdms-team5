import { useRef, useState, type ChangeEvent } from "react";
import {
  AlertCircle,
  CheckCircle2,
  Download,
  FileSpreadsheet,
  Loader2,
  Upload,
} from "lucide-react";
import {
  Button,
  Modal,
  StatusBadge,
  toast,
} from "../../../shared/components";
import {
  confirmCustomerImport,
  downloadCustomerImportTemplate,
  previewCustomerImportCsv,
} from "../services/zoneUserService";
import {
  confirmMeterImport,
  downloadMeterImportTemplate,
  previewMeterImportCsv,
} from "../services/zoneMeterService";
import type { CustomerImportPreviewResponse } from "../types/user";
import type { MeterImportPreviewResponse } from "../types/meter";
import { getApiErrorMessage } from "../utils/apiErrorHelpers";

const MAX_CSV_BYTES = 2 * 1024 * 1024;

export interface CsvImportModalProps {
  kind: "customers" | "meters";
  open: boolean;
  onOpenChange: (open: boolean) => void;
  zoneName?: string;
  onImported: () => void;
}

export function CsvImportModal({
  kind,
  open,
  onOpenChange,
  zoneName,
  onImported,
}: CsvImportModalProps) {
  const title =
    kind === "customers" ? "Import Customers via CSV" : "Import Meters via CSV";
  const description =
    kind === "customers"
      ? `Validate and import consumer accounts into ${zoneName ? `${zoneName} Zone` : "your assigned zone"}.`
      : `Validate and register smart meters into ${zoneName ? `${zoneName} Zone` : "your assigned zone"}.`;

  return (
    <Modal
      open={open}
      onOpenChange={onOpenChange}
      title={title}
      description={description}
      size="lg"
    >
      {open && (
        <CsvImportContent
          key={`${kind}-${open ? "open" : "closed"}`}
          kind={kind}
          onClose={() => onOpenChange(false)}
          onImported={onImported}
        />
      )}
    </Modal>
  );
}

interface CsvImportContentProps {
  kind: "customers" | "meters";
  onClose: () => void;
  onImported: () => void;
}

function CsvImportContent({
  kind,
  onClose,
  onImported,
}: CsvImportContentProps) {
  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [downloadingTemplate, setDownloadingTemplate] = useState(false);
  const [previewing, setPreviewing] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [customerPreview, setCustomerPreview] =
    useState<CustomerImportPreviewResponse | null>(null);
  const [meterPreview, setMeterPreview] =
    useState<MeterImportPreviewResponse | null>(null);

  const preview = kind === "customers" ? customerPreview : meterPreview;
  const busy = previewing || confirming;

  const handleDownloadTemplate = async () => {
    setDownloadingTemplate(true);
    setError(null);
    try {
      if (kind === "customers") {
        await downloadCustomerImportTemplate();
        toast.success("Downloaded customer-import-template.csv.");
      } else {
        await downloadMeterImportTemplate();
        toast.success("Downloaded meter-import-template.csv.");
      }
    } catch (err: unknown) {
      setError(getApiErrorMessage(err, "Unable to download CSV template."));
    } finally {
      setDownloadingTemplate(false);
    }
  };

  const handleFileChange = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0] ?? null;
    setError(null);
    setCustomerPreview(null);
    setMeterPreview(null);

    if (!file) {
      setSelectedFile(null);
      return;
    }

    if (!file.name.toLowerCase().endsWith(".csv")) {
      setSelectedFile(null);
      setError("Please select a valid .csv file.");
      return;
    }

    if (file.size === 0) {
      setSelectedFile(null);
      setError("The selected CSV file is empty.");
      return;
    }

    if (file.size > MAX_CSV_BYTES) {
      setSelectedFile(null);
      setError("CSV file exceeds the 2 MB upload limit.");
      return;
    }

    setSelectedFile(file);
  };

  const handleResetSelection = () => {
    setSelectedFile(null);
    setError(null);
    setCustomerPreview(null);
    setMeterPreview(null);
    if (fileInputRef.current) {
      fileInputRef.current.value = "";
    }
  };

  const handlePreview = async () => {
    if (!selectedFile || busy) return;
    setPreviewing(true);
    setError(null);
    setCustomerPreview(null);
    setMeterPreview(null);

    try {
      if (kind === "customers") {
        const res = await previewCustomerImportCsv(selectedFile);
        setCustomerPreview(res);
      } else {
        const res = await previewMeterImportCsv(selectedFile);
        setMeterPreview(res);
      }
    } catch (err: unknown) {
      setError(
        getApiErrorMessage(
          err,
          "Could not validate CSV file. Check column headers and format.",
        ),
      );
    } finally {
      setPreviewing(false);
    }
  };

  const handleConfirmImport = async () => {
    if (busy || !preview || !preview.canConfirm || preview.validCount === 0) {
      return;
    }

    setConfirming(true);
    setError(null);

    try {
      if (kind === "customers" && customerPreview) {
        const validRows = customerPreview.rows
          .filter((r) => r.isValid)
          .map((r) => ({
            rowNumber: r.rowNumber,
            fullName: r.fullName,
            email: r.email,
            phone: r.phone,
          }));
        const result = await confirmCustomerImport(validRows);
        onClose();
        onImported();
        if (result.emailFailureCount > 0) {
          toast.warning(
            `Imported ${result.importedCount} customer(s), but ${result.emailFailureCount} setup email(s) failed to send. Use Resend Setup Link to retry.`,
          );
        } else {
          toast.success(
            `Imported ${result.importedCount} customer(s) in Pending status with setup links issued.`,
          );
        }
      } else if (kind === "meters" && meterPreview) {
        const validRows = meterPreview.rows
          .filter((r) => r.isValid)
          .map((r) => ({
            rowNumber: r.rowNumber,
            meterNumber: r.meterNumber,
            ownerEmail: r.ownerEmail,
            address: r.address,
            installedDate: r.installedDate,
            tariffCategory: r.tariffCategory,
            status: r.status || "Active",
            lastReading: r.lastReading,
          }));
        const result = await confirmMeterImport(validRows);
        onClose();
        onImported();
        toast.success(`Imported ${result.importedCount} meter(s) successfully.`);
      }
    } catch (err: unknown) {
      setError(
        getApiErrorMessage(
          err,
          "Import could not be confirmed. No records were saved.",
        ),
      );
    } finally {
      setConfirming(false);
    }
  };

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border bg-surface p-3.5">
        <div className="space-y-0.5 text-xs">
          <p className="font-medium text-foreground">
            All-or-Nothing Import Policy
          </p>
          <p className="text-muted-foreground">
            Uploading only previews and validates rows (max 2 MB, 1,000 rows). No
            records are written until you confirm, and every row must be valid.
          </p>
        </div>
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={downloadingTemplate || busy}
          onClick={handleDownloadTemplate}
        >
          {downloadingTemplate ? (
            <Loader2 className="mr-1.5 size-3.5 animate-spin" />
          ) : (
            <Download className="mr-1.5 size-3.5" />
          )}
          Download Template
        </Button>
      </div>

      {error && (
        <div
          role="alert"
          className="flex items-start gap-2 rounded-lg border border-destructive/30 bg-destructive-soft/50 px-3 py-2.5 text-xs text-destructive"
        >
          <AlertCircle className="mt-0.5 size-4 shrink-0" />
          <span>{error}</span>
        </div>
      )}

      {!preview && (
        <div className="space-y-3 rounded-xl border border-dashed border-border bg-card p-5 text-center">
          <FileSpreadsheet className="mx-auto size-8 text-muted-foreground" />
          <div className="space-y-1">
            <p className="text-sm font-medium text-foreground">
              Select a `.csv` file to validate
            </p>
            <p className="text-xs text-muted-foreground">
              {kind === "customers"
                ? "Required headers: FullName, Email (optional: Phone)"
                : "Headers: MeterNumber, OwnerEmail, Address, InstalledDate, TariffCategory, Status, LastReading"}
            </p>
          </div>
          <div className="flex flex-wrap items-center justify-center gap-2 pt-1">
            <input
              ref={fileInputRef}
              type="file"
              accept=".csv,text/csv"
              disabled={busy}
              onChange={handleFileChange}
              aria-label="Select CSV file"
              className="block max-w-xs text-xs text-muted-foreground file:mr-3 file:rounded-md file:border file:border-border file:bg-surface file:px-3 file:py-1.5 file:text-xs file:font-medium file:text-foreground hover:file:bg-muted"
            />
          </div>
          {selectedFile && (
            <p className="text-xs text-muted-foreground">
              Selected: <span className="font-mono text-foreground">{selectedFile.name}</span>{" "}
              ({(selectedFile.size / 1024).toFixed(1)} KB)
            </p>
          )}
        </div>
      )}

      {preview && (
        <div className="space-y-3">
          <div className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-border bg-surface px-3.5 py-2.5 text-xs">
            <div className="flex flex-wrap items-center gap-3">
              <span className="num font-medium text-foreground">
                Total: {preview.totalRows}
              </span>
              <span className="inline-flex items-center gap-1 num font-medium text-success">
                <CheckCircle2 className="size-3.5" />
                Valid: {preview.validCount}
              </span>
              <span
                className={
                  preview.errorCount > 0
                    ? "inline-flex items-center gap-1 num font-medium text-destructive"
                    : "num text-muted-foreground"
                }
              >
                Errors: {preview.errorCount}
              </span>
            </div>
            <Button
              type="button"
              variant="ghost"
              size="sm"
              disabled={busy}
              onClick={handleResetSelection}
            >
              Upload Different File
            </Button>
          </div>

          {!preview.canConfirm && (
            <div
              role="alert"
              className="rounded-lg border border-destructive/30 bg-destructive-soft/40 px-3 py-2 text-xs text-destructive"
            >
              Confirm is blocked because {preview.errorCount} row
              {preview.errorCount === 1 ? "" : "s"} failed validation. Fix the
              errors in your CSV and re-upload.
            </div>
          )}

          <div className="max-h-72 overflow-auto rounded-xl border border-border">
            <table className="w-full border-collapse text-left text-xs">
              <thead className="sticky top-0 bg-surface text-muted-foreground">
                <tr className="border-b border-border">
                  <th className="px-3 py-2 font-medium">Row</th>
                  <th className="px-3 py-2 font-medium">Status</th>
                  {kind === "customers" ? (
                    <>
                      <th className="px-3 py-2 font-medium">Full Name</th>
                      <th className="px-3 py-2 font-medium">Email</th>
                      <th className="px-3 py-2 font-medium">Phone</th>
                    </>
                  ) : (
                    <>
                      <th className="px-3 py-2 font-medium">Meter ID</th>
                      <th className="px-3 py-2 font-medium">Owner Email</th>
                      <th className="px-3 py-2 font-medium">Tariff</th>
                      <th className="px-3 py-2 font-medium">Meter Status</th>
                    </>
                  )}
                  <th className="px-3 py-2 font-medium">Validation Notes</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border bg-card">
                {kind === "customers" &&
                  customerPreview?.rows.map((row) => (
                    <tr
                      key={row.rowNumber}
                      className={row.isValid ? "" : "bg-destructive-soft/20"}
                    >
                      <td className="num px-3 py-2 font-mono">{row.rowNumber}</td>
                      <td className="px-3 py-2">
                        <StatusBadge
                          status={row.isValid ? "Valid" : "Error"}
                          size="sm"
                        />
                      </td>
                      <td className="px-3 py-2 font-medium">{row.fullName || "—"}</td>
                      <td className="px-3 py-2">{row.email || "—"}</td>
                      <td className="num px-3 py-2 text-muted-foreground">
                        {row.phone || "—"}
                      </td>
                      <td className="px-3 py-2 text-destructive">
                        {row.errors.length > 0 ? row.errors.join(" ") : "Ready"}
                      </td>
                    </tr>
                  ))}
                {kind === "meters" &&
                  meterPreview?.rows.map((row) => (
                    <tr
                      key={row.rowNumber}
                      className={row.isValid ? "" : "bg-destructive-soft/20"}
                    >
                      <td className="num px-3 py-2 font-mono">{row.rowNumber}</td>
                      <td className="px-3 py-2">
                        <StatusBadge
                          status={row.isValid ? "Valid" : "Error"}
                          size="sm"
                        />
                      </td>
                      <td className="px-3 py-2 font-mono font-medium">
                        {row.meterNumber || "—"}
                      </td>
                      <td className="px-3 py-2">{row.ownerEmail || "—"}</td>
                      <td className="px-3 py-2">{row.tariffCategory || "—"}</td>
                      <td className="px-3 py-2">{row.status || "Active"}</td>
                      <td className="px-3 py-2 text-destructive">
                        {row.errors.length > 0 ? row.errors.join(" ") : "Ready"}
                      </td>
                    </tr>
                  ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      <div className="flex flex-col-reverse gap-2 pt-2 sm:flex-row sm:justify-end">
        <Button
          type="button"
          variant="outline"
          disabled={busy}
          onClick={onClose}
        >
          Cancel
        </Button>

        {!preview ? (
          <Button
            type="button"
            disabled={!selectedFile || busy}
            onClick={handlePreview}
          >
            {previewing ? (
              <Loader2 className="mr-1.5 size-3.5 animate-spin" />
            ) : (
              <Upload className="mr-1.5 size-3.5" />
            )}
            {previewing ? "Validating..." : "Upload & Preview"}
          </Button>
        ) : (
          <Button
            type="button"
            disabled={!preview.canConfirm || preview.validCount === 0 || busy}
            onClick={handleConfirmImport}
          >
            {confirming && <Loader2 className="mr-1.5 size-3.5 animate-spin" />}
            {confirming
              ? "Importing..."
              : `Confirm Import (${preview.validCount})`}
          </Button>
        )}
      </div>
    </div>
  );
}
