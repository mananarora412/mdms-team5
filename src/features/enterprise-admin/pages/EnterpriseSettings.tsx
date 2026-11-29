import { useEffect, useState } from "react";
import { Clock, Database, Save, ShieldCheck } from "lucide-react";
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
} from "../../../shared/components";
import { enterpriseAdminService } from "../services/enterpriseAdminService";

interface EnterpriseSettingsData {
  id: string;
  settingId: number;
  dataRetentionPeriod: number;
  autoLogoutTimer: number;
  auditLogRetention: number;
  timeZone: string;
  defaultLanguage: string;
  currency: string;
  emailNotifications: boolean;
  smsNotifications: boolean;
  updatedAt: string;
}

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
  const [saving, setSaving] = useState(false);
  const [successMessage, setSuccessMessage] = useState("");
  const [errorMessage, setErrorMessage] = useState("");

  useEffect(() => {
    const loadSettings = async () => {
      try {
        setLoading(true);

        const response =
          await enterpriseAdminService.getEnterpriseSettings();

        const data = Array.isArray(response.data)
          ? response.data[0]
          : response.data;

        if (data) {
          setSettings({
            ...defaultSettings,
            ...data,
          });
        }
      } catch (error) {
        console.error("Failed to load enterprise settings:", error);
        setErrorMessage("Failed to load settings from the server.");
      } finally {
        setLoading(false);
      }
    };

    loadSettings();
  }, []);

  const handleChange = (
    field: keyof EnterpriseSettingsData,
    value: string | number | boolean
  ) => {
    setSettings((previous) => ({
      ...previous,
      [field]: value,
    }));

    setSuccessMessage("");
    setErrorMessage("");
  };

  const handleSave = async () => {
    try {
      setSaving(true);
      setSuccessMessage("");
      setErrorMessage("");

      const updatedSettings = {
        ...settings,
        updatedAt: new Date().toISOString().slice(0, 19),
      };

      await enterpriseAdminService.updateEnterpriseSettings(
        settings.id,
        updatedSettings
      );

      setSettings(updatedSettings);
      setSuccessMessage("Enterprise settings saved successfully!");
    } catch (error) {
      console.error("Failed to save enterprise settings:", error);
      setErrorMessage("Failed to save settings. Please try again.");
    } finally {
      setSaving(false);
    }
  };

  if (loading) {
    return (
      <div className="space-y-6">
        <PageHeader
          title="Enterprise Settings"
          subtitle="Configure organization-wide settings and preferences."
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
            {Array.from({ length: 6 }).map((_, index) => (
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

  return (
    <div className="space-y-6">
      <PageHeader
        title="Enterprise Settings"
        subtitle="Configure organization-wide settings and preferences."
      />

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

      {/* General settings */}
      <ChartCard
        title="General Settings"
        description="Configure the default preferences for your enterprise."
      >
        <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
          {/* Data retention */}
          <div className="space-y-2">
            <Label htmlFor="dataRetentionPeriod">
              Data Retention Period (Days)
            </Label>

            <Input
              id="dataRetentionPeriod"
              type="number"
              min={1}
              value={settings.dataRetentionPeriod}
              onChange={(e) =>
                handleChange(
                  "dataRetentionPeriod",
                  Number(e.target.value)
                )
              }
            />
          </div>

          {/* Auto logout */}
          <div className="space-y-2">
            <Label htmlFor="autoLogoutTimer">
              Auto Logout Timer (Minutes)
            </Label>

            <Input
              id="autoLogoutTimer"
              type="number"
              min={1}
              value={settings.autoLogoutTimer}
              onChange={(e) =>
                handleChange(
                  "autoLogoutTimer",
                  Number(e.target.value)
                )
              }
            />
          </div>

          {/* Audit retention */}
          <div className="space-y-2">
            <Label htmlFor="auditLogRetention">
              Audit Log Retention (Days)
            </Label>

            <Input
              id="auditLogRetention"
              type="number"
              min={1}
              value={settings.auditLogRetention}
              onChange={(e) =>
                handleChange(
                  "auditLogRetention",
                  Number(e.target.value)
                )
              }
            />
          </div>

          {/* Timezone */}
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
                <SelectItem value="Asia/Kolkata">Asia/Kolkata (India)</SelectItem>
                <SelectItem value="UTC">UTC</SelectItem>
                <SelectItem value="Asia/Dubai">Asia/Dubai</SelectItem>
                <SelectItem value="Europe/London">Europe/London</SelectItem>
                <SelectItem value="America/New_York">America/New_York</SelectItem>
                <SelectItem value="Asia/Singapore">Asia/Singapore</SelectItem>
              </SelectContent>
            </Select>
          </div>

          {/* Language */}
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

          {/* Currency */}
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

      {/* Notifications */}
      <ChartCard
        title="Notification Settings"
        description="Choose which notification channels are enabled."
      >
        <div className="space-y-4">
          {/* Email */}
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

          {/* SMS */}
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

      {/* Messages */}
      {successMessage && (
        <div className="rounded-xl border border-success/25 bg-success-soft p-4 text-[13px] font-medium text-success">
          {successMessage}
        </div>
      )}

      {errorMessage && (
        <div className="rounded-xl border border-destructive/25 bg-destructive-soft p-4 text-[13px] font-medium text-destructive">
          {errorMessage}
        </div>
      )}

      {/* Save button */}
      <div className="flex justify-end">
        <Button onClick={handleSave} disabled={saving}>
          <Save className="mr-1.5 size-3.5" />
          {saving ? "Saving..." : "Save Settings"}
        </Button>
      </div>
    </div>
  );
}