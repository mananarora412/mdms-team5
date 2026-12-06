import { useEffect, useState, type FormEvent } from "react";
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
  const [settings, setSettings] =
    useState<EnterpriseSettingsData>(defaultSettings);

  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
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
        setLoadError(error instanceof Error ? error.message : "Failed to load enterprise settings.");
      } finally {
        setLoading(false);
      }
    };

    loadSettings();
  }, [reloadTick]);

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
      nextErrors.dataRetentionPeriod =
        "Data retention must be between 1 and 3,650 days.";
    }

    if (
      !Number.isInteger(settings.autoLogoutTimer) ||
      settings.autoLogoutTimer < 5 ||
      settings.autoLogoutTimer > 1440
    ) {
      nextErrors.autoLogoutTimer =
        "Auto-logout timer must be between 5 and 1,440 minutes.";
    }

    if (
      !Number.isInteger(settings.auditLogRetention) ||
      settings.auditLogRetention < 1 ||
      settings.auditLogRetention > 3650
    ) {
      nextErrors.auditLogRetention =
        "Audit log retention must be between 1 and 3,650 days.";
    }

    setErrors(nextErrors);
    return Object.keys(nextErrors).length === 0;
  };

  const handleSave = async (event: FormEvent) => {
    event.preventDefault();
    if (!validate()) {
      toast.error("Please fix the highlighted validation errors.");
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
      toast.success("Enterprise settings saved.");
    } catch (error: unknown) {
      const message = error instanceof Error ? error.message : "Could not save enterprise settings.";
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
          eyebrow="Enterprise"
          title="Enterprise Settings"
          subtitle="Configure organization-wide retention, policies, localisation, and notification defaults."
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
        <PageHeader eyebrow="Enterprise" title="Enterprise Settings" subtitle="Configure organization-wide retention, policies, localisation, and notification defaults." />
        <div role="alert" className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div><p className="text-sm font-medium text-foreground">Settings could not be loaded</p><p className="mt-1 text-xs text-muted-foreground">{loadError}</p></div>
          <Button type="button" variant="outline" size="sm" onClick={() => { setLoading(true); setReloadTick((tick) => tick + 1); }}><RefreshCw className="mr-1.5 size-3.5" />Retry</Button>
        </div>
      </div>
    );
  }

  return (
    <form onSubmit={handleSave} noValidate className="space-y-6">
      <PageHeader
        eyebrow="Enterprise"
        title="Enterprise Settings"
        subtitle="Configure organization-wide retention, policies, localisation, and notification defaults."
      />

      {saveError && <div role="alert" className="rounded-xl border border-destructive/25 bg-destructive-soft/40 p-4 text-sm text-destructive">{saveError}</div>}

      {/* Summary cards */}
      <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
        <StatCard
          label="Data Retention"
          value={settings.dataRetentionPeriod}
          unit="days"
          icon={Database}
        />

        <StatCard
          label="Auto Logout"
          value={settings.autoLogoutTimer}
          unit="minutes"
          icon={Clock}
        />

        <StatCard
          label="Audit Log Retention"
          value={settings.auditLogRetention}
          unit="days"
          icon={ShieldCheck}
        />
      </div>

      {/* Section 1: Data Retention Period (§3.8) */}
      <ChartCard
        title="Data Retention"
        description="Define how long meter telemetry and consumption records are retained."
      >
        <div className="max-w-md space-y-2">
          <Label htmlFor="dataRetentionPeriod">
            Meter Data Retention Period (Days)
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
              Allowed range: 1 to 3,650 days.
            </p>
          )}
        </div>
      </ChartCard>

      {/* Section 2: Policies & Rules (§3.8) */}
      <ChartCard
        title="Policies & Rules"
        description="Configure session timeout and audit-log retention policies."
      >
        <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
          <div className="space-y-2">
            <Label htmlFor="autoLogoutTimer">
              Auto-Logout Timer (Minutes)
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
              Audit-Log Retention (Days)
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
        title="Localisation"
        description="Set default regional time zone, language, and billing currency."
      >
        <div className="grid grid-cols-1 gap-6 md:grid-cols-3">
          <div className="space-y-2">
            <Label htmlFor="timeZone">Time Zone</Label>

            <Select
              value={settings.timeZone}
              onValueChange={(value) => handleChange("timeZone", value)}
            >
              <SelectTrigger id="timeZone">
                <SelectValue placeholder="Select time zone" />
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
            <Label htmlFor="defaultLanguage">Default Language</Label>

            <Select
              value={settings.defaultLanguage}
              onValueChange={(value) => handleChange("defaultLanguage", value)}
            >
              <SelectTrigger id="defaultLanguage">
                <SelectValue placeholder="Select language" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="English">English</SelectItem>
                <SelectItem value="Hindi">Hindi</SelectItem>
                <SelectItem value="Kannada">Kannada</SelectItem>
                <SelectItem value="Tamil">Tamil</SelectItem>
                <SelectItem value="Telugu">Telugu</SelectItem>
              </SelectContent>
            </Select>
          </div>

          <div className="space-y-2">
            <Label htmlFor="currency">Currency</Label>

            <Select
              value={settings.currency}
              onValueChange={(value) => handleChange("currency", value)}
            >
              <SelectTrigger id="currency">
                <SelectValue placeholder="Select currency" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="INR">INR - Indian Rupee</SelectItem>
                <SelectItem value="USD">USD - US Dollar</SelectItem>
                <SelectItem value="EUR">EUR - Euro</SelectItem>
                <SelectItem value="GBP">GBP - British Pound</SelectItem>
                <SelectItem value="AED">AED - UAE Dirham</SelectItem>
              </SelectContent>
            </Select>
          </div>
        </div>
      </ChartCard>

      {/* Section 4: Notification Defaults (§3.8) */}
      <ChartCard
        title="Notification Defaults"
        description="Choose default organization-wide notification channels."
      >
        <div className="space-y-4">
          <div className="flex items-center justify-between gap-4 rounded-xl border border-border bg-surface/50 p-4">
            <div>
              <Label
                htmlFor="emailNotifications"
                className="text-[13.5px] font-medium text-foreground"
              >
                Email Notifications
              </Label>

              <p className="mt-0.5 text-xs text-muted-foreground">
                Receive enterprise notifications through email.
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
                SMS Notifications
              </Label>

              <p className="mt-0.5 text-xs text-muted-foreground">
                Receive enterprise notifications through SMS.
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

      <div className="flex flex-wrap items-center justify-between gap-3">
        <p className="text-xs text-muted-foreground">Settings are saved as organisation defaults. The auto-logout value is stored; enforcement is not part of this task.</p>
        <Button type="submit" disabled={saving || loading}>
          <Save className="mr-1.5 size-3.5" />
          {saving ? "Saving…" : "Save settings"}
        </Button>
      </div>
    </form>
  );
}
