import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Clock, Database, RefreshCw, Save, ShieldCheck } from "lucide-react";
import {
  Button,
  ChartCard,
  Input,
  Label,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Skeleton,
  StatCard,
  Switch,
  toast,
} from "../../../shared/components";
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import { useAuth } from "../../auth/context/useAuth";
import {
  getEnterpriseSettings,
  updateEnterpriseSettings,
} from "../services/enterpriseSettingsService";
import type { EnterpriseSettingsData, SettingsErrors } from "../types/EnterpriseSettings";
import { isApiError } from "../../../shared/types/api";




const defaultSettings: EnterpriseSettingsData = {
  id: "1",
  settingId: 1,
  dataRetentionPeriod: 365,
  autoLogoutTimer: 15,
  auditLogRetention: 180,
  timeZone: "Asia/Kolkata",
  defaultLanguage: "English",
  currency: "INR",
  emailNotifications: true,
  smsNotifications: false,
  updatedAt: "",
};

export default function EnterpriseSettings() {
  const { t, i18n } = useTranslation();
  const { refreshSession } = useAuth();
  const [settings, setSettings] =
    useState<EnterpriseSettingsData>(defaultSettings);
  const [saving, setSaving] = useState(false);

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
  const [errors, setErrors] = useState<SettingsErrors>({});
  const [saveError, setSaveError] = useState<string | null>(null);

  useEffect(() => {
    const loadSettings = async () => {
      try {
        setLoading(true);
        setLoadError(null);
        const data = await getEnterpriseSettings();
        setSettings({ ...defaultSettings, ...data });
      } catch (error) {
        console.error("Failed to load enterprise settings:", error);
        setLoadError(error instanceof Error ? error.message : t("enterprise.settings.loadError"));
      } finally {
        setLoading(false);
      }
    };

    loadSettings();
  }, [reloadTick, t]);

  const handleChange = (
    field: keyof EnterpriseSettingsData,
    value: string | number | boolean,
  ) => {
    setSettings((previous) => ({
      ...previous,
      [field]: value,
    }));

    if (field in errors) {
      setErrors((prev) => ({ ...prev, [field]: undefined }));
    }
  };

  const validate = (): boolean => {
    const nextErrors: SettingsErrors = {};

    if (
      !Number.isInteger(settings.dataRetentionPeriod) ||
      settings.dataRetentionPeriod < 1 ||
      settings.dataRetentionPeriod > 3650
    ) {
      nextErrors.dataRetentionPeriod = t("enterprise.settings.validation.dataRetention", {
        min: formatLocalizedNumber(1, undefined, i18n.language),
        max: formatLocalizedNumber(3650, undefined, i18n.language),
      });
    }

    if (
      !Number.isInteger(settings.autoLogoutTimer) ||
      settings.autoLogoutTimer < 5 ||
      settings.autoLogoutTimer > 1440
    ) {
      nextErrors.autoLogoutTimer = t("enterprise.settings.validation.autoLogout", {
        min: formatLocalizedNumber(5, undefined, i18n.language),
        max: formatLocalizedNumber(1440, undefined, i18n.language),
      });
    }

    if (
      !Number.isInteger(settings.auditLogRetention) ||
      settings.auditLogRetention < 1 ||
      settings.auditLogRetention > 3650
    ) {
      nextErrors.auditLogRetention = t("enterprise.settings.validation.auditRetention", {
        min: formatLocalizedNumber(1, undefined, i18n.language),
        max: formatLocalizedNumber(3650, undefined, i18n.language),
      });
    }

    setErrors(nextErrors);
    return Object.keys(nextErrors).length === 0;
  };

  const handleSave = async (event: FormEvent) => {
    event.preventDefault();
    if (!validate()) {
      toast.error(t("enterprise.settings.fixValidationErrors"));
      return;
    }

    setSaving(true);
    setSaveError(null);
    try {
      const updated = await updateEnterpriseSettings({
        dataRetentionPeriod: settings.dataRetentionPeriod,
        autoLogoutTimer: settings.autoLogoutTimer,
        auditLogRetention: settings.auditLogRetention,
        timeZone: settings.timeZone,
        defaultLanguage: settings.defaultLanguage,
        currency: settings.currency,
        emailNotifications: settings.emailNotifications,
        smsNotifications: settings.smsNotifications,
      });
      setSettings({ ...defaultSettings, ...updated });
      await refreshSession();
      toast.success(t("enterprise.settings.savedToast"));
    } catch (error: unknown) {
      const message = error instanceof Error ? error.message : t("enterprise.settings.saveError");
      setSaveError(message);
      if (isApiError(error)) {
        const knownFields = ["dataRetentionPeriod", "autoLogoutTimer", "auditLogRetention"] as const;
        const fieldErrors: SettingsErrors = {};
        for (const [key, messages] of Object.entries(error.fieldErrors)) {
          const name = key.split(".").at(-1)?.toLowerCase() ?? key.toLowerCase();
          const field = knownFields.find((candidate) => candidate.toLowerCase() === name);
          if (field) fieldErrors[field] = messages[0] ?? error.message;
        }
        setErrors((current) => ({ ...current, ...fieldErrors }));
      }
      toast.error(message);
    } finally {
      setSaving(false);
    }
  };

  if (loading) {
    return (
      <div className="space-y-6">
        <PageHeader
          eyebrow={t("roles.enterprise.label")}
          title={t("pages.enterpriseSettings")}
          subtitle={t("enterprise.settings.subtitle")}
        />
        <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
          {Array.from({ length: 3 }).map((_, index) => (
            <div key={index} className="panel space-y-3 p-4">
              <Skeleton className="h-4 w-28" />
              <Skeleton className="h-7 w-20" />
            </div>
          ))}
        </div>
        <div className="panel space-y-4 p-5">
          <Skeleton className="h-5 w-40" />
          <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
            {Array.from({ length: 4 }).map((_, index) => (
              <div key={index} className="space-y-2">
                <Skeleton className="h-4 w-36" />
                <Skeleton className="h-9 w-full" />
              </div>
            ))}
          </div>
        </div>
      </div>
    );
  }

  if (loadError) {
    return (
      <div className="space-y-6">
        <PageHeader eyebrow={t("roles.enterprise.label")} title={t("pages.enterpriseSettings")} subtitle={t("enterprise.settings.subtitle")} />
        <div role="alert" className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div><p className="text-sm font-medium text-foreground">{t("enterprise.settings.unableToLoad")}</p><p className="mt-1 text-xs text-muted-foreground">{loadError}</p></div>
          <Button type="button" variant="outline" size="sm" onClick={() => { setLoading(true); setReloadTick((tick) => tick + 1); }}><RefreshCw className="mr-1.5 size-3.5" />{t("common.retry")}</Button>
        </div>
      </div>
    );
  }

  return (
    <form onSubmit={handleSave} noValidate className="space-y-6">
      <PageHeader
        eyebrow={t("roles.enterprise.label")}
        title={t("pages.enterpriseSettings")}
        subtitle={t("enterprise.settings.subtitle")}
      />

      {saveError && <div role="alert" className="rounded-xl border border-destructive/25 bg-destructive-soft/40 p-4 text-sm text-destructive">{saveError}</div>}

      {/* Summary cards */}
      <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
        <StatCard
          label={t("enterprise.settings.dataRetentionLabel")}
          value={formatLocalizedNumber(settings.dataRetentionPeriod, undefined, i18n.language)}
          unit={t("common.days")}
          icon={Database}
        />

        <StatCard
          label={t("enterprise.settings.autoLogoutLabel")}
          value={formatLocalizedNumber(settings.autoLogoutTimer, undefined, i18n.language)}
          unit={t("common.minutes")}
          icon={Clock}
        />

        <StatCard
          label={t("enterprise.settings.auditLogRetentionLabel")}
          value={formatLocalizedNumber(settings.auditLogRetention, undefined, i18n.language)}
          unit={t("common.days")}
          icon={ShieldCheck}
        />
      </div>

      {/* Section 1: Data Retention Period (§3.8) */}
      <ChartCard
        title={t("enterprise.settings.dataRetentionLabel")}
        description={t("enterprise.settings.dataRetentionDesc")}
      >
        <div className="max-w-md space-y-2">
          <Label htmlFor="dataRetentionPeriod">
            {t("enterprise.settings.dataRetentionFieldLabel")}
          </Label>

          <Input
            id="dataRetentionPeriod"
            type="number"
            min={1}
            max={3650}
            value={settings.dataRetentionPeriod}
            error={errors.dataRetentionPeriod}
            onChange={(e) =>
              handleChange("dataRetentionPeriod", Number(e.target.value))
            }
          />

          {errors.dataRetentionPeriod ? (
            <p className="text-xs text-destructive">
              {errors.dataRetentionPeriod}
            </p>
          ) : (
            <p className="text-xs text-muted-foreground">
              {t("enterprise.settings.allowedRangeDays", {
                min: formatLocalizedNumber(1, undefined, i18n.language),
                max: formatLocalizedNumber(3650, undefined, i18n.language),
              })}
            </p>
          )}
        </div>
      </ChartCard>

      {/* Section 2: Policies & Rules (§3.8) */}
      <ChartCard
        title={t("enterprise.settings.policiesTitle")}
        description={t("enterprise.settings.policiesDesc")}
      >
        <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
          <div className="space-y-2">
            <Label htmlFor="autoLogoutTimer">
              {t("enterprise.settings.autoLogoutFieldLabel")}
            </Label>

            <Input
              id="autoLogoutTimer"
              type="number"
              min={5}
              max={1440}
              value={settings.autoLogoutTimer}
              error={errors.autoLogoutTimer}
              onChange={(e) =>
                handleChange("autoLogoutTimer", Number(e.target.value))
              }
            />

            {errors.autoLogoutTimer && (
              <p className="text-xs text-destructive">
                {errors.autoLogoutTimer}
              </p>
            )}
          </div>

          <div className="space-y-2">
            <Label htmlFor="auditLogRetention">
              {t("enterprise.settings.auditLogRetentionFieldLabel")}
            </Label>

            <Input
              id="auditLogRetention"
              type="number"
            min={1}
              max={3650}
              value={settings.auditLogRetention}
              error={errors.auditLogRetention}
              onChange={(e) =>
                handleChange("auditLogRetention", Number(e.target.value))
              }
            />

            {errors.auditLogRetention && (
              <p className="text-xs text-destructive">
                {errors.auditLogRetention}
              </p>
            )}
          </div>
        </div>
      </ChartCard>

      {/* Section 3: Localisation (§3.8) */}
      <ChartCard
        title={t("enterprise.settings.localisationTitle")}
        description={t("enterprise.settings.localisationDesc")}
      >
        <div className="grid grid-cols-1 gap-6 md:grid-cols-3">
          <div className="space-y-2">
            <Label htmlFor="timeZone">{t("enterprise.settings.timeZone")}</Label>

            <Select
              value={settings.timeZone}
              onValueChange={(value) => handleChange("timeZone", value)}
            >
              <SelectTrigger id="timeZone">
                <SelectValue placeholder={t("enterprise.settings.selectTimeZone")} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="Asia/Kolkata">
                  Asia/Kolkata (India)
                </SelectItem>
                <SelectItem value="UTC">UTC</SelectItem>
                <SelectItem value="Asia/Dubai">Asia/Dubai</SelectItem>
                <SelectItem value="Europe/London">Europe/London</SelectItem>
                <SelectItem value="America/New_York">
                  America/New_York
                </SelectItem>
                <SelectItem value="Asia/Singapore">Asia/Singapore</SelectItem>
              </SelectContent>
            </Select>
          </div>

          <div className="space-y-2">
            <Label htmlFor="defaultLanguage">{t("enterprise.settings.defaultLanguage")}</Label>

            <Select
              value={settings.defaultLanguage}
              onValueChange={(value) => handleChange("defaultLanguage", value)}
            >
              <SelectTrigger id="defaultLanguage">
                <SelectValue placeholder={t("header.selectLanguage")} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="English">{t("header.languages.EN")}</SelectItem>
                <SelectItem value="Hindi">{t("header.languages.HI")}</SelectItem>
                <SelectItem value="Kannada">{t("header.languages.KN")}</SelectItem>
                <SelectItem value="Tamil">{t("enterprise.settings.languages.tamil")}</SelectItem>
                <SelectItem value="Telugu">{t("enterprise.settings.languages.telugu")}</SelectItem>
              </SelectContent>
            </Select>
          </div>

          <div className="space-y-2">
            <Label htmlFor="currency">{t("enterprise.settings.currency")}</Label>

            <Select
              value={settings.currency}
              onValueChange={(value) => handleChange("currency", value)}
            >
              <SelectTrigger id="currency">
                <SelectValue placeholder={t("enterprise.settings.selectCurrency")} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="INR">{t("enterprise.settings.currencies.inr")}</SelectItem>
                <SelectItem value="USD">{t("enterprise.settings.currencies.usd")}</SelectItem>
                <SelectItem value="EUR">{t("enterprise.settings.currencies.eur")}</SelectItem>
                <SelectItem value="GBP">{t("enterprise.settings.currencies.gbp")}</SelectItem>
                <SelectItem value="AED">{t("enterprise.settings.currencies.aed")}</SelectItem>
              </SelectContent>
            </Select>
          </div>
        </div>
      </ChartCard>

      {/* Section 4: Notification Defaults (§3.8) */}
      <ChartCard
        title={t("enterprise.settings.notificationDefaultsTitle")}
        description={t("enterprise.settings.notificationDefaultsDesc")}
      >
        <div className="space-y-4">
          <div className="flex items-center justify-between gap-4 rounded-xl border border-border bg-surface/50 p-4">
            <div>
              <Label
                htmlFor="emailNotifications"
                className="text-[13.5px] font-medium text-foreground"
              >
                {t("profile.emailNotifications")}
              </Label>

              <p className="mt-0.5 text-xs text-muted-foreground">
                {t("enterprise.settings.emailNotificationsHelp")}
              </p>
            </div>

            <Switch
              id="emailNotifications"
              checked={settings.emailNotifications}
              onCheckedChange={(checked) =>
                handleChange("emailNotifications", checked)
              }
            />
          </div>

          <div className="flex items-center justify-between gap-4 rounded-xl border border-border bg-surface/50 p-4">
            <div>
              <Label
                htmlFor="smsNotifications"
                className="text-[13.5px] font-medium text-foreground"
              >
                {t("profile.smsNotifications")}
              </Label>

              <p className="mt-0.5 text-xs text-muted-foreground">
                {t("enterprise.settings.smsNotificationsHelp")}
              </p>
            </div>

            <Switch
              id="smsNotifications"
              checked={settings.smsNotifications}
              onCheckedChange={(checked) =>
                handleChange("smsNotifications", checked)
              }
            />
          </div>
        </div>
      </ChartCard>

      <div className="flex flex-wrap items-center justify-end gap-3">
        <Button type="submit" disabled={saving}>
          <Save className="mr-1.5 size-3.5" />
          {saving ? t("common.saving") : t("common.saveSettings")}
        </Button>
      </div>
    </form>
  );
}
