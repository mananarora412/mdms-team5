import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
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
import { formatLocalizedDateTime, formatLocalizedNumber } from "../../../shared/i18n/format";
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
  t: TFunction,
): { value: number | null; error?: string } {
  const trimmed = raw.trim();
  if (!trimmed) {
    return { value: null, error: t("zone.settings.validation.required", { label }) };
  }
  const num = Number(trimmed);
  if (!Number.isFinite(num)) {
    return { value: null, error: t("zone.settings.validation.validNumber", { label }) };
  }
  if (options.integer && !Number.isInteger(num)) {
    return { value: null, error: t("zone.settings.validation.wholeNumber", { label }) };
  }
  if (num < options.min || num > options.max) {
    return {
      value: null,
      error: t("zone.settings.validation.range", { label, min: options.min, max: options.max }),
    };
  }
  return { value: num };
}

function validateSettingsForm(
  values: ZoneSettingsFormValues,
  t: TFunction,
): ZoneSettingsErrors {
  const errors: ZoneSettingsErrors = {};

  const highResult = parseNumericField(
    values.highConsumptionThreshold,
    t("zone.settings.highThreshold"),
    { min: 0.01, max: 1000000 },
    t,
  );
  if (highResult.error) {
    errors.highConsumptionThreshold = highResult.error;
  }

  const lowResult = parseNumericField(
    values.lowConsumptionThreshold,
    t("zone.settings.lowThreshold"),
    { min: 0, max: 1000000 },
    t,
  );
  if (lowResult.error) {
    errors.lowConsumptionThreshold = lowResult.error;
  }

  if (
    highResult.value !== null &&
    lowResult.value !== null &&
    lowResult.value >= highResult.value
  ) {
    errors.lowConsumptionThreshold = t("zone.settings.validation.lowLessThanHigh");
    errors.highConsumptionThreshold =
      errors.highConsumptionThreshold ?? t("zone.settings.validation.highGreaterThanLow");
  }

  const frequencyResult = parseNumericField(
    values.abnormalReadingFrequency,
    t("zone.settings.abnormalFrequency"),
    { min: 1, max: 1440, integer: true },
    t,
  );
  if (frequencyResult.error) {
    errors.abnormalReadingFrequency = frequencyResult.error;
  }

  const inactiveResult = parseNumericField(
    values.inactiveMeterDuration,
    t("zone.settings.inactiveDuration"),
    { min: 1, max: 3650, integer: true },
    t,
  );
  if (inactiveResult.error) {
    errors.inactiveMeterDuration = inactiveResult.error;
  }

  return errors;
}

function formatUpdatedAt(isoTimestamp: string | undefined, language: string): string | null {
  if (!isoTimestamp) return null;
  return formatLocalizedDateTime(
    isoTimestamp,
    {
      month: "short",
      day: "numeric",
      year: "numeric",
      hour: "numeric",
      minute: "2-digit",
    },
    language,
  );
}

const SETTINGS_FIELD_MAP: Record<string, ThresholdField> = {
  highconsumptionthreshold: "highConsumptionThreshold",
  lowconsumptionthreshold: "lowConsumptionThreshold",
  abnormalreadingfrequency: "abnormalReadingFrequency",
  inactivemeterduration: "inactiveMeterDuration",
};

export default function ZoneSettingsPage() {
  const { t, i18n } = useTranslation();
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
            : t("zone.settings.loadError"),
        );
        setSettledKey(fetchKey);
      });

    return () => {
      active = false;
    };
  }, [zoneId, fetchKey, t]);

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

      const nextErrors = validateSettingsForm(formValues, t);
      setErrors(nextErrors);
      setSaveError(null);

      if (Object.keys(nextErrors).length > 0) {
        toast.error(t("zone.settings.fixValidationErrors"));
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
        toast.success(t("zone.settings.savedSuccess"));
      } catch (err: unknown) {
        const parsed = extractFormApiError(
          err,
          SETTINGS_FIELD_MAP,
          t("zone.settings.updateError"),
        );
        if (Object.keys(parsed.fieldErrors).length > 0) {
          setErrors(parsed.fieldErrors as ZoneSettingsErrors);
        }
        setSaveError(parsed.formError);
        toast.error(
          parsed.formError ?? t("zone.settings.reviewHighlightedFields"),
        );
      } finally {
        setIsSaving(false);
      }
    },
    [zoneId, isSaving, formValues, t],
  );

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && settledKey !== fetchKey);
  const lastUpdatedLabel = formatUpdatedAt(savedSettings?.updatedAt, i18n.language);

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone
            ? t("zone.dashboard.zoneEyebrow", { zone: zone.zoneName, pincode: zone.pincode })
            : t("roles.zone-admin.subtitle")
        }
        title={t("pages.zoneSettings")}
        subtitle={t("zone.settings.subtitle")}
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              {t("zone.settings.unableToLoad")}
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
            {t("common.retry")}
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
            title={t("zone.settings.noSettingsTitle")}
            description={t("zone.settings.noSettingsDesc")}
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
                    {t("zone.settings.alertThresholds")}
                  </h2>
                  <p className="mt-0.5 text-xs text-muted-foreground">
                    {t("zone.settings.alertThresholdsDesc", {
                      zone: zone?.zoneName ?? t("zone.settings.thisZone"),
                    })}
                  </p>
                </div>
              </div>
              {lastUpdatedLabel && (
                <span className="num text-[11px] text-muted-foreground">
                  {t("zone.settings.lastSynced", { time: lastUpdatedLabel })}
                </span>
              )}
            </div>

            <div className="mt-5 grid grid-cols-1 gap-5 md:grid-cols-2">
              <div className="space-y-1.5">
                <div className="flex items-center justify-between gap-2">
                  <Label htmlFor="highConsumptionThreshold">
                    {t("zone.settings.highThreshold")}
                  </Label>
                  <span className="text-[11px] font-medium text-muted-foreground">
                    {t("zone.settings.kwhPerDay")}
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
                    {t("zone.settings.highThresholdHelp")}
                  </p>
                )}
              </div>

              <div className="space-y-1.5">
                <div className="flex items-center justify-between gap-2">
                  <Label htmlFor="lowConsumptionThreshold">
                    {t("zone.settings.lowThreshold")}
                  </Label>
                  <span className="text-[11px] font-medium text-muted-foreground">
                    {t("zone.settings.kwhPerDay")}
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
                    {t("zone.settings.lowThresholdHelp")}
                  </p>
                )}
              </div>

              <div className="space-y-1.5">
                <div className="flex items-center justify-between gap-2">
                  <Label htmlFor="abnormalReadingFrequency">
                    {t("zone.settings.abnormalFrequency")}
                  </Label>
                  <span className="text-[11px] font-medium text-muted-foreground">
                    {t("zone.settings.anomaliesPerHr")}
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
                    {t("zone.settings.abnormalFrequencyHelp")}
                  </p>
                )}
              </div>

              <div className="space-y-1.5">
                <div className="flex items-center justify-between gap-2">
                  <Label htmlFor="inactiveMeterDuration">
                    {t("zone.settings.inactiveDuration")}
                  </Label>
                  <span className="text-[11px] font-medium text-muted-foreground">
                    {t("common.minutes")}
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
                    {t("zone.settings.inactiveDurationHelp", {
                      min: formatLocalizedNumber(1, undefined, i18n.language),
                      max: formatLocalizedNumber(3650, undefined, i18n.language),
                    })}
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
                  {t("zone.settings.notificationChannels")}
                </h2>
                <p className="mt-0.5 text-xs text-muted-foreground">
                  {t("zone.settings.notificationChannelsDesc")}
                </p>
              </div>
            </div>

            <div className="mt-4 divide-y divide-border">
              <div className="flex items-center justify-between gap-4 py-3.5 first:pt-1 last:pb-1">
                <div className="space-y-0.5">
                  <Label htmlFor="emailNotifications" className="text-sm font-medium">
                    {t("profile.emailNotifications")}
                  </Label>
                  <p className="text-xs text-muted-foreground">
                    {t("zone.settings.emailNotificationsHelp")}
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
                    {t("profile.smsNotifications")}
                  </Label>
                  <p className="text-xs text-muted-foreground">
                    {t("zone.settings.smsNotificationsHelp")}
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
              {t("zone.settings.footerNote")}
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
                {t("common.reset")}
              </Button>
              <Button type="submit" size="sm" disabled={!isDirty || isSaving}>
                <Save className="mr-1.5 size-3.5" />
                {isSaving ? t("zone.settings.savingSettings") : t("common.saveSettings")}
              </Button>
            </div>
          </div>
        </form>
      )}
    </div>
  );
}
