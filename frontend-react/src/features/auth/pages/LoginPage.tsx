import React, { useState } from "react";
import { AlertCircle, Loader2 } from "lucide-react";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { ROUTES } from "../../../app/routePaths";
import { Button } from "../../../shared/components/ui/button";
import { Checkbox } from "../../../shared/components/ui/checkbox";
import { Input } from "../../../shared/components/ui/input";
import { Label } from "../../../shared/components/ui/label";
import { PasswordInput } from "../../../shared/components/ui/password-input";
import { BrandMark } from "../../../shared/layout/BrandMark";
import { useUiTranslator } from "../../../shared/i18n/phrases";
import { ThemeToggle } from "../../../shared/theme";
import { isApiError } from "../../../shared/types/api";
import { useAuth } from "../context/useAuth";
import {
  formatAuthErrorMessage,
  getRoleHomePath,
  isSafeInternalPath,
} from "../services/authService";

const DEV_SEEDED_ACCOUNTS = import.meta.env.DEV
  ? ([
      { label: "Enterprise", email: "vikram.kulkarni@example.com" },
      { label: "Zone Admin", email: "raghavendra.kamath@example.com" },
      { label: "Consumer", email: "ananya.shenoy@example.com" },
    ] as const)
  : [];

export default function LoginPage() {
  const navigate = useNavigate();
  const location = useLocation();
  const { login } = useAuth();
  const { tr } = useUiTranslator();

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [rememberMe, setRememberMe] = useState(false);
  const [errors, setErrors] = useState<{ email?: string; password?: string }>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [submitted, setSubmitted] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);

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
    }

    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (isSubmitting) return;

    setSubmitted(true);
    setFormError(null);

    if (!validate()) {
      return;
    }

    setIsSubmitting(true);
    try {
      const authenticatedUser = await login({ email, password, rememberMe });
      const state = location.state as { from?: string } | null;
      const targetPath = isSafeInternalPath(state?.from)
        ? state.from
        : getRoleHomePath(authenticatedUser.role);
      navigate(targetPath, { replace: true });
    } catch (error: unknown) {
      if (isApiError(error)) {
        const emailFieldError = error.fieldErrors.email?.[0] ?? error.fieldErrors.Email?.[0];
        const passwordFieldError =
          error.fieldErrors.password?.[0] ?? error.fieldErrors.Password?.[0];
        if (emailFieldError || passwordFieldError) {
          setErrors({
            email: emailFieldError,
            password: passwordFieldError,
          });
        }
      }
      setFormError(formatAuthErrorMessage(error));
    } finally {
      setIsSubmitting(false);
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
          <span className="eyebrow">{tr("Meter Data Management System")}</span>
          <h1 className="mt-2.5 text-[24px] font-semibold leading-tight tracking-[-0.035em] text-foreground sm:text-[26px]">
            {tr("Sign in to your account")}
          </h1>
          <p className="mt-1.5 text-[13.5px] text-muted-foreground">
            {tr("Enter your electricity utility credentials below")}
          </p>
        </div>

        <div className="panel p-6 sm:p-7">
          {formError && (
            <div
              role="alert"
              className="mb-4 flex items-start gap-2.5 rounded-xl border border-destructive/30 bg-destructive-soft px-3.5 py-2.5 text-[12.5px] font-medium text-destructive"
            >
              <AlertCircle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
              <span>{formError}</span>
            </div>
          )}

          <form onSubmit={handleSubmit} noValidate className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="login-email">{tr("Email address")}</Label>
              <Input
                id="login-email"
                type="email"
                autoComplete="email"
                placeholder="name@example.com"
                value={email}
                disabled={isSubmitting}
                error={Boolean(errors.email)}
                aria-describedby={errors.email ? "login-email-error" : undefined}
                onChange={(e) => {
                  setEmail(e.target.value);
                  setFormError(null);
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
                <Label htmlFor="login-password">{tr("Password")}</Label>
                <Link
                  to={ROUTES.FORGOT_PASSWORD}
                  className="rounded-sm text-xs font-medium text-primary transition-soft hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                >
                  {tr("Forgot password?")}
                </Link>
              </div>
              <PasswordInput
                id="login-password"
                autoComplete="current-password"
                placeholder="••••••••"
                value={password}
                disabled={isSubmitting}
                error={Boolean(errors.password)}
                aria-describedby={errors.password ? "login-password-error" : undefined}
                onChange={(e) => {
                  setPassword(e.target.value);
                  setFormError(null);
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
                disabled={isSubmitting}
                onCheckedChange={(checked) => setRememberMe(checked === true)}
              />
              <label
                htmlFor="remember-me"
                className="cursor-pointer select-none text-[13px] font-medium text-muted-foreground transition-soft hover:text-foreground"
              >
                {tr("Remember me on this device")}
              </label>
            </div>

            <Button type="submit" size="lg" className="w-full" disabled={isSubmitting}>
              {isSubmitting ? (
                <>
                  <Loader2 className="mr-2 size-4 animate-spin" aria-hidden="true" />
                  {tr("Signing In...")}
                </>
              ) : (
                tr("Sign In")
              )}
            </Button>
          </form>

          {import.meta.env.DEV && DEV_SEEDED_ACCOUNTS.length > 0 && (
            <div className="mt-5 border-t border-border pt-4">
              <div className="flex items-center justify-between gap-2">
                <span className="eyebrow">Dev Seeded Emails</span>
                <span className="rounded-full bg-neutral-soft px-2 py-0.5 text-[10.5px] font-medium text-muted-foreground">
                  Dev only · uses API
                </span>
              </div>
              <div className="mt-2.5 grid grid-cols-3 gap-2">
                {DEV_SEEDED_ACCOUNTS.map((account) => (
                  <button
                    key={account.email}
                    type="button"
                    disabled={isSubmitting}
                    onClick={() => {
                      setEmail(account.email);
                      setErrors((prev) => ({ ...prev, email: undefined }));
                      setFormError(null);
                    }}
                    className="cursor-pointer rounded-lg border border-border bg-surface px-2 py-1.5 text-center text-[11.5px] font-medium text-foreground transition-soft hover:border-border-strong hover:bg-surface-hover focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50"
                  >
                    {account.label}
                  </button>
                ))}
              </div>
            </div>
          )}
        </div>

        <p className="text-center text-xs text-muted-foreground">
          Accounts are managed by your administrator. No public registration.
        </p>
      </main>
    </div>
  );
}
