import { Fragment, useEffect, useMemo, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Clock, Database, RefreshCw, Save, ShieldCheck } from "lucide-react";
import {
  Button,
  ChartCard,
  Checkbox,
  ConfirmDialog,
  Input,
  Label,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Skeleton,
  StatusBadge,
  StatCard,
  Switch,
  toast,
} from "../../../shared/components";
import { formatLocalizedCurrency, formatLocalizedDateTime, formatLocalizedNumber } from "../../../shared/i18n/format";
import { useAuth } from "../../auth/context/useAuth";
import {
  getEnterpriseSettings,
  updateEnterpriseSettings,
  updateEnterpriseTariff,
  runEnterpriseRetention,
  type RetentionRunResult,
} from "../services/enterpriseSettingsService";
import { getRolePermissionMatrix, updateRolePermissionMatrix, type RolePermissionMatrix } from "../services/enterprisePermissionsService";
import type { EnterpriseSettingsData, SettingsErrors } from "../types/EnterpriseSettings";
import { isApiError } from "../../../shared/types/api";
import { PermissionButton } from "../../../shared/components/PermissionButton";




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
  tariffMode: "Slab",
  fixedTariffRate: 5,
  dateFormat: "dd/MM/yyyy",
  lastRetentionRunAtUtc: null,
  lastRetentionSummary: null,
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
  const [tariffDraft, setTariffDraft] = useState<{ tariffMode: "Slab" | "Fixed"; fixedTariffRate: number }>({ tariffMode: defaultSettings.tariffMode, fixedTariffRate: defaultSettings.fixedTariffRate });
  const [tariffSaved, setTariffSaved] = useState(tariffDraft);
  const [tariffSaving, setTariffSaving] = useState(false);
  const [tariffError, setTariffError] = useState<string | null>(null);
  const [permissionMatrix, setPermissionMatrix] = useState<RolePermissionMatrix | null>(null);
  const [permissionDraft, setPermissionDraft] = useState<Record<string, boolean>>({});
  const [permissionLoading, setPermissionLoading] = useState(true);
  const [permissionSaving, setPermissionSaving] = useState(false);
  const [permissionError, setPermissionError] = useState<string | null>(null);
  const [retentionResult, setRetentionResult] = useState<RetentionRunResult | null>(null);
  const [retentionLoading, setRetentionLoading] = useState(false);
  const [retentionError, setRetentionError] = useState<string | null>(null);
  const [retentionConfirmOpen, setRetentionConfirmOpen] = useState(false);
  const permissionDirty = Boolean(permissionMatrix?.permissions.some((item) => item.isEditable && permissionDraft[`${item.roleName}:${item.permissionKey}`] !== item.isGranted));

  useEffect(() => {
    const loadSettings = async () => {
      try {
        setLoading(true);
        setLoadError(null);
        const data = await getEnterpriseSettings();
        setSettings({ ...defaultSettings, ...data });
        const tariff = { tariffMode: data.tariffMode, fixedTariffRate: data.fixedTariffRate };
        setTariffDraft(tariff);
        setTariffSaved(tariff);
      } catch (error) {
        console.error("Failed to load enterprise settings:", error);
        setLoadError(error instanceof Error ? error.message : t("enterprise.settings.loadError"));
      } finally {
        setLoading(false);
      }
    };

    loadSettings();
  }, [reloadTick, t]);

  useEffect(() => {
    let active = true;
    void getRolePermissionMatrix().then((matrix) => {
      if (!active) return;
      setPermissionMatrix(matrix);
      setPermissionDraft(Object.fromEntries(matrix.permissions.map((item) => [`${item.roleName}:${item.permissionKey}`, item.isGranted])));
      setPermissionError(null);
    }).catch((error: unknown) => {
      if (active) setPermissionError(error instanceof Error ? error.message : t("enterprise.settings.permissionsLoadError"));
    }).finally(() => { if (active) setPermissionLoading(false); });
    return () => { active = false; };
  }, [reloadTick, t]);

  const handleChange = (
    field: keyof EnterpriseSettingsData,
    value: string | number | boolean,
  ) => {
    if (field === "dataRetentionPeriod" || field === "auditLogRetention") {
      setRetentionResult(null);
      setRetentionError(null);
    }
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
      setRetentionResult(null);
      const tariff = { tariffMode: updated.tariffMode, fixedTariffRate: updated.fixedTariffRate };
      setTariffDraft(tariff);
      setTariffSaved(tariff);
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

  const previewRetention = async () => {
    if (retentionLoading) return;
    setRetentionLoading(true);
    setRetentionError(null);
    try {
      const result = await runEnterpriseRetention(true);
      setRetentionResult(result);
      toast.success("Retention preview completed. No records were changed.");
    } catch (error) {
      const message = error instanceof Error ? error.message : "Unable to preview retention cleanup.";
      setRetentionError(message);
      toast.error(message);
    } finally {
      setRetentionLoading(false);
    }
  };

  const executeRetention = async () => {
    if (retentionLoading) return;
    setRetentionLoading(true);
    setRetentionError(null);
    try {
      const result = await runEnterpriseRetention(false);
      setRetentionResult(result);
      setSettings((current) => ({ ...current, lastRetentionRunAtUtc: result.executedAtUtc, lastRetentionSummary: result.summary }));
      setRetentionConfirmOpen(false);
      toast.success(result.summary);
    } catch (error) {
      const message = error instanceof Error ? error.message : "Unable to run retention cleanup.";
      setRetentionError(message);
      toast.error(message);
    } finally {
      setRetentionLoading(false);
    }
  };

  const saveTariff = async () => {
    if (tariffSaving) return;
    if (!Number.isFinite(tariffDraft.fixedTariffRate) || tariffDraft.fixedTariffRate < 0.01 || tariffDraft.fixedTariffRate > 1000) {
      setTariffError(t("enterprise.settings.fixedRateRange"));
      return;
    }
    setTariffSaving(true); setTariffError(null);
    try {
      const updated = await updateEnterpriseTariff(tariffDraft);
      const next = { tariffMode: updated.tariffMode, fixedTariffRate: updated.fixedTariffRate };
      setTariffDraft(next); setTariffSaved(next); setSettings((current) => ({ ...current, ...next }));
      toast.success(t("enterprise.settings.tariffSaved"));
    } catch (error) { const fields = isApiError(error) ? Object.values(error.fieldErrors).flat().join(" ") : ""; const message = [error instanceof Error ? error.message : t("enterprise.settings.tariffSaveError"), fields].filter(Boolean).join(" "); setTariffError(message); toast.error(message); }
    finally { setTariffSaving(false); }
  };

  const savePermissions = async () => {
    if (!permissionMatrix || !permissionDirty || permissionSaving) return;
    const changes = permissionMatrix.permissions.filter((item) => item.isEditable && permissionDraft[`${item.roleName}:${item.permissionKey}`] !== item.isGranted)
      .map((item) => ({ roleName: item.roleName, permissionKey: item.permissionKey, isGranted: permissionDraft[`${item.roleName}:${item.permissionKey}`] }));
    if (!changes.length) return;
    setPermissionSaving(true); setPermissionError(null);
    try {
      const updated = await updateRolePermissionMatrix(changes);
      setPermissionMatrix(updated);
      setPermissionDraft(Object.fromEntries(updated.permissions.map((item) => [`${item.roleName}:${item.permissionKey}`, item.isGranted])));
      await refreshSession();
      toast.success(t("enterprise.settings.permissionsSaved"));
    } catch (error) { const fields = isApiError(error) ? Object.values(error.fieldErrors).flat().join(" ") : ""; const message = [error instanceof Error ? error.message : t("enterprise.settings.permissionsSaveError"), fields].filter(Boolean).join(" "); setPermissionError(message); toast.error(message); }
    finally { setPermissionSaving(false); }
  };

  const tariffDirty = tariffDraft.tariffMode !== tariffSaved.tariffMode || tariffDraft.fixedTariffRate !== tariffSaved.fixedTariffRate;
  const permissionGroups = useMemo(() => {
    const grouped = new Map<string, NonNullable<typeof permissionMatrix>["catalog"]>();
    permissionMatrix?.catalog.forEach((definition) => {
      const group = grouped.get(definition.category) ?? [];
      group.push(definition);
      grouped.set(definition.category, group);
    });
    return [...grouped.entries()];
  }, [permissionMatrix]);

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

      <ChartCard
        title={t("enterprise.settings.billingTariffTitle")}
        description={t("enterprise.settings.billingTariffDescription")}
      >
        <div className="space-y-5">
          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="enterprise-tariff-mode">{t("enterprise.settings.tariffMode")}</Label>
              <Select value={tariffDraft.tariffMode} onValueChange={(value) => setTariffDraft((current) => ({ ...current, tariffMode: value as "Slab" | "Fixed" }))}>
                <SelectTrigger id="enterprise-tariff-mode"><SelectValue /></SelectTrigger>
                <SelectContent><SelectItem value="Slab">{t("enterprise.settings.slabMode")}</SelectItem><SelectItem value="Fixed">{t("enterprise.settings.fixedMode")}</SelectItem></SelectContent>
              </Select>
              <p className="text-xs text-muted-foreground">{t("enterprise.settings.activeTariff", { mode: t(tariffDraft.tariffMode === "Slab" ? "enterprise.settings.slabMode" : "enterprise.settings.fixedMode") })}</p>
            </div>
            {tariffDraft.tariffMode === "Fixed" && <div className="space-y-1.5">
              <Label htmlFor="enterprise-fixed-rate">{t("enterprise.settings.fixedRate")}</Label>
              <Input id="enterprise-fixed-rate" type="number" min="0.01" max="1000" step="0.01" value={tariffDraft.fixedTariffRate} onChange={(event) => setTariffDraft((current) => ({ ...current, fixedTariffRate: Number(event.target.value) }))} error={tariffError ?? undefined} />
              <p className="text-xs text-muted-foreground">{t("enterprise.settings.fixedRateRange")}</p>
            </div>}
          </div>
          {tariffDraft.tariffMode === "Slab" ? <div className="rounded-lg bg-muted/40 p-4">
            <h3 className="text-sm font-semibold text-foreground">{t("enterprise.settings.officialSlabStructure")}</h3>
            <div className="mt-3 grid gap-2 text-sm sm:grid-cols-2">
              <p>0–100 kWh: {formatLocalizedCurrency(3.5, "INR", i18n.language)} / kWh</p><p>101–200 kWh: {formatLocalizedCurrency(4.8, "INR", i18n.language)} / kWh</p><p>&gt;200 kWh: {formatLocalizedCurrency(6, "INR", i18n.language)} / kWh</p><p>{t("enterprise.settings.fixedMonthlyCharge")}: {formatLocalizedCurrency(50, "INR", i18n.language)}</p><p>{t("enterprise.settings.electricityTax")}: 5%</p><p>{t("enterprise.settings.dueDateRule")}: 12th of the following month</p><p>{t("enterprise.settings.lateFeeRule")}: {formatLocalizedCurrency(25, "INR", i18n.language)} after due date</p>
            </div>
          </div> : null}
          <p className="text-xs text-muted-foreground">{t("enterprise.settings.tariffHistoryNote")}</p>
          {tariffError && <p role="alert" className="text-sm text-destructive">{tariffError}</p>}
          <div className="flex justify-end gap-2"><Button type="button" variant="outline" disabled={!tariffDirty || tariffSaving} onClick={() => { setTariffDraft(tariffSaved); setTariffError(null); }}>{t("common.cancel")}</Button><PermissionButton permission="billing.tariff.manage" type="button" disabled={!tariffDirty || tariffSaving} onClick={() => void saveTariff()}>{tariffSaving ? t("common.saving") : t("common.saveChanges")}</PermissionButton></div>
        </div>
      </ChartCard>

      <ChartCard title={t("enterprise.settings.rolePermissionsTitle")} description={t("enterprise.settings.rolePermissionsDescription")}>
        {permissionLoading ? <div className="space-y-3"><Skeleton className="h-8 w-full" /><Skeleton className="h-32 w-full" /></div>
          : permissionError && !permissionMatrix ? <div role="alert" className="flex flex-wrap items-center justify-between gap-3 text-sm text-destructive"><span>{permissionError}</span><Button variant="outline" size="sm" onClick={() => setReloadTick((tick) => tick + 1)}>{t("common.retry")}</Button></div>
          : permissionMatrix && <div className="space-y-4">
            {permissionError && <p role="alert" className="text-sm text-destructive">{permissionError}</p>}
            <div className="overflow-x-auto rounded-lg border border-border">
              <table className="w-full min-w-[680px] text-left text-sm">
                <thead className="bg-muted/50"><tr><th className="p-3">{t("enterprise.settings.permission")}</th>{permissionMatrix.roles.map((role) => <th key={role} className="p-3 text-center">{role}</th>)}</tr></thead>
                <tbody className="divide-y divide-border">{permissionGroups.map(([category, definitions]) => <Fragment key={category}>
                  <tr key={`${category}-category`} className="bg-muted/30"><th colSpan={permissionMatrix.roles.length + 1} className="px-3 py-2 text-xs font-semibold uppercase tracking-wide text-muted-foreground">{category}</th></tr>
                  {definitions.map((definition) => <tr key={definition.permissionKey}>
                    <th className="p-3 font-medium"><span>{definition.displayName}</span><p className="mt-0.5 text-xs font-normal text-muted-foreground">{definition.description}</p></th>
                    {permissionMatrix.roles.map((role) => {
                      const item = permissionMatrix.permissions.find((entry) => entry.roleName === role && entry.permissionKey === definition.permissionKey);
                      if (!item) return <td key={role} className="p-3 text-center text-muted-foreground">—</td>;
                      const key = `${role}:${definition.permissionKey}`;
                      return <td key={role} className="p-3 text-center" title={item.protectionReason ?? (item.isEditable ? "" : t("enterprise.settings.permissionLocked"))}>
                        <div className="inline-flex flex-col items-center gap-1"><Checkbox aria-label={`${definition.displayName}: ${role}`} checked={permissionDraft[key] ?? item.isGranted} disabled={!item.isEditable || permissionSaving} onCheckedChange={(checked) => setPermissionDraft((current) => ({ ...current, [key]: checked === true }))} />{!item.isEditable && <span className="text-[10px] text-muted-foreground">{t("enterprise.settings.protected")}</span>}</div>
                      </td>;
                    })}
                  </tr>)}
                </Fragment>)}</tbody>
              </table>
            </div>
            <div className="flex flex-wrap items-center justify-end gap-2"><Button type="button" variant="outline" disabled={!permissionDirty || permissionSaving} onClick={() => { setPermissionDraft(Object.fromEntries(permissionMatrix.permissions.map((item) => [`${item.roleName}:${item.permissionKey}`, item.isGranted]))); setPermissionError(null); }}>{t("common.cancel")}</Button><PermissionButton permission="permissions.manage" type="button" disabled={!permissionDirty || permissionSaving} onClick={() => void savePermissions()}>{permissionSaving ? t("common.saving") : t("common.saveChanges")}</PermissionButton></div>
          </div>}
      </ChartCard>

      <ChartCard title={t("enterprise.settings.retentionOperationsTitle")} description={t("enterprise.settings.retentionOperationsDescription")}>
        <p className="text-sm text-muted-foreground">Retention runs use the saved data-retention and audit-log-retention periods above. Preview is read-only. Cleanup permanently deletes eligible old meter readings and audit logs; financial records, unbilled periods, billing boundaries, and required latest readings are preserved.</p>
        {settings.lastRetentionSummary && <p className="mt-3 rounded-lg bg-muted/40 p-3 text-sm" role="status">{settings.lastRetentionSummary}</p>}
        {settings.lastRetentionRunAtUtc && <p className="mt-2 text-xs text-muted-foreground">{t("enterprise.settings.lastRetentionRun", { date: formatLocalizedDateTime(settings.lastRetentionRunAtUtc, { dateStyle: "medium", timeStyle: "short" }, i18n.language) })}</p>}
        {retentionError && <p className="mt-3 text-sm text-destructive" role="alert">{retentionError}</p>}
        <div className="mt-4 flex flex-wrap items-center gap-2">
          <PermissionButton permission="retention.execute" type="button" variant="outline" disabled={retentionLoading} onClick={() => void previewRetention()}>{retentionLoading ? "Working…" : "Preview cleanup"}</PermissionButton>
          {retentionResult?.dryRun && <PermissionButton permission="retention.execute" type="button" variant="destructive" disabled={retentionLoading} onClick={() => setRetentionConfirmOpen(true)}>Run cleanup</PermissionButton>}
        </div>
        {retentionResult && <div className="mt-4 space-y-3 rounded-lg border border-border p-4" role="status" aria-live="polite">
          <div className="flex flex-wrap items-center justify-between gap-2"><h3 className="text-sm font-semibold">{retentionResult.dryRun ? "Read-only cleanup preview" : "Cleanup completed"}</h3><StatusBadge status={retentionResult.dryRun ? "Preview" : "Completed"} tone={retentionResult.dryRun ? "warning" : "success"} /></div>
          <p className="text-sm text-muted-foreground">{retentionResult.summary}</p>
          <dl className="grid gap-3 text-sm sm:grid-cols-2 xl:grid-cols-4">
            <div><dt className="text-xs text-muted-foreground">Eligible meter readings</dt><dd className="font-medium">{formatLocalizedNumber(retentionResult.readingsAffected, undefined, i18n.language)}</dd></div>
            <div><dt className="text-xs text-muted-foreground">Eligible audit logs</dt><dd className="font-medium">{formatLocalizedNumber(retentionResult.auditLogsAffected, undefined, i18n.language)}</dd></div>
            <div><dt className="text-xs text-muted-foreground">Readings preserved for billing</dt><dd className="font-medium">{formatLocalizedNumber(retentionResult.readingsPreservedForBilling, undefined, i18n.language)}</dd></div>
            <div><dt className="text-xs text-muted-foreground">Retention periods</dt><dd className="font-medium">Data {retentionResult.dataRetentionDays ?? settings.dataRetentionPeriod} days · Audit {retentionResult.auditLogRetentionDays ?? settings.auditLogRetention} days</dd></div>
            {retentionResult.dataRetentionCutoffUtc && <div><dt className="text-xs text-muted-foreground">Meter data cutoff (UTC)</dt><dd className="font-medium">{formatLocalizedDateTime(retentionResult.dataRetentionCutoffUtc, { dateStyle: "medium", timeStyle: "short", timeZone: "UTC" }, i18n.language)}</dd></div>}
            {retentionResult.auditLogRetentionCutoffUtc && <div><dt className="text-xs text-muted-foreground">Audit log cutoff (UTC)</dt><dd className="font-medium">{formatLocalizedDateTime(retentionResult.auditLogRetentionCutoffUtc, { dateStyle: "medium", timeStyle: "short", timeZone: "UTC" }, i18n.language)}</dd></div>}
            <div><dt className="text-xs text-muted-foreground">{retentionResult.dryRun ? "Previewed" : "Executed"}</dt><dd className="font-medium">{formatLocalizedDateTime(retentionResult.executedAtUtc, { dateStyle: "medium", timeStyle: "short", timeZone: "UTC" }, i18n.language)}</dd></div>
          </dl>
        </div>}
      </ChartCard>

      <ConfirmDialog
        open={retentionConfirmOpen}
        onOpenChange={(open) => { if (!retentionLoading) setRetentionConfirmOpen(open); }}
        title="Run retention cleanup?"
        description={retentionResult ? `This permanently deletes up to ${retentionResult.readingsAffected} eligible meter readings and ${retentionResult.auditLogsAffected} eligible audit logs, based on the saved retention settings. Financial records and protected billing readings are preserved. This action cannot be undone.` : "This permanently deletes eligible old meter readings and audit logs. This action cannot be undone."}
        confirmText={retentionLoading ? "Running cleanup…" : "Delete eligible records"}
        variant="destructive"
        loading={retentionLoading}
        onConfirm={() => void executeRetention()}
      />

      <div className="flex flex-wrap items-center justify-end gap-3">
        <PermissionButton permission="policies.manage" type="submit" disabled={saving}>
          <Save className="mr-1.5 size-3.5" />
          {saving ? t("common.saving") : t("common.saveSettings")}
        </PermissionButton>
      </div>
    </form>
  );
}
