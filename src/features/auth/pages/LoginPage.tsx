import React, { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { Building2, MapPin, User, type LucideIcon } from "lucide-react";
import { BrandMark } from "../../../shared/layout/BrandMark";
import { ThemeToggle } from "../../../shared/theme";
import { Button } from "../../../shared/components/ui/button";
import { Input } from "../../../shared/components/ui/input";
import { PasswordInput } from "../../../shared/components/ui/password-input";
import { Label } from "../../../shared/components/ui/label";
import { Checkbox } from "../../../shared/components/ui/checkbox";
import { ROUTES } from "../../../app/routePaths";

interface RoleSwitcherItem {
  label: string;
  description: string;
  to: string;
  icon: LucideIcon;
}

const ROLE_SWITCHER_ITEMS: readonly RoleSwitcherItem[] = [
  {
    label: "End-user",
    description: "Bills & usage",
    to: ROUTES.USER.DASHBOARD,
    icon: User,
  },
  {
    label: "Zone Admin",
    description: "Zone & meters",
    to: ROUTES.ZONE.DASHBOARD,
    icon: MapPin,
  },
  {
    label: "Enterprise",
    description: "All zones",
    to: ROUTES.ENTERPRISE.DASHBOARD,
    icon: Building2,
  },
];

export default function LoginPage() {
  const navigate = useNavigate();

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [rememberMe, setRememberMe] = useState(false);
  const [errors, setErrors] = useState<{ email?: string; password?: string }>({});
  const [submitted, setSubmitted] = useState(false);

  const validate = () => {
    const newErrors: { email?: string; password?: string } = {};
    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

    if (!email.trim()) {
      newErrors.email = "Email address is required.";
    } else if (!emailRegex.test(email.trim())) {
      newErrors.email = "Please enter a valid email address.";
    }

    if (!password) {
      newErrors.password = "Password is required.";
    } else if (password.length < 6) {
      newErrors.password = "Password must be at least 6 characters.";
    }

    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitted(true);

    if (validate()) {
      // In Phase 1, auth is mock / validation only
      // Default to end-user portal
      navigate(ROUTES.USER.DASHBOARD);
    }
  };

  return (
    <div className="relative flex min-h-screen flex-col items-center justify-center bg-background px-4 py-10 sm:px-6">
      <div className="fixed right-4 top-4 z-10 sm:right-6 sm:top-6">
        <ThemeToggle />
      </div>

      <main className="w-full max-w-[440px] space-y-6 animate-rise">
        <div className="flex flex-col items-center text-center">
          <div className="mb-3 flex items-center gap-2.5">
            <BrandMark className="size-8" />
            <span className="text-xl font-semibold tracking-[-0.025em] text-foreground">MDMS</span>
          </div>
          <span className="eyebrow">Meter Data Management System</span>
          <h1 className="mt-2.5 text-[24px] font-semibold leading-tight tracking-[-0.035em] text-foreground sm:text-[26px]">
            Sign in to your account
          </h1>
          <p className="mt-1.5 text-[13.5px] text-muted-foreground">
            Enter your electricity utility credentials below
          </p>
        </div>

        <div className="panel p-6 sm:p-7">
          <form onSubmit={handleSubmit} noValidate className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="login-email">Email address</Label>
              <Input
                id="login-email"
                type="email"
                autoComplete="email"
                placeholder="name@example.com"
                value={email}
                error={Boolean(errors.email)}
                aria-describedby={errors.email ? "login-email-error" : undefined}
                onChange={(e) => {
                  setEmail(e.target.value);
                  if (submitted) {
                    setErrors((prev) => ({ ...prev, email: undefined }));
                  }
                }}
              />
              {errors.email && (
                <p id="login-email-error" role="alert" className="text-[12px] font-medium text-destructive">
                  {errors.email}
                </p>
              )}
            </div>

            <div className="space-y-1.5">
              <div className="flex items-center justify-between gap-2">
                <Label htmlFor="login-password">Password</Label>
                <Link
                  to={ROUTES.FORGOT_PASSWORD}
                  className="text-xs font-medium text-primary hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring rounded-sm transition-soft"
                >
                  Forgot password?
                </Link>
              </div>
              <PasswordInput
                id="login-password"
                autoComplete="current-password"
                placeholder="••••••••"
                value={password}
                error={Boolean(errors.password)}
                aria-describedby={errors.password ? "login-password-error" : undefined}
                onChange={(e) => {
                  setPassword(e.target.value);
                  if (submitted) {
                    setErrors((prev) => ({ ...prev, password: undefined }));
                  }
                }}
              />
              {errors.password && (
                <p id="login-password-error" role="alert" className="text-[12px] font-medium text-destructive">
                  {errors.password}
                </p>
              )}
            </div>

            <div className="flex items-center gap-2 pt-0.5">
              <Checkbox
                id="remember-me"
                checked={rememberMe}
                onCheckedChange={(checked) => setRememberMe(checked === true)}
              />
              <label
                htmlFor="remember-me"
                className="cursor-pointer select-none text-[13px] font-medium text-muted-foreground hover:text-foreground transition-soft"
              >
                Remember me for 30 days
              </label>
            </div>

            <Button type="submit" size="lg" className="w-full">
              Sign In
            </Button>
          </form>

          {/* Temporary Role Switcher as mandated by Phase 1 Requirements §3.1 & §3.4 */}
          <div className="mt-6 border-t border-border pt-5">
            <div className="flex items-center justify-between gap-2">
              <span className="eyebrow">Quick Access</span>
              <span className="rounded-full bg-neutral-soft px-2 py-0.5 text-[11px] font-medium text-muted-foreground">
                Phase 1 Demo
              </span>
            </div>

            <nav aria-label="Temporary role switcher" className="mt-3 grid grid-cols-3 gap-2.5">
              {ROLE_SWITCHER_ITEMS.map(({ label, description, to, icon: Icon }) => (
                <Link
                  key={to}
                  to={to}
                  className="group flex aspect-square flex-col items-center justify-center gap-1.5 rounded-xl border border-border bg-surface p-2 text-center transition-soft hover:border-border-strong hover:bg-surface-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                >
                  <span className="flex size-8 shrink-0 items-center justify-center rounded-lg border border-border bg-card text-muted-foreground shadow-card transition-soft group-hover:border-primary/30 group-hover:bg-primary-soft group-hover:text-primary">
                    <Icon className="size-4" strokeWidth={1.8} aria-hidden="true" />
                  </span>
                  <span className="space-y-0.5">
                    <span className="block text-[12px] font-medium leading-tight text-foreground">
                      {label}
                    </span>
                    <span className="block text-[10.5px] leading-tight text-muted-foreground">
                      {description}
                    </span>
                  </span>
                </Link>
              ))}
            </nav>
          </div>
        </div>

        <p className="text-center text-xs text-muted-foreground">
          Accounts are managed by your administrator. No public registration.
        </p>
      </main>
    </div>
  );
}
