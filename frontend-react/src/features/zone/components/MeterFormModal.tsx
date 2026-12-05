import { useState, type FormEvent } from "react";
import { Loader2 } from "lucide-react";
import {
  Button,
  Input,
  Label,
  Modal,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "../../../shared/components";
import type { ZoneConsumerOption, ZoneMeterRow } from "../types/meter";

export interface MeterFormValues {
  meterNumber: string;
  ownerUserId: string;
  address: string;
  tariffCategory: string;
  status: string;
  installedDate: string;
  lastReading: string;
}

export type MeterFormErrors = Partial<Record<keyof MeterFormValues, string>>;

export interface MeterFormModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  mode: "add" | "edit";
  zoneName?: string;
  consumers: ZoneConsumerOption[];
  initialMeter?: ZoneMeterRow | null;
  submitting?: boolean;
  serverFormError?: string | null;
  serverErrors?: MeterFormErrors;
  onClearServerError?: (field?: keyof MeterFormValues) => void;
  onValidatedSubmit: (mode: "add" | "edit", values: MeterFormValues) => void;
}

const METER_NUMBER_PATTERN = /^[A-Za-z0-9-]+$/;
const ALLOWED_TARIFFS = [
  "Domestic",
  "Commercial",
  "Industrial",
  "Agricultural",
] as const;

function getTodayIsoDate(): string {
  return new Date().toISOString().slice(0, 10);
}

function getInitialValues(
  mode: "add" | "edit",
  initialMeter?: ZoneMeterRow | null,
): MeterFormValues {
  if (mode === "edit" && initialMeter) {
    return {
      meterNumber: initialMeter.meterNumber,
      ownerUserId: String(initialMeter.ownerUserId),
      address: initialMeter.address,
      tariffCategory: initialMeter.tariffCategory || "Domestic",
      status: initialMeter.status || "Active",
      installedDate: initialMeter.installedDate || getTodayIsoDate(),
      lastReading: String(initialMeter.lastReading ?? 0),
    };
  }

  return {
    meterNumber: "",
    ownerUserId: "",
    address: "",
    tariffCategory: "Domestic",
    status: "Active",
    installedDate: getTodayIsoDate(),
    lastReading: "0",
  };
}

export function MeterFormModal({
  open,
  onOpenChange,
  mode,
  zoneName,
  consumers,
  initialMeter,
  submitting = false,
  serverFormError = null,
  serverErrors,
  onClearServerError,
  onValidatedSubmit,
}: MeterFormModalProps) {
  const title = mode === "add" ? "Add Meter" : "Edit Meter";
  const description =
    mode === "add"
      ? `Register a smart meter in ${zoneName ? `${zoneName} Zone` : "the current zone"}.`
      : `Update meter details for ${initialMeter?.meterNumber ?? "this meter"}.`;

  const formKey = `${mode}-${initialMeter?.meterId ?? "new"}-${open ? "open" : "closed"}`;

  return (
    <Modal
      open={open}
      onOpenChange={(next) => {
        if (!submitting) onOpenChange(next);
      }}
      title={title}
      description={description}
      size="md"
    >
      {open && (
        <MeterFormContent
          key={formKey}
          mode={mode}
          consumers={consumers}
          initialMeter={initialMeter}
          submitting={submitting}
          serverFormError={serverFormError}
          serverErrors={serverErrors}
          onClearServerError={onClearServerError}
          onCancel={() => {
            if (!submitting) onOpenChange(false);
          }}
          onValidatedSubmit={onValidatedSubmit}
        />
      )}
    </Modal>
  );
}

interface MeterFormContentProps {
  mode: "add" | "edit";
  consumers: ZoneConsumerOption[];
  initialMeter?: ZoneMeterRow | null;
  submitting: boolean;
  serverFormError: string | null;
  serverErrors?: MeterFormErrors;
  onClearServerError?: (field?: keyof MeterFormValues) => void;
  onCancel: () => void;
  onValidatedSubmit: (mode: "add" | "edit", values: MeterFormValues) => void;
}

function MeterFormContent({
  mode,
  consumers,
  initialMeter,
  submitting,
  serverFormError,
  serverErrors,
  onClearServerError,
  onCancel,
  onValidatedSubmit,
}: MeterFormContentProps) {
  const [values, setValues] = useState<MeterFormValues>(() =>
    getInitialValues(mode, initialMeter),
  );
  const [errors, setErrors] = useState<MeterFormErrors>({});

  const updateField = <K extends keyof MeterFormValues>(
    key: K,
    value: MeterFormValues[K],
  ) => {
    setValues((prev) => ({ ...prev, [key]: value }));
    if (errors[key]) {
      setErrors((prev) => {
        const next = { ...prev };
        delete next[key];
        return next;
      });
    }
    if (serverErrors?.[key] || serverFormError) {
      onClearServerError?.(key);
    }
  };

  const validate = (): MeterFormErrors => {
    const nextErrors: MeterFormErrors = {};
    const trimmedNumber = values.meterNumber.trim();
    const trimmedAddress = values.address.trim();

    if (!trimmedNumber) {
      nextErrors.meterNumber = "Meter ID is required.";
    } else if (trimmedNumber.length < 4 || trimmedNumber.length > 24) {
      nextErrors.meterNumber = "Meter ID must be between 4 and 24 characters.";
    } else if (!METER_NUMBER_PATTERN.test(trimmedNumber)) {
      nextErrors.meterNumber =
        "Meter ID may only contain letters, numbers, and hyphens.";
    }

    const ownerIdNum = Number(values.ownerUserId);
    const ownerInZone = consumers.some((c) => c.userId === ownerIdNum);
    if (!values.ownerUserId) {
      nextErrors.ownerUserId = "Please select a customer in this zone.";
    } else if (!ownerInZone) {
      nextErrors.ownerUserId =
        "Selected customer does not belong to the current zone.";
    }

    if (!trimmedAddress) {
      nextErrors.address = "Installation address is required.";
    } else if (trimmedAddress.length < 5 || trimmedAddress.length > 200) {
      nextErrors.address = "Address must be between 5 and 200 characters.";
    }

    if (
      !ALLOWED_TARIFFS.includes(
        values.tariffCategory as (typeof ALLOWED_TARIFFS)[number],
      )
    ) {
      nextErrors.tariffCategory = "Please select a valid tariff category.";
    }

    if (
      mode === "add" &&
      values.status !== "Active" &&
      values.status !== "Deactivated"
    ) {
      nextErrors.status = "Please select a valid status.";
    }

    if (!values.installedDate) {
      nextErrors.installedDate = "Installed date is required.";
    } else if (values.installedDate > getTodayIsoDate()) {
      nextErrors.installedDate = "Installed date cannot be in the future.";
    }

    const readingNum = Number(values.lastReading);
    if (values.lastReading.trim() === "") {
      nextErrors.lastReading = "Initial / last reading is required.";
    } else if (!Number.isFinite(readingNum) || readingNum < 0) {
      nextErrors.lastReading = "Reading must be a non-negative number.";
    }

    return nextErrors;
  };

  const handleSubmit = (e: FormEvent) => {
    e.preventDefault();
    if (submitting) return;
    const validationErrors = validate();
    if (Object.keys(validationErrors).length > 0) {
      setErrors(validationErrors);
      return;
    }

    onValidatedSubmit(mode, {
      ...values,
      meterNumber: values.meterNumber.trim(),
      address: values.address.trim(),
    });
  };

  const getFieldError = (key: keyof MeterFormValues) =>
    errors[key] ?? serverErrors?.[key];

  return (
    <form onSubmit={handleSubmit} noValidate className="space-y-4">
      {serverFormError && (
        <div
          role="alert"
          className="rounded-lg border border-destructive/30 bg-destructive-soft/50 px-3 py-2 text-xs text-destructive"
        >
          {serverFormError}
        </div>
      )}

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <div className="space-y-1.5">
            <Label htmlFor="meter-number">Meter ID</Label>
            <Input
              id="meter-number"
              placeholder="e.g. MDMS-00101"
              value={values.meterNumber}
              disabled={submitting}
              onChange={(e) => updateField("meterNumber", e.target.value)}
              error={Boolean(getFieldError("meterNumber"))}
            />
            {getFieldError("meterNumber") && (
              <p className="text-xs text-destructive">{getFieldError("meterNumber")}</p>
            )}
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="meter-status">Status</Label>
            <Select
              value={values.status}
              onValueChange={(val) => updateField("status", val)}
              disabled={submitting || mode === "edit"}
            >
              <SelectTrigger
                id="meter-status"
                error={Boolean(getFieldError("status"))}
              >
                <SelectValue placeholder="Select status" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="Active">Active</SelectItem>
                <SelectItem value="Deactivated">Deactivated</SelectItem>
              </SelectContent>
            </Select>
            {mode === "edit" && (
              <p className="text-[11px] text-muted-foreground">
                Use Activate or Deactivate in table actions to change status.
              </p>
            )}
            {getFieldError("status") && (
              <p className="text-xs text-destructive">{getFieldError("status")}</p>
            )}
          </div>
        </div>

        <div className="space-y-1.5">
          <Label htmlFor="meter-owner">Owner (Zone Customer)</Label>
          <Select
            value={values.ownerUserId}
            onValueChange={(val) => updateField("ownerUserId", val)}
            disabled={submitting || consumers.length === 0}
          >
            <SelectTrigger
              id="meter-owner"
              error={Boolean(getFieldError("ownerUserId"))}
            >
              <SelectValue
                placeholder={
                  consumers.length === 0
                    ? "No customers available in this zone"
                    : "Select a customer"
                }
              />
            </SelectTrigger>
            <SelectContent>
              {consumers.map((consumer) => (
                <SelectItem
                  key={consumer.userId}
                  value={String(consumer.userId)}
                >
                  {consumer.status === "Active"
                    ? consumer.fullName
                    : `${consumer.fullName} (${consumer.status})`}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          {getFieldError("ownerUserId") && (
            <p className="text-xs text-destructive">{getFieldError("ownerUserId")}</p>
          )}
        </div>

        <div className="space-y-1.5">
          <Label htmlFor="meter-address">Installation Address</Label>
          <Input
            id="meter-address"
            placeholder="House / Plot number, Street, Area"
            value={values.address}
            disabled={submitting}
            onChange={(e) => updateField("address", e.target.value)}
            error={Boolean(getFieldError("address"))}
          />
          {getFieldError("address") && (
            <p className="text-xs text-destructive">{getFieldError("address")}</p>
          )}
        </div>

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
          <div className="space-y-1.5">
            <Label htmlFor="meter-tariff">Tariff Category</Label>
            <Select
              value={values.tariffCategory}
              onValueChange={(val) => updateField("tariffCategory", val)}
              disabled={submitting}
            >
              <SelectTrigger
                id="meter-tariff"
                error={Boolean(getFieldError("tariffCategory"))}
              >
                <SelectValue placeholder="Select tariff" />
              </SelectTrigger>
              <SelectContent>
                {ALLOWED_TARIFFS.map((tariff) => (
                  <SelectItem key={tariff} value={tariff}>
                    {tariff}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            {getFieldError("tariffCategory") && (
              <p className="text-xs text-destructive">
                {getFieldError("tariffCategory")}
              </p>
            )}
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="meter-installed-date">Installed Date</Label>
            <Input
              id="meter-installed-date"
              type="date"
              value={values.installedDate}
              disabled={submitting}
              onChange={(e) => updateField("installedDate", e.target.value)}
              error={Boolean(getFieldError("installedDate"))}
            />
            {getFieldError("installedDate") && (
              <p className="text-xs text-destructive">{getFieldError("installedDate")}</p>
            )}
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="meter-last-reading">Last Reading (kWh)</Label>
            <Input
              id="meter-last-reading"
              type="number"
              step="0.01"
              min="0"
              value={values.lastReading}
              disabled={submitting}
              onChange={(e) => updateField("lastReading", e.target.value)}
              error={Boolean(getFieldError("lastReading"))}
            />
            {getFieldError("lastReading") && (
              <p className="text-xs text-destructive">{getFieldError("lastReading")}</p>
            )}
          </div>
        </div>

        <div className="flex flex-col-reverse gap-2 pt-2 sm:flex-row sm:justify-end">
          <Button
            type="button"
            variant="outline"
            disabled={submitting}
            onClick={onCancel}
          >
            Cancel
          </Button>
          <Button type="submit" disabled={submitting}>
            {submitting && <Loader2 className="mr-1.5 size-3.5 animate-spin" />}
            {submitting
              ? mode === "add"
                ? "Registering..."
                : "Saving..."
              : mode === "add"
                ? "Register Meter"
                : "Save Changes"}
          </Button>
        </div>
      </form>
  );
}
