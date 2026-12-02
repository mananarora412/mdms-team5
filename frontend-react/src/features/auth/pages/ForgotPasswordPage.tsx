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
  const [emailSent, setEmailSent] = useState(false);
  const [resending, setResending] = useState(false);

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
      setEmailSent(true);
    }
  };

  const handleResend = () => {
    setResending(true);
    setTimeout(() => {
      setResending(false);
    }, 800);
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
          {!emailSent ? (
            <div>
              <div className="text-center mb-5">
                <h1 className="text-xl font-bold tracking-tight text-foreground">Forgot your password?</h1>
                <p className="mt-1.5 text-xs text-muted-foreground leading-relaxed">
                  Enter your registered email address and we will send you a link to reset your password.
                </p>
              </div>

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
                  className="inline-flex items-center gap-1.5 text-xs text-muted-foreground hover:text-foreground transition-soft"
                >
                  <ArrowLeft className="size-3.5" />
                  Back to login
                </Link>
              </div>
            </div>
          ) : (
            <div className="text-center animate-rise space-y-4">
              <div className="mx-auto flex size-12 items-center justify-center rounded-xl border border-primary/20 bg-primary/10 text-primary shadow-sm">
                <Mail className="size-6" />
              </div>
              <h1 className="text-xl font-bold tracking-tight text-foreground">Check your email</h1>
              <p className="text-xs text-muted-foreground leading-relaxed">
                We have sent password reset instructions to <br />
                <span className="font-semibold text-foreground">{email}</span>
              </p>

              <div className="pt-2 space-y-2.5">
                <Button
                  variant="outline"
                  className="w-full"
                  onClick={handleResend}
                  disabled={resending}
                >
                  {resending ? "Sending..." : "Resend email"}
                </Button>

                {/* Direct simulated navigation to reset password screen for testing flow */}
                <Button asChild variant="ghost" size="sm" className="w-full text-xs text-primary">
                  <Link to="/reset-password/sample-token">
                    Proceed to Reset Password screen (Test link) →
                  </Link>
                </Button>
              </div>

              <div className="pt-3 border-t border-border">
                <Link
                  to={ROUTES.LOGIN}
                  className="inline-flex items-center gap-1.5 text-xs text-muted-foreground hover:text-foreground transition-soft"
                >
                  <ArrowLeft className="size-3.5" />
                  Back to login
                </Link>
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
