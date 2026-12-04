import React, { useState } from "react";
import { Link } from "react-router-dom";
import { ArrowLeft, Mail } from "lucide-react";
import { BrandMark } from "../../../shared/layout/BrandMark";
import { Button } from "../../../shared/components/ui/button";
import { Input } from "../../../shared/components/ui/input";
import { Label } from "../../../shared/components/ui/label";
import { ROUTES } from "../../../app/routePaths";

export default function ForgotPasswordPage() {
  const [email, setEmail] = useState("");
  const [error, setError] = useState<string | undefined>();
  const [submitted, setSubmitted] = useState(false);
  const [pendingNotice, setPendingNotice] = useState<string | null>(null);

  const validate = () => {
    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    if (!email.trim()) {
      setError("Email address is required.");
      return false;
    }
    if (!emailRegex.test(email.trim())) {
      setError("Please enter a valid email address.");
      return false;
    }
    setError(undefined);
    return true;
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitted(true);
    if (validate()) {
      // M08 will wire POST /api/auth/forgot-password; do not simulate email delivery here.
      setPendingNotice(
        "Password reset email delivery is scheduled for backend M08. Please contact your MDMS administrator to reset your access.",
      );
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
          <span className="eyebrow">Password Recovery</span>
        </div>

        <div className="rounded-2xl border border-border bg-card p-6 shadow-card sm:p-7">
          <div>
            <div className="mb-5 text-center">
              <div className="mx-auto mb-3 flex size-11 items-center justify-center rounded-xl border border-primary/20 bg-primary/10 text-primary">
                <Mail className="size-5" />
              </div>
              <h1 className="text-xl font-bold tracking-tight text-foreground">Forgot your password?</h1>
              <p className="mt-1.5 text-xs leading-relaxed text-muted-foreground">
                Enter your registered email address to request a password reset link.
              </p>
            </div>

            {pendingNotice && (
              <div
                role="status"
                className="mb-4 rounded-xl border border-warning/30 bg-warning-soft px-3.5 py-2.5 text-xs text-foreground"
              >
                {pendingNotice}
              </div>
            )}

            <form onSubmit={handleSubmit} noValidate className="space-y-4">
              <div className="space-y-1.5">
                <Label htmlFor="forgot-email">Email Address</Label>
                <Input
                  id="forgot-email"
                  type="email"
                  placeholder="name@example.com"
                  autoComplete="email"
                  value={email}
                  error={Boolean(error)}
                  onChange={(e) => {
                    setEmail(e.target.value);
                    setPendingNotice(null);
                    if (submitted) setError(undefined);
                  }}
                />
                {error && (
                  <p className="text-[12px] font-medium text-destructive">{error}</p>
                )}
              </div>

              <Button type="submit" className="w-full">
                Send reset link
              </Button>
            </form>

            <div className="mt-5 text-center">
              <Link
                to={ROUTES.LOGIN}
                className="inline-flex items-center gap-1.5 text-xs text-muted-foreground transition-soft hover:text-foreground"
              >
                <ArrowLeft className="size-3.5" />
                Back to login
              </Link>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
