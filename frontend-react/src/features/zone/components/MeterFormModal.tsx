import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Loader2 } from "lucide-react";
import {
  Button,
  Input,
  Label,
  LocationPickerMap,
  Modal,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "../../../shared/components";
import { translateStatusLabel } from "../../../shared/i18n/format";
import type { ZoneConsumerOption, ZoneMeterRow } from "../types/meter";

export interface MeterFormValues {
  meterNumber: string;
  ownerUserId: string;
  address: string;
  tariffCategory: string;
  status: string;
  installedDate: string;
  lastReading: string;
  latitude: string;
  longitude: string;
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
      latitude: initialMeter.latitude != null ? String(initialMeter.latitude) : "",
      longitude: initialMeter.longitude != null ? String(initialMeter.longitude) : "",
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
    latitude: "",
    longitude: "",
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
  const { t } = useTranslation();
  const title = mode === "add" ? t("zone.dashboard.addMeter") : t("zone.modals.editMeter");
  const description =
    mode === "add"
      ? t("zone.modals.addMeterDesc", {
          zone: zoneName ? t("zone.modals.zoneNamed", { zone: zoneName }) : t("zone.modals.currentZone"),
        })
      : t("zone.modals.editMeterDesc", {
          meterNumber: initialMeter?.meterNumber ?? t("zone.modals.thisMeter"),
        });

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
  const { t } = useTranslation();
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
      nextErrors.meterNumber = t("zone.modals.validation.meterIdRequired");
    } else if (trimmedNumber.length < 4 || trimmedNumber.length > 24) {
      nextErrors.meterNumber = t("zone.modals.validation.meterIdLength");
    } else if (!METER_NUMBER_PATTERN.test(trimmedNumber)) {
      nextErrors.meterNumber = t("zone.modals.validation.meterIdPattern");
    }

    const ownerIdNum = Number(values.ownerUserId);
    const ownerInZone = consumers.some((c) => c.userId === ownerIdNum);
    if (!values.ownerUserId) {
      nextErrors.ownerUserId = t("zone.modals.validation.ownerRequired");
    } else if (!ownerInZone) {
      nextErrors.ownerUserId = t("zone.modals.validation.ownerNotInZone");
    }

    if (!trimmedAddress) {
      nextErrors.address = t("zone.modals.validation.addressRequired");
    } else if (trimmedAddress.length < 5 || trimmedAddress.length > 200) {
      nextErrors.address = t("zone.modals.validation.addressLength");
    }

    if (
      !ALLOWED_TARIFFS.includes(
        values.tariffCategory as (typeof ALLOWED_TARIFFS)[number],
      )
    ) {
      nextErrors.tariffCategory = t("zone.modals.validation.tariffInvalid");
    }

    if (
      mode === "add" &&
      values.status !== "Active" &&
      values.status !== "Deactivated"
    ) {
      nextErrors.status = t("zone.modals.validation.statusInvalid");
    }

    if (!values.installedDate) {
      nextErrors.installedDate = t("zone.modals.validation.installedDateRequired");
    } else if (values.installedDate > getTodayIsoDate()) {
      nextErrors.installedDate = t("zone.modals.validation.installedDateFuture");
    }

    const readingNum = Number(values.lastReading);
    if (values.lastReading.trim() === "") {
      nextErrors.lastReading = t("zone.modals.validation.readingRequired");
    } else if (!Number.isFinite(readingNum) || readingNum < 0) {
      nextErrors.lastReading = t("zone.modals.validation.readingNonNegative");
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
            <Label htmlFor="meter-number">{t("meters.meterId")}</Label>
            <Input
              id="meter-number"
              placeholder={t("zone.modals.meterIdPlaceholder")}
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
            <Label htmlFor="meter-status">{t("common.status")}</Label>
            <Select
              value={values.status}
              onValueChange={(val) => updateField("status", val)}
              disabled={submitting || mode === "edit"}
            >
              <SelectTrigger
                id="meter-status"
                error={Boolean(getFieldError("status"))}
              >
                <SelectValue placeholder={t("zone.modals.selectStatus")} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="Active">{t("status.active")}</SelectItem>
                <SelectItem value="Deactivated">{t("status.deactivated")}</SelectItem>
              </SelectContent>
            </Select>
            {mode === "edit" && (
              <p className="text-[11px] text-muted-foreground">
                {t("zone.modals.statusEditHint")}
              </p>
            )}
            {getFieldError("status") && (
              <p className="text-xs text-destructive">{getFieldError("status")}</p>
            )}
          </div>
        </div>

        <div className="space-y-1.5">
          <Label htmlFor="meter-owner">{t("zone.modals.ownerZoneCustomer")}</Label>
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
                    ? t("zone.modals.noConsumersInZone")
                    : t("zone.modals.selectCustomer")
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
                    : `${consumer.fullName} (${translateStatusLabel(consumer.status, t)})`}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          {getFieldError("ownerUserId") && (
            <p className="text-xs text-destructive">{getFieldError("ownerUserId")}</p>
          )}
        </div>

        <div className="space-y-1.5">
          <Label htmlFor="meter-address">{t("zone.meterDetails.installationAddress")}</Label>
          <Input
            id="meter-address"
            placeholder={t("zone.modals.addressPlaceholder")}
            value={values.address}
            disabled={submitting}
            onChange={(e) => updateField("address", e.target.value)}
            error={Boolean(getFieldError("address"))}
          />
          {getFieldError("address") && (
            <p className="text-xs text-destructive">{getFieldError("address")}</p>
          )}
        </div>

        <LocationPickerMap
          latitude={values.latitude}
          longitude={values.longitude}
          onSelectLocation={({ latitude, longitude, location }) => {
            setValues((prev) => ({
              ...prev,
              latitude,
              longitude,
              address: prev.address.trim() ? prev.address : (location ?? prev.address),
            }));
          }}
        />

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <div className="space-y-1.5">
            <Label htmlFor="meter-latitude">{t("enterprise.zones.latitudeOptional")}</Label>
            <Input
              id="meter-latitude"
              type="number"
              min="-90"
              max="90"
              step="any"
              value={values.latitude}
              disabled={submitting}
              onChange={(e) => updateField("latitude", e.target.value)}
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="meter-longitude">{t("enterprise.zones.longitudeOptional")}</Label>
            <Input
              id="meter-longitude"
              type="number"
              min="-180"
              max="180"
              step="any"
              value={values.longitude}
              disabled={submitting}
              onChange={(e) => updateField("longitude", e.target.value)}
            />
          </div>
        </div>

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
          <div className="space-y-1.5">
            <Label htmlFor="meter-tariff">{t("zone.meterDetails.tariffCategory")}</Label>
            <Select
              value={values.tariffCategory}
              onValueChange={(val) => updateField("tariffCategory", val)}
              disabled={submitting}
            >
              <SelectTrigger
                id="meter-tariff"
                error={Boolean(getFieldError("tariffCategory"))}
              >
                <SelectValue placeholder={t("zone.modals.selectTariff")} />
              </SelectTrigger>
              <SelectContent>
                {ALLOWED_TARIFFS.map((tariff) => (
                  <SelectItem key={tariff} value={tariff}>
                    {t(`zone.modals.tariffs.${tariff.toLowerCase()}`, { defaultValue: tariff })}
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
            <Label htmlFor="meter-installed-date">{t("zone.meterDetails.installedDate")}</Label>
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
            <Label htmlFor="meter-last-reading">{t("zone.modals.lastReadingKwh")}</Label>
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
            {t("common.cancel")}
          </Button>
          <Button type="submit" disabled={submitting}>
            {submitting && <Loader2 className="mr-1.5 size-3.5 animate-spin" />}
            {submitting
              ? mode === "add"
                ? t("zone.modals.registering")
                : t("common.saving")
              : mode === "add"
                ? t("zone.modals.registerMeter")
                : t("common.saveChanges")}
          </Button>
        </div>
      </form>
  );
}
