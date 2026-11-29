import { useEffect, useState } from "react";
import {
  PageHeader,
  StatCard,
  ChartCard,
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
      <div className="p-6">
        <p className="text-gray-500">Loading enterprise settings...</p>
      </div>
    );
  }

  return (
    <div className="space-y-6 p-6">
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
        />

        <StatCard
          label="Auto Logout"
          value={settings.autoLogoutTimer}
          unit="minutes"
        />

        <StatCard
          label="Audit Log Retention"
          value={settings.auditLogRetention}
          unit="days"
        />
      </div>

      {/* General settings */}
      <ChartCard
        title="General Settings"
        description="Configure the default preferences for your enterprise."
      >
        <div className="grid grid-cols-1 gap-6 md:grid-cols-2">
          {/* Data retention */}
          <div>
            <label className="mb-2 block text-sm font-medium text-gray-700">
              Data Retention Period (Days)
            </label>

            <input
              type="number"
              min="1"
              value={settings.dataRetentionPeriod}
              onChange={(e) =>
                handleChange(
                  "dataRetentionPeriod",
                  Number(e.target.value)
                )
              }
              className="w-full rounded-lg border border-gray-300 px-4 py-2"
            />
          </div>

          {/* Auto logout */}
          <div>
            <label className="mb-2 block text-sm font-medium text-gray-700">
              Auto Logout Timer (Minutes)
            </label>

            <input
              type="number"
              min="1"
              value={settings.autoLogoutTimer}
              onChange={(e) =>
                handleChange(
                  "autoLogoutTimer",
                  Number(e.target.value)
                )
              }
              className="w-full rounded-lg border border-gray-300 px-4 py-2"
            />
          </div>

          {/* Audit retention */}
          <div>
            <label className="mb-2 block text-sm font-medium text-gray-700">
              Audit Log Retention (Days)
            </label>

            <input
              type="number"
              min="1"
              value={settings.auditLogRetention}
              onChange={(e) =>
                handleChange(
                  "auditLogRetention",
                  Number(e.target.value)
                )
              }
              className="w-full rounded-lg border border-gray-300 px-4 py-2"
            />
          </div>

          {/* Timezone */}
          <div>
            <label className="mb-2 block text-sm font-medium text-gray-700">
              Time Zone
            </label>

            <select
              value={settings.timeZone}
              onChange={(e) =>
                handleChange("timeZone", e.target.value)
              }
              className="w-full rounded-lg border border-gray-300 px-4 py-2"
            >
              <option value="Asia/Kolkata">Asia/Kolkata (India)</option>
              <option value="UTC">UTC</option>
              <option value="Asia/Dubai">Asia/Dubai</option>
              <option value="Europe/London">Europe/London</option>
              <option value="America/New_York">
                America/New_York
              </option>
              <option value="Asia/Singapore">Asia/Singapore</option>
            </select>
          </div>

          {/* Language */}
          <div>
            <label className="mb-2 block text-sm font-medium text-gray-700">
              Default Language
            </label>

            <select
              value={settings.defaultLanguage}
              onChange={(e) =>
                handleChange("defaultLanguage", e.target.value)
              }
              className="w-full rounded-lg border border-gray-300 px-4 py-2"
            >
              <option value="English">English</option>
              <option value="Hindi">Hindi</option>
              <option value="Kannada">Kannada</option>
              <option value="Tamil">Tamil</option>
              <option value="Telugu">Telugu</option>
            </select>
          </div>

          {/* Currency */}
          <div>
            <label className="mb-2 block text-sm font-medium text-gray-700">
              Currency
            </label>

            <select
              value={settings.currency}
              onChange={(e) =>
                handleChange("currency", e.target.value)
              }
              className="w-full rounded-lg border border-gray-300 px-4 py-2"
            >
              <option value="INR">INR - Indian Rupee</option>
              <option value="USD">USD - US Dollar</option>
              <option value="EUR">EUR - Euro</option>
              <option value="GBP">GBP - British Pound</option>
              <option value="AED">AED - UAE Dirham</option>
            </select>
          </div>
        </div>
      </ChartCard>

      {/* Notifications */}
      <ChartCard
        title="Notification Settings"
        description="Choose which notification channels are enabled."
      >
        <div className="space-y-5">
          {/* Email */}
          <div className="flex items-center justify-between rounded-lg border border-gray-200 p-4">
            <div>
              <h3 className="font-medium text-gray-900">
                Email Notifications
              </h3>

              <p className="text-sm text-gray-500">
                Receive enterprise notifications through email.
              </p>
            </div>

            <input
              type="checkbox"
              checked={settings.emailNotifications}
              onChange={(e) =>
                handleChange(
                  "emailNotifications",
                  e.target.checked
                )
              }
              className="h-5 w-5 cursor-pointer"
            />
          </div>

          {/* SMS */}
          <div className="flex items-center justify-between rounded-lg border border-gray-200 p-4">
            <div>
              <h3 className="font-medium text-gray-900">
                SMS Notifications
              </h3>

              <p className="text-sm text-gray-500">
                Receive enterprise notifications through SMS.
              </p>
            </div>

            <input
              type="checkbox"
              checked={settings.smsNotifications}
              onChange={(e) =>
                handleChange(
                  "smsNotifications",
                  e.target.checked
                )
              }
              className="h-5 w-5 cursor-pointer"
            />
          </div>
        </div>
      </ChartCard>

      {/* Messages */}
      {successMessage && (
        <div className="rounded-lg border border-green-200 bg-green-50 p-4 text-green-700">
          {successMessage}
        </div>
      )}

      {errorMessage && (
        <div className="rounded-lg border border-red-200 bg-red-50 p-4 text-red-700">
          {errorMessage}
        </div>
      )}

      {/* Save button */}
      <div className="flex justify-end">
        <button
          onClick={handleSave}
          disabled={saving}
          className="rounded-lg bg-blue-600 px-6 py-3 font-medium text-white transition hover:bg-blue-700 disabled:cursor-not-allowed disabled:opacity-50"
        >
          {saving ? "Saving..." : "Save Settings"}
        </button>
      </div>
    </div>
  );
}