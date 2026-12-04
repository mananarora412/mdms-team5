import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { useOutletContext } from "react-router-dom";
import { toast } from "sonner";
import { useAuth } from "../../auth/context/useAuth";
import { Button, Input, Label, PageHeader, PasswordInput, Switch, Tabs, TabsContent, TabsList, TabsTrigger } from "../../../shared/components";
import { ROLE_META, type UserRole } from "../../../shared/layout/navConfig";
import { getUserProfile } from "../services/endUserService";
import type { Customer } from "../types/endUser";

const ROLE_PROFILE_COPY: Record<UserRole, { accountDescription: string; idLabel: string }> = {
  "end-user": {
    accountDescription: "These details are linked to your customer account.",
    idLabel: "Customer ID",
  },
  "zone-admin": {
    accountDescription: "These details are linked to your zone administrator account.",
    idLabel: "Admin ID",
  },
  enterprise: {
    accountDescription: "These details are linked to your enterprise administrator account.",
    idLabel: "Enterprise ID",
  },
};

export default function ProfilePage() {
  const outletContext = useOutletContext<{ role?: UserRole } | null>();
  const { role: authRole } = useAuth();
  const role: UserRole = outletContext?.role ?? authRole ?? "end-user";
  const roleCopy = ROLE_PROFILE_COPY[role];

  const [profileUser, setProfileUser] = useState<Customer | null>(null);
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [phone, setPhone] = useState("");
  const [emailNotifications, setEmailNotifications] = useState(true);
  const [smsNotifications, setSmsNotifications] = useState(false);
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");

  useEffect(() => {
    let cancelled = false;
    getUserProfile(role).then((record) => {
      if (cancelled || !record) return;
      setProfileUser(record);
      setName(role === "end-user" ? record.fullName : ROLE_META[role].defaultProfile.name);
      setEmail(record.email);
      setPhone(record.phone);
      setEmailNotifications(record.emailNotifications);
      setSmsNotifications(record.smsNotifications);
    }).catch(() => {
      if (!cancelled) toast.error("Could not load your profile.");
    });
    return () => {
      cancelled = true;
    };
  }, [role]);

  const acknowledge = (event: FormEvent<HTMLFormElement>, message: string) => {
    event.preventDefault();
    toast.success(message);
    toast.info("Changes are not saved in Phase 1.");
  };

  return <div className="space-y-5">
    <PageHeader title="Profile & settings" subtitle="Review your account details, security and notification preferences." />
    <Tabs defaultValue="profile" className="space-y-4">
      <TabsList aria-label="Profile settings sections"><TabsTrigger value="profile">Profile</TabsTrigger><TabsTrigger value="security">Security</TabsTrigger><TabsTrigger value="notifications">Notifications</TabsTrigger></TabsList>
      <TabsContent value="profile"><form onSubmit={(event) => acknowledge(event, "Profile details validated.")} className="panel max-w-2xl space-y-5 p-5 sm:p-6">
        <div><h2 className="text-sm font-semibold text-foreground">Personal information</h2><p className="mt-1 text-xs text-muted-foreground">{roleCopy.accountDescription}</p></div>
        {!profileUser ? <p className="text-sm text-muted-foreground">Loading profile…</p> : <div className="grid gap-4 sm:grid-cols-2">
          <Field id="profile-name" label="Full name"><Input id="profile-name" required value={name} onChange={(event) => setName(event.target.value)} /></Field>
          <Field id="profile-email" label="Email address"><Input id="profile-email" type="email" required value={email} onChange={(event) => setEmail(event.target.value)} /></Field>
          <Field id="profile-phone" label="Phone number"><Input id="profile-phone" type="tel" required pattern="[0-9+() -]{7,20}" value={phone} onChange={(event) => setPhone(event.target.value)} /></Field>
          <Field id="profile-account" label={roleCopy.idLabel}><Input id="profile-account" value={profileUser.userId} disabled /></Field>
        </div>}
        <div className="flex justify-end border-t border-border pt-4"><Button type="submit" disabled={!profileUser}>Validate profile</Button></div>
      </form></TabsContent>
      <TabsContent value="security"><form onSubmit={(event) => { event.preventDefault(); if (newPassword !== confirmPassword) { toast.error("New password and confirmation do not match."); return; } toast.success("Password fields validated."); toast.info("Password changes are not saved in Phase 1."); }} className="panel max-w-2xl space-y-5 p-5 sm:p-6">
        <div><h2 className="text-sm font-semibold text-foreground">Password</h2><p className="mt-1 text-xs text-muted-foreground">Choose a new password with at least 8 characters.</p></div>
        <div className="space-y-4"><Field id="current-password" label="Current password"><PasswordInput id="current-password" required autoComplete="current-password" /></Field><Field id="new-password" label="New password"><PasswordInput id="new-password" required minLength={8} autoComplete="new-password" value={newPassword} onChange={(event) => setNewPassword(event.target.value)} /></Field><Field id="confirm-password" label="Confirm new password"><PasswordInput id="confirm-password" required minLength={8} autoComplete="new-password" value={confirmPassword} onChange={(event) => setConfirmPassword(event.target.value)} /></Field></div>
        <div className="flex justify-end border-t border-border pt-4"><Button type="submit">Validate password</Button></div>
      </form></TabsContent>
      <TabsContent value="notifications"><form onSubmit={(event) => acknowledge(event, "Notification preferences validated.")} className="panel max-w-2xl divide-y divide-border p-5 sm:p-6">
        <div className="pb-4"><h2 className="text-sm font-semibold text-foreground">Notification channels</h2><p className="mt-1 text-xs text-muted-foreground">Choose how billing and service updates are delivered.</p></div>
        <Preference label="Email notifications" description="Bills, payment reminders and service updates." checked={emailNotifications} onChange={setEmailNotifications} />
        <Preference label="SMS notifications" description="Time-sensitive alerts sent to your phone." checked={smsNotifications} onChange={setSmsNotifications} />
        <div className="flex justify-end pt-4"><Button type="submit">Validate preferences</Button></div>
      </form></TabsContent>
    </Tabs>
  </div>;
}

function Field({ id, label, children }: { id: string; label: string; children: ReactNode }) {
  return <div className="space-y-2"><Label htmlFor={id} className="text-xs text-muted-foreground">{label}</Label>{children}</div>;
}

function Preference({ label, description, checked, onChange }: { label: string; description: string; checked: boolean; onChange: (checked: boolean) => void }) {
  return <div className="flex items-center justify-between gap-4 py-4"><div><p className="text-sm font-medium text-foreground">{label}</p><p className="mt-1 text-xs text-muted-foreground">{description}</p></div><Switch checked={checked} onCheckedChange={onChange} aria-label={label} /></div>;
}
