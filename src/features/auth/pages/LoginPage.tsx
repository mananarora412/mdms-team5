import React, { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { BrandMark } from "../../../shared/layout/BrandMark";
import { Button } from "../../../shared/components/ui/button";
import { Input } from "../../../shared/components/ui/input";
import { PasswordInput } from "../../../shared/components/ui/password-input";
import { Label } from "../../../shared/components/ui/label";
import { Checkbox } from "../../../shared/components/ui/checkbox";
import { ROUTES } from "../../../app/routePaths";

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
    <div className="flex min-h-screen items-center justify-center bg-background px-4 py-12">
      <div className="w-full max-w-[420px] space-y-6">
        <div className="flex flex-col items-center text-center">
          <div className="mb-3 flex items-center gap-2">
            <BrandMark className="size-8" />
            <span className="text-xl font-bold tracking-tight text-foreground">MDMS</span>
          </div>
          <span className="eyebrow">Meter Data Management System</span>
          <h1 className="mt-2 text-2xl font-bold tracking-tight text-foreground">Sign in to your account</h1>
          <p className="mt-1 text-xs text-muted-foreground">
            Enter your electricity utility credentials below
          </p>
        </div>

        <div className="rounded-2xl border border-border bg-card p-6 shadow-card sm:p-7">
          <form onSubmit={handleSubmit} noValidate className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="login-email">Email Address</Label>
              <Input
                id="login-email"
                type="email"
                autoComplete="email"
                placeholder="name@example.com"
                value={email}
                error={Boolean(errors.email)}
                onChange={(e) => {
                  setEmail(e.target.value);
                  if (submitted) {
                    setErrors((prev) => ({ ...prev, email: undefined }));
                  }
                }}
              />
              {errors.email && (
                <p className="text-[12px] font-medium text-destructive">{errors.email}</p>
              )}
            </div>

            <div className="space-y-1.5">
              <div className="flex items-center justify-between">
                <Label htmlFor="login-password">Password</Label>
                <Link
                  to={ROUTES.FORGOT_PASSWORD}
                  className="text-xs text-primary hover:underline transition-soft"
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
                onChange={(e) => {
                  setPassword(e.target.value);
                  if (submitted) {
                    setErrors((prev) => ({ ...prev, password: undefined }));
                  }
                }}
              />
              {errors.password && (
                <p className="text-[12px] font-medium text-destructive">{errors.password}</p>
              )}
            </div>

            <div className="flex items-center space-x-2 pt-0.5">
              <Checkbox
                id="remember-me"
                checked={rememberMe}
                onCheckedChange={(checked) => setRememberMe(checked === true)}
              />
              <label
                htmlFor="remember-me"
                className="text-xs font-medium text-foreground cursor-pointer select-none"
              >
                Remember me for 30 days
              </label>
            </div>

            <Button type="submit" className="w-full">
              Sign In
            </Button>
          </form>

          {/* Temporary Role Switcher as mandated by Phase 1 Requirements §3.1 & §3.4 */}
          <div className="mt-6 border-t border-border pt-5">
            <span className="block text-center text-xs font-medium text-muted-foreground">
              Temporary Role Switcher (Phase 1)
            </span>
            <div className="mt-3 grid grid-cols-3 gap-2">
              <Button asChild variant="outline" size="sm" className="w-full text-center text-[11px] px-1">
                <Link to={ROUTES.USER.DASHBOARD}>
                  End-user
                </Link>
              </Button>
              <Button asChild variant="outline" size="sm" className="w-full text-center text-[11px] px-1">
                <Link to={ROUTES.ZONE.DASHBOARD}>
                  Zone Admin
                </Link>
              </Button>
              <Button asChild variant="outline" size="sm" className="w-full text-center text-[11px] px-1">
                <Link to={ROUTES.ENTERPRISE.DASHBOARD}>
                  Enterprise
                </Link>
              </Button>
            </div>
          </div>
        </div>

        <p className="text-center text-xs text-muted-foreground">
          Accounts are managed by your administrator. No public registration.
        </p>
      </div>
    </div>
  );
}
