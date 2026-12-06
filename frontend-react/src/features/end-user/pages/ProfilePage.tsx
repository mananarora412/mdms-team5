import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { useOutletContext } from "react-router-dom";
import { toast } from "sonner";
import { useAuth } from "../../auth/context/useAuth";
import { Button, Input, Label, PageHeader, PasswordInput, Switch, Tabs, TabsContent, TabsList, TabsTrigger } from "../../../shared/components";
import { isApiError } from "../../../shared/types/api";
import type { UserRole } from "../../../shared/layout/navConfig";
import {
  changeMyPassword,
  getMyNotificationPreferences,
  getMyProfile,
  updateMyNotificationPreferences,
  updateMyProfile,
  type UserProfileDto,
} from "../services/profileService";

const ROLE_PROFILE_COPY: Record<UserRole, { accountDescription: string; idLabel: string }> = {
  "end-user": { accountDescription: "These details are linked to your customer account.", idLabel: "Customer ID" },
  "zone-admin": { accountDescription: "These details are linked to your zone administrator account.", idLabel: "Admin ID" },
  enterprise: { accountDescription: "These details are linked to your enterprise administrator account.", idLabel: "Enterprise ID" },
};

export default function ProfilePage() {
  const outletContext = useOutletContext<{ role?: UserRole } | null>();
  const { role: authRole, refreshSession, replaceSession } = useAuth();
  const role = outletContext?.role ?? authRole ?? "end-user";
  const roleCopy = ROLE_PROFILE_COPY[role];

  const [profile, setProfile] = useState<UserProfileDto | null>(null);
  const [fullName, setFullName] = useState("");
  const [email, setEmail] = useState("");
  const [phone, setPhone] = useState("");
  const [profileLoading, setProfileLoading] = useState(true);
  const [profileSaving, setProfileSaving] = useState(false);
  const [profileError, setProfileError] = useState<string | null>(null);
  const [profileFieldErrors, setProfileFieldErrors] = useState<Record<string, string>>({});

  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [passwordSaving, setPasswordSaving] = useState(false);
  const [passwordError, setPasswordError] = useState<string | null>(null);

  const [emailNotifications, setEmailNotifications] = useState(false);
  const [smsNotifications, setSmsNotifications] = useState(false);
  const [preferencesLoading, setPreferencesLoading] = useState(true);
  const [preferencesReady, setPreferencesReady] = useState(false);
  const [preferencesSaving, setPreferencesSaving] = useState(false);
  const [preferencesError, setPreferencesError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    setProfileLoading(true);
    setProfileError(null);
    getMyProfile().then((record) => {
      if (cancelled) return;
      setProfile(record);
      setFullName(record.fullName);
      setEmail(record.email);
      setPhone(record.phone ?? "");
    }).catch((error: unknown) => {
      if (!cancelled) setProfileError(error instanceof Error ? error.message : "Could not load your profile.");
    }).finally(() => {
      if (!cancelled) setProfileLoading(false);
    });

    setPreferencesLoading(true);
    setPreferencesError(null);
    getMyNotificationPreferences().then((preferences) => {
      if (cancelled) return;
      setEmailNotifications(preferences.emailNotifications);
      setSmsNotifications(preferences.smsNotifications);
      setPreferencesReady(true);
    }).catch((error: unknown) => {
      if (!cancelled) setPreferencesError(error instanceof Error ? error.message : "Could not load notification preferences.");
    }).finally(() => {
      if (!cancelled) setPreferencesLoading(false);
    });

    return () => { cancelled = true; };
  }, []);

  const saveProfile = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setProfileSaving(true);
    setProfileError(null);
    setProfileFieldErrors({});
    try {
      const updated = await updateMyProfile({ fullName: fullName.trim(), email: email.trim(), phone: phone.trim() });
      setProfile(updated);
      setFullName(updated.fullName);
      setEmail(updated.email);
      setPhone(updated.phone ?? "");
      await refreshSession();
      toast.success("Profile details saved.");
    } catch (error: unknown) {
      if (isApiError(error)) {
        const fieldErrors = Object.fromEntries(Object.entries(error.fieldErrors).map(([key, messages]) => [
          key.split(".").at(-1)?.toLowerCase() ?? key.toLowerCase(), messages[0] ?? error.message,
        ]));
        if (error.errorCode === "duplicate_email" && !fieldErrors.email) fieldErrors.email = error.message;
        setProfileFieldErrors(fieldErrors);
        setProfileError(error.message);
      } else {
        setProfileError(error instanceof Error ? error.message : "Could not save your profile.");
      }
    } finally {
      setProfileSaving(false);
    }
  };

  const savePassword = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setPasswordError(null);
    if (newPassword !== confirmPassword) {
      setPasswordError("New password and confirmation do not match.");
      return;
    }
    setPasswordSaving(true);
    try {
      const result = await changeMyPassword({ currentPassword, newPassword, confirmPassword });
      replaceSession(result);
      setCurrentPassword("");
      setNewPassword("");
      setConfirmPassword("");
      toast.success(result.message || "Password changed. Your session has been refreshed.");
    } catch (error: unknown) {
      setPasswordError(error instanceof Error ? error.message : "Could not change your password.");
    } finally {
      setPasswordSaving(false);
    }
  };

  const savePreferences = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setPreferencesSaving(true);
    setPreferencesError(null);
    try {
      const updated = await updateMyNotificationPreferences({ emailNotifications, smsNotifications });
      setEmailNotifications(updated.emailNotifications);
      setSmsNotifications(updated.smsNotifications);
      toast.success("Notification preferences saved.");
    } catch (error: unknown) {
      setPreferencesError(error instanceof Error ? error.message : "Could not save notification preferences.");
    } finally {
      setPreferencesSaving(false);
    }
  };

  return <div className="space-y-5">
    <PageHeader title="Profile & settings" subtitle="Review your account details, security and notification preferences." />
    <Tabs defaultValue="profile" className="space-y-4">
      <TabsList aria-label="Profile settings sections"><TabsTrigger value="profile">Profile</TabsTrigger><TabsTrigger value="security">Security</TabsTrigger><TabsTrigger value="notifications">Notifications</TabsTrigger></TabsList>
      <TabsContent value="profile">
        <form onSubmit={saveProfile} className="panel max-w-2xl space-y-5 p-5 sm:p-6">
          <div><h2 className="text-sm font-semibold text-foreground">Personal information</h2><p className="mt-1 text-xs text-muted-foreground">{roleCopy.accountDescription}</p></div>
          {profileError && <div role="alert" className="rounded-lg border border-destructive/30 bg-destructive-soft p-3 text-sm text-destructive">{profileError}</div>}
          {profileLoading ? <p role="status" className="text-sm text-muted-foreground">Loading profile…</p> : profile && <div className="grid gap-4 sm:grid-cols-2">
            <Field id="profile-name" label="Full name" error={profileFieldErrors.fullname ?? profileFieldErrors.fullName}><Input id="profile-name" required maxLength={150} value={fullName} onChange={(event) => setFullName(event.target.value)} aria-invalid={Boolean(profileFieldErrors.fullname || profileFieldErrors.fullName)} /></Field>
            <Field id="profile-email" label="Email address" error={profileFieldErrors.email}><Input id="profile-email" type="email" required maxLength={150} value={email} onChange={(event) => setEmail(event.target.value)} aria-invalid={Boolean(profileFieldErrors.email)} /></Field>
            <Field id="profile-phone" label="Phone number" error={profileFieldErrors.phone}><Input id="profile-phone" type="tel" maxLength={15} pattern="[0-9+() -]{0,15}" value={phone} onChange={(event) => setPhone(event.target.value)} aria-invalid={Boolean(profileFieldErrors.phone)} /></Field>
            <Field id="profile-account" label={roleCopy.idLabel}><Input id="profile-account" value={profile.userId} disabled /></Field>
          </div>}
          <div className="flex justify-end border-t border-border pt-4"><Button type="submit" disabled={!profile || profileLoading || profileSaving}>{profileSaving ? "Saving…" : "Save changes"}</Button></div>
        </form>
      </TabsContent>
      <TabsContent value="security">
        <form onSubmit={savePassword} className="panel max-w-2xl space-y-5 p-5 sm:p-6">
          <div><h2 className="text-sm font-semibold text-foreground">Password</h2><p className="mt-1 text-xs text-muted-foreground">Enter your current password and choose a new password that meets the account policy.</p></div>
          {passwordError && <div role="alert" className="rounded-lg border border-destructive/30 bg-destructive-soft p-3 text-sm text-destructive">{passwordError}</div>}
          <div className="space-y-4">
            <Field id="current-password" label="Current password"><PasswordInput id="current-password" required autoComplete="current-password" value={currentPassword} onChange={(event) => setCurrentPassword(event.target.value)} /></Field>
            <Field id="new-password" label="New password"><PasswordInput id="new-password" required minLength={8} autoComplete="new-password" value={newPassword} onChange={(event) => setNewPassword(event.target.value)} /></Field>
            <Field id="confirm-password" label="Confirm new password"><PasswordInput id="confirm-password" required minLength={8} autoComplete="new-password" value={confirmPassword} onChange={(event) => setConfirmPassword(event.target.value)} /></Field>
          </div>
          <div className="flex justify-end border-t border-border pt-4"><Button type="submit" disabled={passwordSaving}>{passwordSaving ? "Changing…" : "Change password"}</Button></div>
        </form>
      </TabsContent>
      <TabsContent value="notifications">
        <form onSubmit={savePreferences} className="panel max-w-2xl divide-y divide-border p-5 sm:p-6">
          <div className="pb-4"><h2 className="text-sm font-semibold text-foreground">Notification channels</h2><p className="mt-1 text-xs text-muted-foreground">Choose your email and SMS notification preferences. SMS delivery depends on configured messaging support.</p></div>
          {preferencesError && <div role="alert" className="my-4 rounded-lg border border-destructive/30 bg-destructive-soft p-3 text-sm text-destructive">{preferencesError}</div>}
          {preferencesLoading ? <p role="status" className="py-4 text-sm text-muted-foreground">Loading preferences…</p> : <>
            <Preference label="Email notifications" description="Bills, payment reminders and service updates." checked={emailNotifications} onChange={setEmailNotifications} />
            <Preference label="SMS notifications" description="Time-sensitive alerts sent to your phone." checked={smsNotifications} onChange={setSmsNotifications} />
          </>}
          <div className="flex justify-end pt-4"><Button type="submit" disabled={!preferencesReady || preferencesLoading || preferencesSaving}>{preferencesSaving ? "Saving…" : "Save preferences"}</Button></div>
        </form>
      </TabsContent>
    </Tabs>
  </div>;
}

function Field({ id, label, error, children }: { id: string; label: string; error?: string; children: ReactNode }) {
  return <div className="space-y-2"><Label htmlFor={id} className="text-xs text-muted-foreground">{label}</Label>{children}{error && <p className="text-xs text-destructive" role="alert">{error}</p>}</div>;
}

function Preference({ label, description, checked, onChange }: { label: string; description: string; checked: boolean; onChange: (checked: boolean) => void }) {
  return <div className="flex items-center justify-between gap-4 py-4"><div><p className="text-sm font-medium text-foreground">{label}</p><p className="mt-1 text-xs text-muted-foreground">{description}</p></div><Switch checked={checked} onCheckedChange={onChange} aria-label={label} /></div>;
}
