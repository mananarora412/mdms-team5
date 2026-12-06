import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
import { AlertCircle, Bell, RotateCcw, Save, SlidersHorizontal } from "lucide-react";
import {
  Button,
  EmptyState,
  Input,
  Label,
  PageHeader,
  Skeleton,
  Switch,
  toast,
} from "../../../shared/components";
import { useZone } from "../context/zoneContext";
import { getZoneSettings, updateZoneSettings } from "../services/zoneSettingsService";
import type { ZoneSettings } from "../types/zone";
import { extractFormApiError } from "../utils/apiErrorHelpers";

interface ZoneSettingsFormValues {
  highConsumptionThreshold: string;
  lowConsumptionThreshold: string;
  abnormalReadingFrequency: string;
  inactiveMeterDuration: string;
  emailNotifications: boolean;
  smsNotifications: boolean;
}

type ThresholdField =
  | "highConsumptionThreshold"
  | "lowConsumptionThreshold"
  | "abnormalReadingFrequency"
  | "inactiveMeterDuration";

type ZoneSettingsErrors = Partial<Record<ThresholdField, string>>;

const EMPTY_FORM_VALUES: ZoneSettingsFormValues = {
  highConsumptionThreshold: "",
  lowConsumptionThreshold: "",
  abnormalReadingFrequency: "",
  inactiveMeterDuration: "",
  emailNotifications: false,
  smsNotifications: false,
};

function toFormValues(settings: ZoneSettings): ZoneSettingsFormValues {
  return {
    highConsumptionThreshold: String(settings.highConsumptionThreshold),
    lowConsumptionThreshold: String(settings.lowConsumptionThreshold),
    abnormalReadingFrequency: String(settings.abnormalReadingFrequency),
    inactiveMeterDuration: String(settings.inactiveMeterDuration),
    emailNotifications: settings.emailNotifications,
    smsNotifications: settings.smsNotifications,
  };
}

function parseNumericField(
  raw: string,
  label: string,
  options: { min: number; max: number; integer?: boolean },
): { value: number | null; error?: string } {
  const trimmed = raw.trim();
  if (!trimmed) {
    return { value: null, error: `${label} is required.` };
  }
  const num = Number(trimmed);
  if (!Number.isFinite(num)) {
    return { value: null, error: `${label} must be a valid number.` };
  }
  if (options.integer && !Number.isInteger(num)) {
    return { value: null, error: `${label} must be a whole number.` };
  }
  if (num < options.min || num > options.max) {
    return {
      value: null,
      error: `${label} must be between ${options.min} and ${options.max}.`,
    };
  }
  return { value: num };
}

function validateSettingsForm(
  values: ZoneSettingsFormValues,
): ZoneSettingsErrors {
  const errors: ZoneSettingsErrors = {};

  const highResult = parseNumericField(
    values.highConsumptionThreshold,
    "High consumption threshold",
    { min: 0.01, max: 1000000 },
  );
  if (highResult.error) {
    errors.highConsumptionThreshold = highResult.error;
  }

  const lowResult = parseNumericField(
    values.lowConsumptionThreshold,
    "Low consumption threshold",
    { min: 0, max: 1000000 },
  );
  if (lowResult.error) {
    errors.lowConsumptionThreshold = lowResult.error;
  }

  if (
    highResult.value !== null &&
    lowResult.value !== null &&
    lowResult.value >= highResult.value
  ) {
    errors.lowConsumptionThreshold =
      "Low consumption threshold must be less than high consumption threshold.";
    errors.highConsumptionThreshold =
      errors.highConsumptionThreshold ??
      "High consumption threshold must be greater than low consumption threshold.";
  }

  const frequencyResult = parseNumericField(
    values.abnormalReadingFrequency,
    "Abnormal reading frequency",
    { min: 1, max: 1440, integer: true },
  );
  if (frequencyResult.error) {
    errors.abnormalReadingFrequency = frequencyResult.error;
  }

  const inactiveResult = parseNumericField(
    values.inactiveMeterDuration,
    "Inactive-meter duration",
    { min: 1, max: 3650, integer: true },
  );
  if (inactiveResult.error) {
    errors.inactiveMeterDuration = inactiveResult.error;
  }

  return errors;
}

const UPDATED_AT_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  day: "numeric",
  year: "numeric",
  hour: "numeric",
  minute: "2-digit",
});

function formatUpdatedAt(isoTimestamp?: string): string | null {
  if (!isoTimestamp) return null;
  const parsed = new Date(isoTimestamp);
  if (Number.isNaN(parsed.getTime())) return isoTimestamp;
  return UPDATED_AT_FORMATTER.format(parsed);
}

const SETTINGS_FIELD_MAP: Record<string, ThresholdField> = {
  highconsumptionthreshold: "highConsumptionThreshold",
  lowconsumptionthreshold: "lowConsumptionThreshold",
  abnormalreadingfrequency: "abnormalReadingFrequency",
  inactivemeterduration: "inactiveMeterDuration",
};

export default function ZoneSettingsPage() {
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  const [savedSettings, setSavedSettings] = useState<ZoneSettings | null>(null);
  const [formValues, setFormValues] =
    useState<ZoneSettingsFormValues>(EMPTY_FORM_VALUES);
  const [errors, setErrors] = useState<ZoneSettingsErrors>({});
  const [saveError, setSaveError] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);

  const [settledKey, setSettledKey] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const fetchKey = `${zoneId}-${reloadTick}`;

  useEffect(() => {
    if (!zoneId) return;
    let active = true;

    getZoneSettings(zoneId)
      .then((record) => {
        if (!active) return;
        setError(null);
        setSavedSettings(record);
        setFormValues(record ? toFormValues(record) : EMPTY_FORM_VALUES);
        setErrors({});
        setSaveError(null);
        setSettledKey(fetchKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setError(
          err instanceof Error
            ? err.message
            : "Failed to load zone settings.",
        );
        setSettledKey(fetchKey);
      });

    return () => {
      active = false;
    };
  }, [zoneId, fetchKey]);

  const isDirty = useMemo(() => {
    if (!savedSettings) return false;
    const baseline = toFormValues(savedSettings);
    return (
      formValues.highConsumptionThreshold !== baseline.highConsumptionThreshold ||
      formValues.lowConsumptionThreshold !== baseline.lowConsumptionThreshold ||
      formValues.abnormalReadingFrequency !== baseline.abnormalReadingFrequency ||
      formValues.inactiveMeterDuration !== baseline.inactiveMeterDuration ||
      formValues.emailNotifications !== baseline.emailNotifications ||
      formValues.smsNotifications !== baseline.smsNotifications
    );
  }, [formValues, savedSettings]);

  const handleThresholdChange = useCallback(
    (field: ThresholdField, value: string) => {
      setFormValues((prev) => ({ ...prev, [field]: value }));
      setSaveError(null);
      setErrors((prev) => {
        if (!prev[field]) return prev;
        const next = { ...prev };
        delete next[field];
        return next;
      });
    },
    [],
  );

  const handleToggleChange = useCallback(
    (field: "emailNotifications" | "smsNotifications", checked: boolean) => {
      setFormValues((prev) => ({ ...prev, [field]: checked }));
      setSaveError(null);
    },
    [],
  );

  const handleReset = useCallback(() => {
    if (!savedSettings) return;
    setFormValues(toFormValues(savedSettings));
    setErrors({});
    setSaveError(null);
  }, [savedSettings]);

  const handleSubmit = useCallback(
    async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      if (!zoneId || isSaving) return;

      const nextErrors = validateSettingsForm(formValues);
      setErrors(nextErrors);
      setSaveError(null);

      if (Object.keys(nextErrors).length > 0) {
        toast.error("Please fix the highlighted threshold validation errors.");
        return;
      }

      setIsSaving(true);
      try {
        const updated = await updateZoneSettings(zoneId, {
          highConsumptionThreshold: Number(formValues.highConsumptionThreshold),
          lowConsumptionThreshold: Number(formValues.lowConsumptionThreshold),
          abnormalReadingFrequency: Number(formValues.abnormalReadingFrequency),
          inactiveMeterDuration: Number(formValues.inactiveMeterDuration),
          emailNotifications: formValues.emailNotifications,
          smsNotifications: formValues.smsNotifications,
        });
        setSavedSettings(updated);
        setFormValues(toFormValues(updated));
        setErrors({});
        toast.success("Zone settings saved.");
      } catch (err: unknown) {
        const parsed = extractFormApiError(
          err,
          SETTINGS_FIELD_MAP,
          "Failed to update zone settings.",
        );
        if (Object.keys(parsed.fieldErrors).length > 0) {
          setErrors(parsed.fieldErrors as ZoneSettingsErrors);
        }
        setSaveError(parsed.formError);
        toast.error(
          parsed.formError ?? "Please review the highlighted threshold fields.",
        );
      } finally {
        setIsSaving(false);
      }
    },
    [zoneId, isSaving, formValues],
  );

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && settledKey !== fetchKey);
  const lastUpdatedLabel = formatUpdatedAt(savedSettings?.updatedAt);

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone ? `${zone.zoneName} Zone · ${zone.pincode}` : "Zone Administration"
        }
        title="Zone Settings"
        subtitle="Configure zone-level alert thresholds and operational notification channels."
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              Unable to load zone settings
            </p>
            <p className="mt-0.5 text-xs text-muted-foreground">
              {combinedError}
            </p>
          </div>
          <Button
            variant="outline"
            size="sm"
            onClick={() => {
              refreshZone();
              setReloadTick((t) => t + 1);
            }}
          >
            Retry
          </Button>
        </div>
      )}

      {loading ? (
        <div className="space-y-4">
          <Skeleton className="h-[260px] rounded-2xl" />
          <Skeleton className="h-[180px] rounded-2xl" />
        </div>
      ) : !savedSettings ? (
        <div className="panel">
          <EmptyState
            icon={SlidersHorizontal}
            title="No settings found for this zone"
            description="No threshold or notification configuration record exists for the selected zone."
          />
        </div>
      ) : (
        <form onSubmit={handleSubmit} noValidate className="space-y-6">
          {/* Alert Thresholds */}
          <section className="panel p-5 sm:p-6">
            <div className="flex flex-wrap items-start justify-between gap-3 border-b border-border pb-4">
              <div className="flex items-start gap-3">
                <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-lg bg-primary-soft text-primary">
                  <SlidersHorizontal className="size-4" />
                </span>
                <div>
                  <h2 className="text-sm font-semibold text-foreground">
                    Alert Thresholds
                  </h2>
                  <p className="mt-0.5 text-xs text-muted-foreground">
                    Define consumption and telemetry limits that trigger operational alerts for{" "}
                    {zone?.zoneName ?? "this"} zone.
                  </p>
                </div>
              </div>
              {lastUpdatedLabel && (
                <span className="num text-[11px] text-muted-foreground">
                  Last synced: {lastUpdatedLabel}
                </span>
              )}
            </div>

            <div className="mt-5 grid grid-cols-1 gap-5 md:grid-cols-2">
              <div className="space-y-1.5">
                <div className="flex items-center justify-between gap-2">
                  <Label htmlFor="highConsumptionThreshold">
                    High Consumption Threshold
                  </Label>
                  <span className="text-[11px] font-medium text-muted-foreground">
                    kWh / day
                  </span>
                </div>
                <Input
                  id="highConsumptionThreshold"
                  type="number"
                  step="any"
                  min={0.01}
                  max={1000000}
                  value={formValues.highConsumptionThreshold}
                  onChange={(e) =>
                    handleThresholdChange(
                      "highConsumptionThreshold",
                      e.target.value,
                    )
                  }
                  error={Boolean(errors.highConsumptionThreshold)}
                  className="num bg-surface"
                />
                {errors.highConsumptionThreshold ? (
                  <p className="text-xs text-destructive">
                    {errors.highConsumptionThreshold}
                  </p>
                ) : (
                  <p className="text-xs text-muted-foreground">
                    Triggers a high-consumption alert when daily meter usage exceeds this limit.
                  </p>
                )}
              </div>

              <div className="space-y-1.5">
                <div className="flex items-center justify-between gap-2">
                  <Label htmlFor="lowConsumptionThreshold">
                    Low Consumption Threshold
                  </Label>
                  <span className="text-[11px] font-medium text-muted-foreground">
                    kWh / day
                  </span>
                </div>
                <Input
                  id="lowConsumptionThreshold"
                  type="number"
                  step="any"
                  min={0}
                  max={1000000}
                  value={formValues.lowConsumptionThreshold}
                  onChange={(e) =>
                    handleThresholdChange(
                      "lowConsumptionThreshold",
                      e.target.value,
                    )
                  }
                  error={Boolean(errors.lowConsumptionThreshold)}
                  className="num bg-surface"
                />
                {errors.lowConsumptionThreshold ? (
                  <p className="text-xs text-destructive">
                    {errors.lowConsumptionThreshold}
                  </p>
                ) : (
                  <p className="text-xs text-muted-foreground">
                    Flags abnormally low daily usage below this value (must be below high threshold).
                  </p>
                )}
              </div>

              <div className="space-y-1.5">
                <div className="flex items-center justify-between gap-2">
                  <Label htmlFor="abnormalReadingFrequency">
                    Abnormal Reading Frequency
                  </Label>
                  <span className="text-[11px] font-medium text-muted-foreground">
                    anomalies / hr
                  </span>
                </div>
                <Input
                  id="abnormalReadingFrequency"
                  type="number"
                  step={1}
                  min={1}
                  max={1440}
                  value={formValues.abnormalReadingFrequency}
                  onChange={(e) =>
                    handleThresholdChange(
                      "abnormalReadingFrequency",
                      e.target.value,
                    )
                  }
                  error={Boolean(errors.abnormalReadingFrequency)}
                  className="num bg-surface"
                />
                {errors.abnormalReadingFrequency ? (
                  <p className="text-xs text-destructive">
                    {errors.abnormalReadingFrequency}
                  </p>
                ) : (
                  <p className="text-xs text-muted-foreground">
                    Whole-number count of anomalous hourly readings required to raise an alert.
                  </p>
                )}
              </div>

              <div className="space-y-1.5">
                <div className="flex items-center justify-between gap-2">
                  <Label htmlFor="inactiveMeterDuration">
                    Inactive-Meter Duration
                  </Label>
                  <span className="text-[11px] font-medium text-muted-foreground">
                    minutes
                  </span>
                </div>
                <Input
                  id="inactiveMeterDuration"
                  type="number"
                  step={1}
                  min={1}
                  max={3650}
                  value={formValues.inactiveMeterDuration}
                  onChange={(e) =>
                    handleThresholdChange(
                      "inactiveMeterDuration",
                      e.target.value,
                    )
                  }
                  error={Boolean(errors.inactiveMeterDuration)}
                  className="num bg-surface"
                />
                {errors.inactiveMeterDuration ? (
                  <p className="text-xs text-destructive">
                    {errors.inactiveMeterDuration}
                  </p>
                ) : (
                  <p className="text-xs text-muted-foreground">
                    Whole-number duration (1 – 3,650) before flagging a meter as inactive.
                  </p>
                )}
              </div>
            </div>
          </section>

          {/* Zone Notification Channels */}
          <section className="panel p-5 sm:p-6">
            <div className="flex items-start gap-3 border-b border-border pb-4">
              <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-lg bg-primary-soft text-primary">
                <Bell className="size-4" />
              </span>
              <div>
                <h2 className="text-sm font-semibold text-foreground">
                  Zone Notification Channels
                </h2>
                <p className="mt-0.5 text-xs text-muted-foreground">
                  Choose which delivery channels are enabled for zone-level operational alerts.
                  Personal account preferences are managed separately in Profile &amp; Settings.
                </p>
              </div>
            </div>

            <div className="mt-4 divide-y divide-border">
              <div className="flex items-center justify-between gap-4 py-3.5 first:pt-1 last:pb-1">
                <div className="space-y-0.5">
                  <Label htmlFor="emailNotifications" className="text-sm font-medium">
                    Email Notifications
                  </Label>
                  <p className="text-xs text-muted-foreground">
                    Send zone alert summaries and threshold breach notices via email.
                  </p>
                </div>
                <Switch
                  id="emailNotifications"
                  checked={formValues.emailNotifications}
                  onCheckedChange={(checked) =>
                    handleToggleChange("emailNotifications", checked)
                  }
                />
              </div>

              <div className="flex items-center justify-between gap-4 py-3.5 first:pt-1 last:pb-1">
                <div className="space-y-0.5">
                  <Label htmlFor="smsNotifications" className="text-sm font-medium">
                    SMS Notifications
                  </Label>
                  <p className="text-xs text-muted-foreground">
                    Dispatch urgent zone-level alert notifications over SMS.
                  </p>
                </div>
                <Switch
                  id="smsNotifications"
                  checked={formValues.smsNotifications}
                  onCheckedChange={(checked) =>
                    handleToggleChange("smsNotifications", checked)
                  }
                />
              </div>
            </div>
          </section>

          {saveError && (
            <div className="panel flex items-center gap-3 border-destructive/30 bg-destructive-soft/40 p-4 text-xs text-foreground" role="alert">
              <AlertCircle className="size-4 shrink-0 text-destructive" />
              <span>{saveError}</span>
            </div>
          )}

          {/* Form Actions */}
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="text-xs text-muted-foreground">
              Changes apply to operational alert rules and defaults for your assigned zone.
            </p>
            <div className="flex items-center gap-2.5">
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={handleReset}
                disabled={!isDirty || isSaving}
              >
                <RotateCcw className="mr-1.5 size-3.5" />
                Reset
              </Button>
              <Button type="submit" size="sm" disabled={!isDirty || isSaving}>
                <Save className="mr-1.5 size-3.5" />
                {isSaving ? "Saving Settings..." : "Save Settings"}
              </Button>
            </div>
          </div>
        </form>
      )}
    </div>
  );
}
